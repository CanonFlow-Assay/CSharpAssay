using System.Collections.Immutable;
using CsAssay.Domain;

namespace CsAssay.Reporting;

public static class HtmlWriter
{
    public static string Write(AssayVerdict verdict) => Write(verdict, []);

    public static string Write(AssayVerdict verdict, ImmutableArray<ReportArtifact> artifacts)
    {
        var report = ReadableReport.From(verdict, artifacts);
        var destination = artifacts.IsDefault ? "" : Path.GetFileName(artifacts.FirstOrDefault(a => a.Format == "HTML")?.Path);
        var title = $"CSharpAssay {report.Headline} — {verdict.Evidence.Input}";
        var builder = ReportPage.Start(string.IsNullOrEmpty(destination) ? title : title + " — " + destination);
        builder.Append("<h1>CSharpAssay: ").Append(E(report.Headline)).Append("</h1>\n<p>").Append(E(report.Summary)).Append("</p>\n");
        foreach (var table in report.Tables)
        {
            if (table.Rows.IsEmpty) { Empty(table.Title, table.EmptyMessage); continue; }
            Start(table.Title, table.Headers);
            foreach (var row in table.Rows) Row(table.Headers, row);
            End();
        }
        Findings("Active findings", report.Active); Findings("Accepted suppressed observations", report.Suppressed);
        builder.Append("<p>Use the recorded scope and missing evidence to interpret this result. Each report file is written separately.</p>\n");
        return builder.Append(ReportPage.End).ToString();

        void Empty(string title, string message) =>
            builder.Append("<h2>").Append(E(title)).Append("</h2>\n<p>").Append(E(message)).Append("</p>\n");

        void Start(string title, IEnumerable<string> headers)
        {
            builder.Append("<div class=\"table\"><table><caption>").Append(E(title)).Append("</caption><thead><tr>");
            foreach (var header in headers) builder.Append("<th scope=\"col\">").Append(E(header)).Append("</th>");
            builder.Append("</tr></thead><tbody>\n");
        }
        void Row(ImmutableArray<string> headers, ImmutableArray<string> cells)
        {
            builder.Append("<tr>");
            for (var i = 0; i < cells.Length; i++)
            {
                var code = headers[i] is "Rule" or "Code" or "Fingerprint" or "Digest" or "Path" ||
                    (i == 1 && cells[0] is "Executable" or "Working directory" or "Arguments (JSON array)");
                builder.Append(code ? "<td><code>" : "<td>").Append(E(cells[i])).Append(code ? "</code></td>" : "</td>");
            }
            builder.Append("</tr>\n");
        }
        void End() => builder.Append("</tbody></table></div>\n");
        void Findings(string title, ImmutableArray<PresentedFinding> items)
        {
            if (items.IsEmpty) { Empty(title, "None recorded."); return; }
            Start(title, ["Rule", "Location", "Effective severity", "Scope", "Message", "Documentation"]);
            foreach (var item in items)
            {
                builder.Append("<tr>");
                var cells = ReadableReport.FindingCells(item);
                builder.Append("<td><code>").Append(E(cells[0])).Append("</code></td>");
                foreach (var cell in cells.Skip(1)) builder.Append("<td>").Append(E(cell)).Append("</td>");
                var url = ReadableReport.Documentation(item);
                builder.Append("<td>").Append(url.Length > 0 ? "<a href=\"" + E(url) + "\">Rule guide</a>" : "Unavailable").Append("</td></tr>\n");
            }
            End();
        }
    }
    private static string E(string value) => ReportEscaping.Html(value);
}

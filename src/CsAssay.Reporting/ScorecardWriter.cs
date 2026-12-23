using System.Globalization;
using System.Text;
using System.Text.Json;
using CsAssay.Domain;

namespace CsAssay.Reporting;

public static class ScorecardWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static string WriteJson(ArchiveScorecard scorecard) =>
        JsonSerializer.Serialize(scorecard, JsonOptions) + "\n";

    private sealed record Metric(string Name, string Archived, string Active, string Delta);

    private static IEnumerable<Metric> Metrics(ArchiveScorecard scorecard)
    {
        yield return new("Files", N(scorecard.Archived.FileCount), N(scorecard.Active.FileCount), D(scorecard.Delta.FileCountDelta));
        yield return new("Source lines of code", N(scorecard.Archived.Sloc), N(scorecard.Active.Sloc), D(scorecard.Delta.SlocDelta) + " (" + Pct(scorecard.Delta.SlocChangePercent) + ")");
        yield return new("Methods", N(scorecard.Archived.MethodCount), N(scorecard.Active.MethodCount), D(scorecard.Delta.MethodCountDelta));
        yield return new("Total Cyclomatic Complexity", N(scorecard.Archived.TotalCyclomaticComplexity), N(scorecard.Active.TotalCyclomaticComplexity), D(scorecard.Delta.TotalCyclomaticComplexityDelta) + " (" + Pct(scorecard.Delta.TotalCyclomaticComplexityChangePercent) + ")");
        yield return new("Avg Cyclomatic Complexity", F(scorecard.Archived.AverageCyclomaticComplexity), F(scorecard.Active.AverageCyclomaticComplexity), DF(scorecard.Delta.AverageCyclomaticComplexityDelta));
        yield return new("Max Cyclomatic Complexity", N(scorecard.Archived.MaxCyclomaticComplexity), N(scorecard.Active.MaxCyclomaticComplexity), D(scorecard.Delta.MaxCyclomaticComplexityDelta));
        yield return new("Max Nesting Depth", N(scorecard.Archived.MaxNestingDepth), N(scorecard.Active.MaxNestingDepth), D(scorecard.Delta.MaxNestingDepthDelta));
        yield return new("Mutable Public Setters", N(scorecard.Archived.MutablePropertySetterCount), N(scorecard.Active.MutablePropertySetterCount), D(scorecard.Delta.MutablePropertySetterDelta));
        yield return new("Mutable Collection Mentions", N(scorecard.Archived.MutableCollectionMentionCount), N(scorecard.Active.MutableCollectionMentionCount), D(scorecard.Delta.MutableCollectionMentionDelta));
        yield return new("Null! / #nullable disable / #pragma disable", N(NullSup(scorecard.Archived)), N(NullSup(scorecard.Active)), D(scorecard.Delta.NullAndSuppressionDelta));
        yield return new("Ambient inputs + Direct input/output", N(Effects(scorecard.Archived)), N(Effects(scorecard.Active)), D(scorecard.Delta.AmbientAndIoDelta));
        yield return new("Broad Catch Clauses", N(scorecard.Archived.BroadCatchCount), N(scorecard.Active.BroadCatchCount), D(scorecard.Delta.BroadCatchDelta));
        yield return new("Switch Discard Arms", N(scorecard.Archived.SwitchDiscardArmCount), N(scorecard.Active.SwitchDiscardArmCount), D(scorecard.Delta.SwitchDiscardArmDelta));
        yield return new("Native C# 15 Unions", N(scorecard.Archived.NativeUnionCount), N(scorecard.Active.NativeUnionCount), D(scorecard.Delta.NativeUnionDelta));
        yield return new("Simplicity/Safety Index (0-100)", F(scorecard.Archived.SimplicitySafetyScore), F(scorecard.Active.SimplicitySafetyScore), DF(scorecard.Delta.SimplicitySafetyScoreDelta));
    }

    private static string Baseline(ArchiveScorecard scorecard) => scorecard.HasArchiveBaseline
        ? "Archive baseline present."
        : "No archive baseline. Only active metrics are available.";

    public static string WriteText(ArchiveScorecard scorecard)
    {
        var b = new StringBuilder();
        b.AppendLine("CSharpAssay Scorecard (" + scorecard.SchemaVersion + ") — " + DiagnosticPresentation.Sanitize(scorecard.Scope));
        b.AppendLine(Baseline(scorecard)).AppendLine();
        AppendRow(new("Metric", "Archived (Old)", "Active (New)", "Delta"));
        foreach (var row in Metrics(scorecard)) AppendRow(row);
        b.AppendLine().AppendLine("Formula: " + scorecard.Formula).AppendLine(scorecard.Disclaimer);
        return b.ToString();

        void AppendRow(Metric row)
        {
            if (scorecard.HasArchiveBaseline)
                b.AppendLine(CultureInfo.InvariantCulture, $"{row.Name,-39} {row.Archived,14} {row.Active,14} {row.Delta,18}");
            else
                b.AppendLine(CultureInfo.InvariantCulture, $"{row.Name,-39} {row.Active,14}");
        }
    }

    public static string WriteMarkdown(ArchiveScorecard scorecard)
    {
        var b = new StringBuilder();
        b.Append("# CSharpAssay Scorecard: ").Append(ReportEscaping.Markdown(scorecard.Scope)).Append("\n\n");
        b.Append(Baseline(scorecard)).Append("\n\n");
        b.Append(scorecard.HasArchiveBaseline
            ? "| Metric | Archived (Old) | Active (New) | Delta |\n| --- | --- | --- | --- |\n"
            : "| Metric | Active (New) |\n| --- | --- |\n");
        foreach (var row in Metrics(scorecard))
        {
            b.Append("| ").Append(row.Name).Append(" | ");
            if (scorecard.HasArchiveBaseline) b.Append(row.Archived).Append(" | ");
            b.Append(row.Active).Append(" |");
            if (scorecard.HasArchiveBaseline) b.Append(' ').Append(row.Delta).Append(" |");
            b.Append('\n');
        }
        b.Append("\nFormula: ").Append('`').Append(scorecard.Formula).Append('`').Append("\n\n");
        return b.Append(scorecard.Disclaimer).Append('\n').ToString();
    }

    public static string WriteHtml(ArchiveScorecard scorecard)
    {
        var title = "CSharpAssay Scorecard — " + scorecard.Scope;
        var b = ReportPage.Start(title);
        b.Append("<h1>").Append(ReportEscaping.Html(title)).Append("</h1>\n<p>").Append(Baseline(scorecard)).Append("</p>\n")
            .Append("<div class=\"table\"><table><caption>Source metrics</caption><thead><tr><th scope=\"col\">Metric</th>");
        if (scorecard.HasArchiveBaseline) b.Append("<th scope=\"col\">Archived (Old)</th>");
        b.Append("<th scope=\"col\">Active (New)</th>");
        if (scorecard.HasArchiveBaseline) b.Append("<th scope=\"col\">Delta</th>");
        b.Append("</tr></thead><tbody>\n");
        foreach (var row in Metrics(scorecard))
        {
            b.Append("<tr><th scope=\"row\">").Append(ReportEscaping.Html(row.Name)).Append("</th>");
            if (scorecard.HasArchiveBaseline) Cell(row.Archived);
            Cell(row.Active);
            if (scorecard.HasArchiveBaseline) Cell(row.Delta);
            b.Append("</tr>\n");
        }
        return b.Append("</tbody></table></div>\n<h2>Scoring formula</h2>\n<p><code>")
            .Append(ReportEscaping.Html(scorecard.Formula)).Append("</code></p>\n<p>")
            .Append(ReportEscaping.Html(scorecard.Disclaimer)).Append("</p>\n").Append(ReportPage.End).ToString();

        void Cell(string value) => b.Append("<td>").Append(ReportEscaping.Html(value)).Append("</td>");
    }

    private static int NullSup(CodeMetricsSummary s) =>
        s.NullForgivingCount + s.NullableDisableDirectiveCount + s.PragmaSuppressionCount;
    private static int Effects(CodeMetricsSummary s) =>
        s.AmbientInputCallCount + s.DirectIoMentionCount;
    private static string N(int v) => v.ToString(CultureInfo.InvariantCulture);
    private static string F(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    private static string D(int v) => v > 0 ? "+" + N(v) : N(v);
    private static string DF(double v) => v > 0 ? "+" + F(v) : F(v);
    private static string Pct(double v) => (v > 0 ? "+" : "") + v.ToString("0.0", CultureInfo.InvariantCulture) + "%";
}

using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CsAssay.Reporting;

internal static class ReportPage
{
    private static readonly string Styles = """
        body{color:#0f172a;background:#f8fafc;font:1rem/1.6 Inter,system-ui,sans-serif;max-width:80rem;margin:1rem auto;padding:0 1rem;overflow-wrap:anywhere}
        h1{font-size:2rem;line-height:1.15}h2,caption{font-size:1.25rem;font-weight:600;margin:1.5rem 0 .5rem;text-align:left}
        table{width:100%;border-collapse:collapse;background:#fff;color:#0f172a;font-variant-numeric:tabular-nums}
        th,td{padding:.5rem .75rem;text-align:left;vertical-align:top;border-bottom:1px solid #cbd5e1}
        thead{color:#1e40af;background:#eff6ff}
        .table{overflow-x:auto}code{font:.875rem/1.5 "IBM Plex Mono",monospace}
        a{display:inline-block;min-width:44px;min-height:44px;color:#1d4ed8;background:#fff}
        :focus-visible{outline:3px solid #1d4ed8;outline-offset:-3px}
        @media(prefers-color-scheme:dark){
        body{color:#f1f5f9;background:#0f172a}table{color:#f1f5f9;background:#1e293b}
        thead{color:#bfdbfe;background:#172554}th,td{border-color:#475569}
        a{color:#7dd3fc;background:#1e293b}:focus-visible{outline-color:#7dd3fc}}
        @media(forced-colors:active){:focus-visible{outline:3px solid Highlight}th,td{border-color:CanvasText}}
        """.ReplaceLineEndings("\n");

    private static readonly string StyleHash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(Styles)));

    internal static StringBuilder Start(string title) =>
        new StringBuilder().Append(CultureInfo.InvariantCulture, $"""
            <!doctype html>
            <html lang="en"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width,initial-scale=1">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'sha256-{StyleHash}'; base-uri 'none'; form-action 'none'">
            <title>{ReportEscaping.Html(title)}</title>
            <style>{Styles}</style></head><body>
            <a href="#report">Skip to report</a>
            <main id="report" tabindex="-1">
            """).Append('\n');

    internal const string End = "</main>\n</body></html>\n";
}

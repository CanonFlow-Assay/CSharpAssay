using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CsAssay.Domain;
using CsAssay.Reporting;

namespace CsAssay.Runner.Tests;

public sealed class ProjectScaleReportingTests
{
    [Fact]
    public void Json_sarif_markdown_html_and_console_expose_brownfield_scale_and_archived_code()
    {
        var archived = new ArchivedCodeEvidence(
            "_archive/Legacy.cs",
            "archive-comparison-folder",
            Excluded: true,
            Fingerprints.Sha256("legacy-file"));
        var scale = ProjectScaleAssessment.Classify(42, 1, 3, ArchivePaths.DefaultDirectories);
        var evidence = EvidenceBundle.Empty("App.slnx", false) with
        {
            ArchivedCode = [archived],
            ProjectScale = scale
        };
        var verdict = new PassVerdict(evidence);

        var json = Encoding.UTF8.GetString(JsonEvidenceWriter.Write(verdict));
        Assert.Contains("\"projectScale\"", json, StringComparison.Ordinal);
        Assert.Contains("\"enterpriseBrownfield\"", json, StringComparison.Ordinal);
        Assert.Contains("\"archivedCode\"", json, StringComparison.Ordinal);
        Assert.Contains("_archive/Legacy.cs", json, StringComparison.Ordinal);

        using var sarif = JsonDocument.Parse(SarifWriter.Write(verdict));
        var properties = sarif.RootElement.GetProperty("runs")[0].GetProperty("properties");
        Assert.Equal("EnterpriseBrownfield", properties.GetProperty("projectScale").GetString());
        Assert.Equal(42, properties.GetProperty("activeSourceFileCount").GetInt32());
        Assert.Equal(1, properties.GetProperty("archivedSourceFileCount").GetInt32());

        var markdown = MarkdownWriter.Write(verdict);
        Assert.Contains("Archived comparison code", markdown, StringComparison.Ordinal);
        Assert.Contains("_archive/Legacy.cs", markdown, StringComparison.Ordinal);

        var html = HtmlWriter.Write(verdict);
        Assert.Contains("Archived comparison code", html, StringComparison.Ordinal);
        Assert.Contains("EnterpriseBrownfield", html, StringComparison.Ordinal);

        using var console = new StringWriter();
        ConsoleReporter.Write(console, verdict);
        Assert.Contains("CSASSAY-SCALE", console.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Scorecard_command_emits_text_json_markdown_and_html_and_greenfield_hides_archive_table()
    {
        var temp = Directory.CreateTempSubdirectory("csassay-sc-cli-");
        try
        {
            var archiveDir = Path.Combine(temp.FullName, "_archive");
            Directory.CreateDirectory(archiveDir);
            File.WriteAllText(Path.Combine(archiveDir, "Old.cs"), "public class Old { public int Value { get; set; } }");
            File.WriteAllText(Path.Combine(temp.FullName, "New.cs"), "public sealed record New(int Value);");
            var jsonPath = Path.Combine(temp.FullName, "sc.json");
            var mdPath = Path.Combine(temp.FullName, "sc.md");
            var htmlPath = Path.Combine(temp.FullName, "sc.html");

            using var output = new StringWriter();
            using var error = new StringWriter();
            var exit = await CommandApp.RunAsync(
                ["scorecard", temp.FullName, "--json", jsonPath, "--markdown", mdPath, "--html", htmlPath],
                output,
                error,
                TestContext.Current.CancellationToken);

            Assert.Equal(0, exit);
            Assert.Empty(error.ToString());
            Assert.Contains("Simplicity/Safety Index", output.ToString(), StringComparison.Ordinal);
            Assert.Contains("csassay-scorecard/0.1", File.ReadAllText(jsonPath), StringComparison.Ordinal);
            Assert.Contains("Archived (Old)", File.ReadAllText(mdPath), StringComparison.Ordinal);
            Assert.Contains("CSharpAssay Scorecard", File.ReadAllText(htmlPath), StringComparison.Ordinal);

            // Clean large greenfield project hides archive table completely
            var greenfield = new PassVerdict(EvidenceBundle.Empty("Green.slnx", true) with
            {
                ProjectScale = ProjectScaleAssessment.Classify(120, 0, 4, ArchivePaths.DefaultDirectories, requestedMode: AdoptionMode.Greenfield, hasLegacySignals: false)
            });
            Assert.DoesNotContain("Archived comparison code", MarkdownWriter.Write(greenfield), StringComparison.Ordinal);
            Assert.DoesNotContain("Archived comparison code", HtmlWriter.Write(greenfield), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(temp.FullName, recursive: true);
        }
    }

    [Fact]
    public void Active_only_scorecards_do_not_invent_baselines_or_deltas()
    {
        var score = ArchiveScorecard.Create("Active <project>", [], []);
        var html = ScorecardWriter.WriteHtml(score);
        Assert.Contains("<main id=\"report\"", html, StringComparison.Ordinal);
        Assert.Contains("<caption>", html, StringComparison.Ordinal);
        var style = html.Split("<style>")[1].Split("</style>")[0].ReplaceLineEndings("\n");
        var hash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(style)));
        Assert.Contains($"style-src 'sha256-{hash}'", html, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-inline", html, StringComparison.Ordinal);
        Assert.Contains("Active &lt;project&gt;", html, StringComparison.Ordinal);
        foreach (var view in new[] { html, ScorecardWriter.WriteMarkdown(score), ScorecardWriter.WriteText(score) })
        {
            Assert.Contains("No archive baseline", view, StringComparison.Ordinal);
            Assert.DoesNotContain("Archived (Old)", view, StringComparison.Ordinal);
            Assert.DoesNotContain("Delta", view, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Project_scorecards_count_compiled_documents_and_reject_unsupported_files()
    {
        var temp = Directory.CreateTempSubdirectory("csassay-sc-project-");
        try
        {
            var path = Path.Combine(temp.FullName, "Scope.csproj");
            File.WriteAllText(path, """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup>
                  <ItemGroup><Compile Remove="Omitted.cs" /></ItemGroup>
                </Project>
                """);
            var code = Path.Combine(temp.FullName, "Active.cs");
            File.WriteAllText(code, "public sealed record Active(int Id);");
            File.WriteAllText(Path.Combine(temp.FullName, "Omitted.cs"), "public class Other {}");
            var output = Path.Combine(temp.FullName, "score.json");
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();
            var token = TestContext.Current.CancellationToken;
            Assert.Equal(64, await CommandApp.RunAsync(["scorecard", code, "--json", output], stdout, stderr, token));
            Assert.False(File.Exists(output));
            var exit = await CommandApp.RunAsync(["scorecard", path, "--json", output], stdout, stderr, token);
            Assert.True(exit == 0, stderr.ToString());
            using var doc = JsonDocument.Parse(File.ReadAllBytes(output));
            Assert.Equal(1, doc.RootElement.GetProperty("active").GetProperty("fileCount").GetInt32());
        }
        finally { temp.Delete(true); }
    }
}

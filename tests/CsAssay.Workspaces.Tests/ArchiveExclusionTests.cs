using System.Collections.Immutable;
using CsAssay.Analyzers;
using CsAssay.Catalogue;
using CsAssay.Domain;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace CsAssay.Workspaces.Tests;

public sealed class ArchiveExclusionTests
{
    [Fact]
    public void Source_inventory_separates_active_and_archive_files_and_skips_build_dirs()
    {
        using var temp = new TempDir();
        for (var i = 1; i <= 3; i++)
        {
            Write(temp.Root, $"src/Active{i}.cs", $"namespace App; public sealed record Active{i}(int Value);");
        }

        for (var i = 1; i <= 15; i++)
        {
            Write(temp.Root, $"_archive/Legacy{i}.cs", $"namespace App; public sealed class Legacy{i} {{ public int X {{ get; set; }} }}");
        }

        Write(temp.Root, "obj/Generated.cs", "// build output");
        Write(temp.Root, "artifacts/run/obj/AnalyzerConsumer/_archive/Violation.cs", "// package test input");
        Write(temp.Root, "bin/Debug/Copy.cs", "// build output");

        var scan = SourceInventory.Scan(temp.Root, ArchivePaths.DefaultDirectories, OperatingSystem.IsWindows());
        Assert.Equal(3, scan.ActiveCsFiles.Length);
        Assert.Equal(15, scan.ArchivedCsFiles.Length);

        var scale = ProjectScaleAssessment.Classify(
            scan.ActiveCsFiles.Length,
            scan.ArchivedCsFiles.Length,
            1,
            ArchivePaths.DefaultDirectories);
        Assert.Equal(ProjectScaleKind.Greenfield, scale.Kind);
        Assert.True(scale.IsHelloWorldCandidate);
    }

    [Fact]
    public async Task Analyzer_ignores_archived_source_trees_when_enabled_and_reports_when_disabled()
    {
        using var temp = new TempDir();
        var activePath = Write(temp.Root, "src/Active.cs",
            """
            #nullable enable
            namespace App;
            public sealed record Order(int Id);
            """);
        var archivedPath = Write(temp.Root, "_archive/Legacy.cs",
            """
            #nullable enable
            namespace App;
            public sealed record LegacyOrder(int Id)
            {
                public string Name { get; set; } = string.Empty;
            }
            """);

        var activeTree = CSharpSyntaxTree.ParseText(
            await File.ReadAllTextAsync(activePath, TestContext.Current.CancellationToken),
            new CSharpParseOptions(LanguageVersion.CSharp15),
            activePath,
            cancellationToken: TestContext.Current.CancellationToken);
        var archivedTree = CSharpSyntaxTree.ParseText(
            await File.ReadAllTextAsync(archivedPath, TestContext.Current.CancellationToken),
            new CSharpParseOptions(LanguageVersion.CSharp15),
            archivedPath,
            cancellationToken: TestContext.Current.CancellationToken);
        var compilation = CSharpCompilation.Create(
            "ArchiveCheck",
            [activeTree, archivedTree],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));

        var knownIds = RuleCatalogue.All.Select(rule => rule.Id).ToImmutableArray();
        var ignorePolicy = PolicyEvaluation.Normalize(AssayPolicy.Observe, knownIds, OperatingSystem.IsWindows());
        var ignoreAnalyzer = new FunctionalPolicyAnalyzer(new AnalysisPolicyContext(ignorePolicy, temp.Root, Path.Combine(temp.Root, "App.csproj"), "App", "net11.0", new(2026, 12, 23), false, "test", ""));
        var ignoreDiagnostics = await compilation
            .WithAnalyzers([ignoreAnalyzer], new AnalyzerOptions([]))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(ignoreDiagnostics, d => d.Id == "CSAI0001");

        var disabledPolicy = AssayPolicy.Observe with { ArchiveDirectories = [] };
        var includeEvaluation = PolicyEvaluation.Normalize(disabledPolicy, knownIds, OperatingSystem.IsWindows());
        var includeAnalyzer = new FunctionalPolicyAnalyzer(new AnalysisPolicyContext(includeEvaluation, temp.Root, Path.Combine(temp.Root, "App.csproj"), "App", "net11.0", new(2026, 12, 23), false, "test", ""));
        var includeDiagnostics = await compilation
            .WithAnalyzers([includeAnalyzer], new AnalyzerOptions([]))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        Assert.Contains(includeDiagnostics, d => d.Id == "CSAI0001");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Enforcement_and_unrooted_analyzers_never_hide_compiled_setters(bool explicitRoot)
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Root, "_archive", "Active.cs");
        var tree = CSharpSyntaxTree.ParseText(
            "public sealed record Active { public int Value { get; set; } }",
            new CSharpParseOptions(LanguageVersion.CSharp15), path,
            cancellationToken: TestContext.Current.CancellationToken);
        var compilation = CSharpCompilation.Create(
            "Active", [tree], [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));
        var evaluation = PolicyEvaluation.Normalize(AssayPolicy.Observe,
            RuleCatalogue.All.Select(rule => rule.Id).ToImmutableArray(), OperatingSystem.IsWindows());
        var analyzer = explicitRoot
            ? new FunctionalPolicyAnalyzer(new AnalysisPolicyContext(evaluation, temp.Root,
                Path.Combine(temp.Root, "App.csproj"), "App", "net11.0", new(2026, 12, 23), true, "test", ""))
            : new FunctionalPolicyAnalyzer();
        var diagnostics = await compilation.WithAnalyzers([analyzer], new AnalyzerOptions([]))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        Assert.Contains(diagnostics, d => d.Id == "CSAI0001");
    }

    [Theory]
    [InlineData("App", "_archive/Mutable.cs", false)]
    [InlineData("App", "../_archive/Mutable.cs", false)]
    [InlineData("_archive", "Mutable.cs", false)]
    [InlineData("App", "_archive/Mutable.cs", true)]
    public async Task Evaluated_membership_controls_archive_evidence_and_authority(
        string directory, string relative, bool remove)
    {
        using var temp = new TempDir();
        var projectRoot = Path.Combine(temp.Root, directory);
        var project = Write(projectRoot, "App.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <Nullable>enable</Nullable>
                <LangVersion>15.0</LangVersion>
                <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
              </PropertyGroup>
              <ItemGroup>
                <Compile Include="Active.cs" />
                <Compile Include="{relative}" />
                <Compile Remove="{relative}" Condition="'{remove}' == 'True'" />
              </ItemGroup>
            </Project>
            """);
        Write(temp.Root, ".csassay.json", $$"""
            {"profile":"native","release":{"requiredRules":["CSAI0001"]},
             "boundaries":{"coreProjects":["{{directory}}/App.csproj"],"coreNamespaces":["Scope"]} }
            """);
        Write(projectRoot, "Active.cs", "namespace Scope; public sealed record Active(int Value);");
        Write(projectRoot, relative, "namespace Scope; public sealed record Mutable { public int Value { get; set; } }");
        Write(projectRoot, "Ignored.cs", "class Ignored {}");
        var result = await VerificationEngine.VerifyAsync(new VerificationRequest(
            project, Presence.Missing<string>(), true, true, Presence.Missing<AssayProfile>()),
            TestContext.Current.CancellationToken);
        var e = result.Verdict.Evidence;
        Assert.Equal(remove ? AssayVerdictKind.Pass : AssayVerdictKind.Fail, result.Verdict.Kind);
        Assert.True(e.IsAuthoritative);
        Assert.Equal(!remove, e.Findings.Any(f => f.RuleId == "CSAI0001"));
        Assert.Equal(!remove, e.Sources.Any(f => f.Path.EndsWith("Mutable.cs", StringComparison.Ordinal)));
        Assert.Contains(e.Sources, f => f.Path == "Active.cs");
        Assert.Equal(remove ? 1 : 2, e.ProjectScale.ActiveSourceFileCount);
        Assert.Equal(remove ? 1 : 0, e.ArchivedCode.Length);
        if (remove)
        {
            Assert.Equal(1, Assert.IsType<Presence<ArchiveScorecard>.Present>(e.Scorecard).Value.Active.FileCount);
        }
    }

    [Fact]
    public void Build_archived_evidence_hashes_files_and_flags_excluded()
    {
        using var temp = new TempDir();
        Write(temp.Root, "_archive/Old.cs", "class Old {}");
        var (entries, warnings) = SourceInventory.BuildArchivedEvidence(temp.Root, ["_archive/Old.cs"]);
        Assert.Empty(warnings);
        var entry = Assert.Single(entries);
        Assert.True(entry.Excluded);
        Assert.Equal("archive-comparison-folder", entry.Reason);
        Assert.Equal(64, entry.Sha256.Length);
    }

    private static string Write(string root, string relative, string content)
    {
        var full = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        if (Path.GetDirectoryName(full) is string directory)
        {
            Directory.CreateDirectory(directory);
        }
        File.WriteAllText(full, content);
        return full;
    }

    private sealed class TempDir : IDisposable
    {
        public string Root { get; } = Directory.CreateTempSubdirectory("csassay-archive-").FullName;
        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}

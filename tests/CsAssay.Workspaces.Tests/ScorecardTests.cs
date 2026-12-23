using CsAssay.Domain;

namespace CsAssay.Workspaces.Tests;

public sealed class ScorecardTests
{
    [Fact]
    public void Scorecard_compares_legacy_archive_against_native_union_rewrite_and_improves_score()
    {
        var legacySource = """
            #nullable disable
            using System;
            using System.Collections.Generic;
            namespace Legacy;
            public class Order
            {
                public string Status { get; set; }
                public List<string> Lines { get; set; } = new List<string>();
                public decimal Total(decimal amount, bool vip, bool holiday)
                {
                    try
                    {
                        var now = DateTime.UtcNow;
                        if (vip && holiday)
                        {
                            if (amount > 100m)
                            {
                                if (now.Year > 2020)
                                {
                                    return amount * 0.8m;
                                }
                            }
                        }
                        return amount;
                    }
                    catch (Exception)
                    {
                        return 0m;
                    }
                }
            }
            """;

        var rewrittenSource = """
            #nullable enable
            using System.Collections.Immutable;
            namespace Modern;
            public sealed record ActiveStatus;
            public sealed record CancelledStatus;
            public union OrderStatus(ActiveStatus, CancelledStatus);
            public sealed record Order(OrderStatus Status, ImmutableArray<string> Lines)
            {
                public static decimal Total(decimal amount, bool vip, bool holiday) =>
                    (vip, holiday, amount > 100m) switch
                    {
                        (true, true, true) => amount * 0.8m,
                        _ => amount
                    };
            }
            """;

        var oldMetrics = ScorecardAnalyzer.AnalyzeSource("_archive/Order.cs", legacySource);
        var newMetrics = ScorecardAnalyzer.AnalyzeSource("Order.cs", rewrittenSource);
        var scorecard = ArchiveScorecard.Create("OrderSlice", [oldMetrics], [newMetrics]);

        Assert.True(scorecard.HasArchiveBaseline);
        Assert.True(oldMetrics.MutablePropertySetterCount >= 2);
        Assert.Equal(0, newMetrics.MutablePropertySetterCount);
        Assert.Equal(1, oldMetrics.NullableDisableDirectiveCount);
        Assert.Equal(0, newMetrics.NullableDisableDirectiveCount);
        Assert.Equal(1, oldMetrics.AmbientInputCallCount);
        Assert.Equal(0, newMetrics.AmbientInputCallCount);
        Assert.Equal(1, oldMetrics.BroadCatchCount);
        Assert.Equal(0, newMetrics.BroadCatchCount);
        Assert.True(newMetrics.NativeUnionCount >= 1);
        Assert.True(scorecard.Active.SimplicitySafetyScore > scorecard.Archived.SimplicitySafetyScore);
        Assert.True(scorecard.Delta.SimplicitySafetyScoreDelta > 0);
        Assert.True(scorecard.Delta.MutablePropertySetterDelta < 0);
    }

    [Fact]
    public void Scorecard_handles_directory_with_archive_and_without_archive()
    {
        var temp = Directory.CreateTempSubdirectory("csassay-scorecard-");
        try
        {
            var archiveDir = Path.Combine(temp.FullName, "_archive");
            Directory.CreateDirectory(archiveDir);
            File.WriteAllText(Path.Combine(archiveDir, "Old.cs"), "public class Old { public int X { get; set; } }");
            File.WriteAllText(Path.Combine(temp.FullName, "New.cs"), "public sealed record New(int X);");

            var withArchive = ScorecardAnalyzer.AnalyzeDirectory("Slice", temp.FullName, ArchivePaths.DefaultDirectories);
            Assert.True(withArchive.HasArchiveBaseline);
            Assert.Equal(1, withArchive.Archived.FileCount);
            Assert.Equal(1, withArchive.Active.FileCount);

            Directory.Delete(archiveDir, recursive: true);
            var withoutArchive = ScorecardAnalyzer.AnalyzeDirectory("Slice", temp.FullName, ArchivePaths.DefaultDirectories);
            Assert.False(withoutArchive.HasArchiveBaseline);
            Assert.Equal(0, withoutArchive.Archived.FileCount);
            Assert.Equal(1, withoutArchive.Active.FileCount);
        }
        finally
        {
            Directory.Delete(temp.FullName, recursive: true);
        }
    }

    [Fact]
    public void Count_local_decisions_once_and_only_public_setters()
    {
        const string code = """
            public class Test
            {
                private int Hidden { get; set; }
                public int Limited { get; protected set; }
                public int Mutable { get; set; }
                public int F() { int G(bool b) { if (b) return 1; return 0; } return G(true); }
            }
            """;
        var metrics = ScorecardAnalyzer.AnalyzeSource("Test.cs", code);
        Assert.Equal(2, metrics.MethodCount);
        Assert.Equal(3, metrics.TotalCyclomaticComplexity);
        Assert.Equal(1, metrics.MutablePropertySetterCount);
    }

    [Theory]
    [InlineData(5, 97.5)]
    [InlineData(100, 97.5)]
    [InlineData(200, 98.75)]
    public void Per_hundred_line_penalties_use_a_minimum_denominator(int lines, double expected)
    {
        var metrics = ScorecardAnalyzer.AnalyzeSource("One.cs", "public class One { public int N { get; set; } }");
        var summary = CodeMetricsSummary.Aggregate([metrics with { Sloc = lines }]);
        Assert.Equal(expected, summary.SimplicitySafetyScore);
        Assert.Contains("max(100", CodeMetricsSummary.ScoringFormula, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_leading_generated_comments_exclude_files_from_metrics()
    {
        var temp = Directory.CreateTempSubdirectory("csassay-header-");
        try
        {
            File.WriteAllText(Path.Combine(temp.FullName, "Real.cs"),
                """class Real { const string Marker = "<auto-generated>"; }""");
            File.WriteAllText(Path.Combine(temp.FullName, "Generated.cs"), "// <autogenerated/>\nclass Generated {}");
            File.WriteAllText(Path.Combine(temp.FullName, "Other.cs"), "/* <auto-generated> */ class Other {}");
            var score = ScorecardAnalyzer.AnalyzeDirectory("Scope", temp.FullName, []);
            Assert.Equal("Real.cs", Assert.Single(score.TopActiveHotspots).Path);
        }
        finally { temp.Delete(true); }
    }

    [Fact]
    public void Missing_baseline_input_is_not_an_empty_comparison()
    {
        var root = Directory.CreateTempSubdirectory("csassay-missing-");
        try
        {
            Assert.ThrowsAny<IOException>(() => ScorecardAnalyzer.AnalyzeInventory("app", root.FullName,
                new SourceInventoryResult([], ["lost.cs"])));
        }
        finally
        {
            root.Delete();
        }
    }
}

using System.Collections.Immutable;

namespace CsAssay.Domain;

public sealed record FileComplexityMetrics(
    string Path,
    int TotalLines,
    int Sloc,
    int ClassCount,
    int RecordCount,
    int StructCount,
    int InterfaceCount,
    int EnumCount,
    int NativeUnionCount,
    int MethodCount,
    int TotalCyclomaticComplexity,
    int MaxCyclomaticComplexity,
    int MaxNestingDepth,
    int MutablePropertySetterCount,
    int MutableCollectionMentionCount,
    int NullForgivingCount,
    int NullableDisableDirectiveCount,
    int PragmaSuppressionCount,
    int AmbientInputCallCount,
    int DirectIoMentionCount,
    int BroadCatchCount,
    int ThrowCount,
    int SwitchDiscardArmCount);

public sealed record CodeMetricsSummary(
    int FileCount,
    int TotalLines,
    int Sloc,
    int ClassCount,
    int RecordCount,
    int StructCount,
    int InterfaceCount,
    int EnumCount,
    int NativeUnionCount,
    int MethodCount,
    int TotalCyclomaticComplexity,
    double AverageCyclomaticComplexity,
    int MaxCyclomaticComplexity,
    int MaxNestingDepth,
    int MutablePropertySetterCount,
    int MutableCollectionMentionCount,
    int NullForgivingCount,
    int NullableDisableDirectiveCount,
    int PragmaSuppressionCount,
    int AmbientInputCallCount,
    int DirectIoMentionCount,
    int BroadCatchCount,
    int ThrowCount,
    int SwitchDiscardArmCount,
    double SimplicitySafetyScore)
{
    public const string ScoringFormula =
        "Per100Sloc = count * 100 / max(100, SLOC). Round average complexity and final score to two decimals. " +
        "clamp(100 - min(25, max(0, avgCC-1)*3) - min(15, max(0, maxNest-2)*3) " +
        "- min(20, mutableSettersPer100Sloc*2.5) - min(10, mutableCollectionsPer100Sloc*2) " +
        "- min(15, (nullForgiving+nullableDisable+pragmaDisable)Per100Sloc*4) " +
        "- min(10, (ambient+directIo+broadCatch)Per100Sloc*2) - min(5, switchDiscards), 0, 100)";

    public static CodeMetricsSummary Aggregate(ImmutableArray<FileComplexityMetrics> files)
    {
        if (files.IsDefaultOrEmpty)
        {
            return new CodeMetricsSummary(
                0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0.0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0.0);
        }

        var totalLines = files.Sum(f => f.TotalLines);
        var sloc = files.Sum(f => f.Sloc);
        var classCount = files.Sum(f => f.ClassCount);
        var recordCount = files.Sum(f => f.RecordCount);
        var structCount = files.Sum(f => f.StructCount);
        var interfaceCount = files.Sum(f => f.InterfaceCount);
        var enumCount = files.Sum(f => f.EnumCount);
        var nativeUnionCount = files.Sum(f => f.NativeUnionCount);
        var methodCount = files.Sum(f => f.MethodCount);
        var totalCc = files.Sum(f => f.TotalCyclomaticComplexity);
        var avgCc = methodCount > 0 ? Math.Round((double)totalCc / methodCount, 2) : 0.0;
        var maxCc = files.Max(f => f.MaxCyclomaticComplexity);
        var maxNest = files.Max(f => f.MaxNestingDepth);
        var mutableSetters = files.Sum(f => f.MutablePropertySetterCount);
        var mutableCollections = files.Sum(f => f.MutableCollectionMentionCount);
        var nullForgiving = files.Sum(f => f.NullForgivingCount);
        var nullableDisable = files.Sum(f => f.NullableDisableDirectiveCount);
        var pragmaDisable = files.Sum(f => f.PragmaSuppressionCount);
        var ambient = files.Sum(f => f.AmbientInputCallCount);
        var directIo = files.Sum(f => f.DirectIoMentionCount);
        var broadCatch = files.Sum(f => f.BroadCatchCount);
        var throws = files.Sum(f => f.ThrowCount);
        var switchDiscards = files.Sum(f => f.SwitchDiscardArmCount);

        var scale = Math.Max(1.0, sloc / 100.0);
        var ccPenalty = Math.Min(25.0, Math.Max(0.0, (avgCc - 1.0) * 3.0));
        var nestPenalty = Math.Min(15.0, Math.Max(0.0, (maxNest - 2) * 3.0));
        var setterPenalty = Math.Min(20.0, (mutableSetters / scale) * 2.5);
        var collPenalty = Math.Min(10.0, (mutableCollections / scale) * 2.0);
        var nullSuppressPenalty = Math.Min(15.0, ((nullForgiving + nullableDisable + pragmaDisable) / scale) * 4.0);
        var effectPenalty = Math.Min(10.0, ((ambient + directIo + broadCatch) / scale) * 2.0);
        var discardPenalty = Math.Min(5.0, switchDiscards * 1.0);
        var score = Math.Round(
            Math.Clamp(
                100.0 - ccPenalty - nestPenalty - setterPenalty - collPenalty -
                nullSuppressPenalty - effectPenalty - discardPenalty,
                0.0,
                100.0),
            2);

        return new CodeMetricsSummary(
            files.Length,
            totalLines,
            sloc,
            classCount,
            recordCount,
            structCount,
            interfaceCount,
            enumCount,
            nativeUnionCount,
            methodCount,
            totalCc,
            avgCc,
            maxCc,
            maxNest,
            mutableSetters,
            mutableCollections,
            nullForgiving,
            nullableDisable,
            pragmaDisable,
            ambient,
            directIo,
            broadCatch,
            throws,
            switchDiscards,
            score);
    }
}

public sealed record ScorecardDelta(
    int FileCountDelta,
    int SlocDelta,
    double SlocChangePercent,
    int MethodCountDelta,
    int TotalCyclomaticComplexityDelta,
    double TotalCyclomaticComplexityChangePercent,
    double AverageCyclomaticComplexityDelta,
    int MaxCyclomaticComplexityDelta,
    int MaxNestingDepthDelta,
    int MutablePropertySetterDelta,
    int MutableCollectionMentionDelta,
    int NullAndSuppressionDelta,
    int AmbientAndIoDelta,
    int BroadCatchDelta,
    int SwitchDiscardArmDelta,
    int NativeUnionDelta,
    double SimplicitySafetyScoreDelta)
{
    public static ScorecardDelta Compute(CodeMetricsSummary oldSummary, CodeMetricsSummary newSummary)
    {
        var oldNullSup = oldSummary.NullForgivingCount + oldSummary.NullableDisableDirectiveCount + oldSummary.PragmaSuppressionCount;
        var newNullSup = newSummary.NullForgivingCount + newSummary.NullableDisableDirectiveCount + newSummary.PragmaSuppressionCount;
        var oldEffects = oldSummary.AmbientInputCallCount + oldSummary.DirectIoMentionCount;
        var newEffects = newSummary.AmbientInputCallCount + newSummary.DirectIoMentionCount;
        return new ScorecardDelta(
            newSummary.FileCount - oldSummary.FileCount,
            newSummary.Sloc - oldSummary.Sloc,
            PercentChange(oldSummary.Sloc, newSummary.Sloc),
            newSummary.MethodCount - oldSummary.MethodCount,
            newSummary.TotalCyclomaticComplexity - oldSummary.TotalCyclomaticComplexity,
            PercentChange(oldSummary.TotalCyclomaticComplexity, newSummary.TotalCyclomaticComplexity),
            Math.Round(newSummary.AverageCyclomaticComplexity - oldSummary.AverageCyclomaticComplexity, 2),
            newSummary.MaxCyclomaticComplexity - oldSummary.MaxCyclomaticComplexity,
            newSummary.MaxNestingDepth - oldSummary.MaxNestingDepth,
            newSummary.MutablePropertySetterCount - oldSummary.MutablePropertySetterCount,
            newSummary.MutableCollectionMentionCount - oldSummary.MutableCollectionMentionCount,
            newNullSup - oldNullSup,
            newEffects - oldEffects,
            newSummary.BroadCatchCount - oldSummary.BroadCatchCount,
            newSummary.SwitchDiscardArmCount - oldSummary.SwitchDiscardArmCount,
            newSummary.NativeUnionCount - oldSummary.NativeUnionCount,
            Math.Round(newSummary.SimplicitySafetyScore - oldSummary.SimplicitySafetyScore, 2));
    }

    private static double PercentChange(int oldValue, int newValue) =>
        oldValue == 0 ? 0.0 : Math.Round(((double)(newValue - oldValue) / oldValue) * 100.0, 2);
}

public sealed record ArchiveScorecard(
    string SchemaVersion,
    string Scope,
    string Formula,
    bool HasArchiveBaseline,
    CodeMetricsSummary Archived,
    CodeMetricsSummary Active,
    ScorecardDelta Delta,
    ImmutableArray<FileComplexityMetrics> TopArchivedHotspots,
    ImmutableArray<FileComplexityMetrics> TopActiveHotspots,
    string Disclaimer)
{
    public const string CurrentSchemaVersion = "csassay-scorecard/0.1";
    public const string DefaultDisclaimer =
        "This score compares syntax and complexity. Run cs-assay verify and separate tests to check compilation, security and behavior.";

    public static ArchiveScorecard Create(
        string scope,
        ImmutableArray<FileComplexityMetrics> archivedFiles,
        ImmutableArray<FileComplexityMetrics> activeFiles)
    {
        var oldSummary = CodeMetricsSummary.Aggregate(archivedFiles);
        var newSummary = CodeMetricsSummary.Aggregate(activeFiles);
        var hasArchive = !archivedFiles.IsDefaultOrEmpty;
        var delta = hasArchive
            ? ScorecardDelta.Compute(oldSummary, newSummary)
            : new ScorecardDelta(0, 0, 0.0, 0, 0, 0.0, 0.0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0.0);
        return new ArchiveScorecard(
            CurrentSchemaVersion,
            scope,
            CodeMetricsSummary.ScoringFormula,
            hasArchive,
            oldSummary,
            newSummary,
            delta,
            TopHotspots(archivedFiles),
            TopHotspots(activeFiles),
            DefaultDisclaimer);
    }

    private static ImmutableArray<FileComplexityMetrics> TopHotspots(ImmutableArray<FileComplexityMetrics> files) =>
        files.IsDefaultOrEmpty
            ? []
            : files
                .OrderByDescending(file => file.TotalCyclomaticComplexity)
                .ThenByDescending(file => file.MaxNestingDepth)
                .ThenByDescending(file => file.Sloc)
                .ThenBy(file => file.Path, StringComparer.Ordinal)
                .Take(15)
                .ToImmutableArray();
}

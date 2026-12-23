using System.Collections.Immutable;

namespace CsAssay.Domain;

/// <summary>Pure directory-segment matching for archive comparison folders.</summary>
public static class ArchivePaths
{
    public static readonly ImmutableArray<string> DefaultDirectories = ["_archive"];

    private static readonly ImmutableHashSet<string> IgnoredBuildDirectories =
        ImmutableHashSet.Create(
            StringComparer.Ordinal,
            "bin",
            "obj",
            ".git",
            "node_modules");

    private static readonly ImmutableHashSet<string> IgnoredBuildDirectoriesIgnoreCase =
        ImmutableHashSet.Create(
            StringComparer.OrdinalIgnoreCase,
            "bin",
            "obj",
            ".git",
            "node_modules");

    public static bool IsValidDirectoryName(string name) =>
        !string.IsNullOrWhiteSpace(name) &&
        string.Equals(name, name.Trim(), StringComparison.Ordinal) &&
        name is not ("." or "..") &&
        !name.Contains('/', StringComparison.Ordinal) &&
        !name.Contains('\\', StringComparison.Ordinal) &&
        !name.Contains(':', StringComparison.Ordinal) &&
        !name.Contains('\0', StringComparison.Ordinal);

    public static bool IsIgnoredBuildDirectory(string segment, bool caseInsensitive) =>
        caseInsensitive
            ? IgnoredBuildDirectoriesIgnoreCase.Contains(segment)
            : IgnoredBuildDirectories.Contains(segment);

    public static bool IsArchiveSegment(
        string segment,
        ImmutableArray<string> archiveDirectories,
        bool caseInsensitive)
    {
        if (archiveDirectories.IsDefaultOrEmpty || string.IsNullOrEmpty(segment))
        {
            return false;
        }

        var comparison = caseInsensitive
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        return archiveDirectories.Any(dir => string.Equals(dir, segment, comparison));
    }

    public static bool IsArchivedFile(
        string path,
        string rootPath,
        ImmutableArray<string> archiveDirectories,
        bool caseInsensitive)
    {
        var candidate = RelativeOrSelf(path, rootPath, caseInsensitive);
        if (candidate.Length == 0)
        {
            return false;
        }

        var segments = candidate.Split('/');
        for (var index = 0; index < segments.Length - 1; index++)
        {
            if (IsArchiveSegment(segments[index], archiveDirectories, caseInsensitive))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsArchivedDirectory(
        string path,
        string rootPath,
        ImmutableArray<string> archiveDirectories,
        bool caseInsensitive)
    {
        var candidate = RelativeOrSelf(path, rootPath, caseInsensitive);
        if (candidate.Length == 0)
        {
            return false;
        }

        return candidate.Split('/').Any(segment =>
            IsArchiveSegment(segment, archiveDirectories, caseInsensitive));
    }

    private static string RelativeOrSelf(
        string path,
        string rootPath,
        bool caseInsensitive)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        var normalizedPath = Fingerprints.NormalizePath(path);
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            return IsRooted(normalizedPath) ? string.Empty : normalizedPath;
        }

        var normalizedRoot = Fingerprints.NormalizePath(rootPath).TrimEnd('/');
        if (normalizedRoot.Length == 0)
        {
            return normalizedPath;
        }

        var comparison = caseInsensitive
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        var rootPrefix = normalizedRoot + "/";
        if (normalizedPath.StartsWith(rootPrefix, comparison))
        {
            return normalizedPath[rootPrefix.Length..];
        }

        if (string.Equals(normalizedPath, normalizedRoot, comparison))
        {
            return string.Empty;
        }

        return IsRooted(normalizedPath) ? string.Empty : normalizedPath;
    }

    private static bool IsRooted(string normalizedPath) =>
        normalizedPath.StartsWith('/') ||
        normalizedPath.StartsWith("//", StringComparison.Ordinal) ||
        normalizedPath.Length >= 3 &&
        char.IsAsciiLetter(normalizedPath[0]) &&
        normalizedPath[1] == ':' &&
        normalizedPath[2] == '/';
}

public enum AdoptionMode
{
    Auto,
    Greenfield,
    Brownfield
}

public enum ProjectScaleKind
{
    Unknown,
    Greenfield,
    EnterpriseBrownfield
}

public sealed record ArchivedCodeEvidence(
    string Path,
    string Reason,
    bool Excluded,
    string Sha256);

public sealed record ProjectScaleAssessment(
    ProjectScaleKind Kind,
    int ActiveSourceFileCount,
    int ArchivedSourceFileCount,
    int Threshold,
    int ProjectCount,
    bool IsHelloWorldCandidate,
    string Guidance)
{
    public const int DefaultBrownfieldFileThreshold = 10;

    public AdoptionMode EffectiveMode { get; init; } = AdoptionMode.Auto;

    public static ProjectScaleAssessment Unknown { get; } = new(
        ProjectScaleKind.Unknown,
        ActiveSourceFileCount: 0,
        ArchivedSourceFileCount: 0,
        Threshold: DefaultBrownfieldFileThreshold,
        ProjectCount: 0,
        IsHelloWorldCandidate: false,
        Guidance: "Source scale was not observed.");

    public static ProjectScaleAssessment Classify(
        int activeSourceFileCount,
        int archivedSourceFileCount,
        int projectCount,
        ImmutableArray<string> archiveDirectories = default,
        int threshold = DefaultBrownfieldFileThreshold,
        AdoptionMode requestedMode = AdoptionMode.Auto,
        bool hasLegacySignals = true)
    {
        var effectiveThreshold = threshold < 1 ? DefaultBrownfieldFileThreshold : threshold;
        var active = Math.Max(0, activeSourceFileCount);
        var archived = Math.Max(0, archivedSourceFileCount);
        var projects = Math.Max(0, projectCount);
        var archiveLabel = archiveDirectories.IsDefaultOrEmpty
            ? "(none configured)"
            : string.Join(", ", archiveDirectories);
        var primaryArchive = archiveDirectories.IsDefaultOrEmpty
            ? "_archive"
            : archiveDirectories[0];

        if (active == 0 && archived == 0 && projects == 0)
        {
            return Unknown with { Threshold = effectiveThreshold, EffectiveMode = requestedMode };
        }

        var isBrownfield = requestedMode switch
        {
            AdoptionMode.Greenfield => false,
            AdoptionMode.Brownfield => true,
            AdoptionMode.Auto => active > effectiveThreshold && (hasLegacySignals || archived > 0),
            _ => active > effectiveThreshold
        };

        var scopeText = projects > 0
            ? $"across {projects} project(s)"
            : "project graph not yet evaluated";

        if (isBrownfield)
        {
            var archivedNote = archived > 0
                ? $" {archived} archived .cs file(s) in [{archiveLabel}] are excluded from active findings for side-by-side comparison and scorecarding."
                : !archiveDirectories.IsDefault && archiveDirectories.IsEmpty
                    ? " Archive comparison is disabled."
                    : $" No archived .cs files detected yet. Keep comparison copies outside compilation in {primaryArchive}/.";
            return new ProjectScaleAssessment(
                ProjectScaleKind.EnterpriseBrownfield,
                active,
                archived,
                effectiveThreshold,
                projects,
                IsHelloWorldCandidate: false,
                Guidance:
                    $"Brownfield adoption mode ({active} active .cs files, threshold {effectiveThreshold}; {scopeText}). " +
                    $"Apply strict enforcement incrementally one <= {effectiveThreshold}-file slice at a time.{archivedNote} " +
                    "Use scorecard deltas and behavioral parity tests before retiring legacy code.")
            {
                EffectiveMode = AdoptionMode.Brownfield
            };
        }

        var isHelloWorld = projects <= 1 && active <= 3;
        var archiveSuffix = archived > 0
            ? $" {archived} archived .cs file(s) in [{archiveLabel}] remain excluded from active analysis for comparison."
            : string.Empty;
        var label = active > effectiveThreshold
            ? "Greenfield mode (scaled)"
            : isHelloWorld
                ? "Hello-world / minimal greenfield scope"
                : "Small greenfield scope";
        var countNote = active > effectiveThreshold
            ? $"{active} active .cs files; {scopeText}"
            : $"{active} active .cs files <= threshold {effectiveThreshold}";
        return new ProjectScaleAssessment(
            ProjectScaleKind.Greenfield,
            active,
            archived,
            effectiveThreshold,
            projects,
            isHelloWorld,
            Guidance:
                $"{label} ({countNote}). " +
                "Full CSharpAssay enforcement applies directly with no archive workflow required." +
                archiveSuffix)
        {
            EffectiveMode = AdoptionMode.Greenfield
        };
    }
}

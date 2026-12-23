using System.Collections.Immutable;
using CsAssay.Domain;

namespace CsAssay.Domain.Tests;

public sealed class ProjectScaleAndArchiveTests
{
    [Fact]
    public void Ten_or_fewer_active_files_are_greenfield_and_small_single_project_is_hello_world()
    {
        var hello = ProjectScaleAssessment.Classify(2, 0, 1, ArchivePaths.DefaultDirectories);
        Assert.Equal(ProjectScaleKind.Greenfield, hello.Kind);
        Assert.True(hello.IsHelloWorldCandidate);

        var boundary = ProjectScaleAssessment.Classify(10, 0, 1, ArchivePaths.DefaultDirectories);
        Assert.Equal(ProjectScaleKind.Greenfield, boundary.Kind);
        Assert.False(boundary.IsHelloWorldCandidate);
    }

    [Fact]
    public void More_than_ten_active_files_are_enterprise_brownfield_with_archive_guidance()
    {
        var assessment = ProjectScaleAssessment.Classify(11, 0, 2, ArchivePaths.DefaultDirectories);
        Assert.Equal(ProjectScaleKind.EnterpriseBrownfield, assessment.Kind);
        Assert.False(assessment.IsHelloWorldCandidate);
        Assert.Contains("_archive/", assessment.Guidance, StringComparison.Ordinal);

        var withArchive = ProjectScaleAssessment.Classify(42, 12, 3, ArchivePaths.DefaultDirectories);
        Assert.Equal(ProjectScaleKind.EnterpriseBrownfield, withArchive.Kind);
        Assert.Contains("12 archived .cs file(s)", withArchive.Guidance, StringComparison.Ordinal);
    }

    [Fact]
    public void Archived_file_matching_ignores_parent_above_root_and_file_names()
    {
        Assert.True(ArchivePaths.IsArchivedFile("/repo/_archive/Old.cs", "/repo", ["_archive"], false));
        Assert.True(ArchivePaths.IsArchivedFile("/repo/src/Core/_archive/sub/Old.cs", "/repo", ["_archive"], false));
        Assert.False(ArchivePaths.IsArchivedFile("/repo/src/_archive.cs", "/repo", ["_archive"], false));
        Assert.False(ArchivePaths.IsArchivedFile("/_archive/repo/src/Active.cs", "/_archive/repo", ["_archive"], false));
        Assert.False(ArchivePaths.IsArchivedFile("/repo/src/_ARCHIVE/Old.cs", "/repo", ["_archive"], false));
        Assert.True(ArchivePaths.IsArchivedFile("/repo/src/_ARCHIVE/Old.cs", "/repo", ["_archive"], true));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("c:")]
    [InlineData(" _archive")]
    public void Rejects_invalid_archive_directory_names(string name) =>
        Assert.False(ArchivePaths.IsValidDirectoryName(name));

    [Fact]
    public void Policy_parser_defaults_and_validates_archive_directories()
    {
        ImmutableArray<string> known = ["CSAI0001", "CSAP0001"];
        var defaultPolicy = PolicyParser.Parse("{\"profile\":\"native\"}", known);
        Assert.Equal(["_archive"], defaultPolicy.ArchiveDirectories);

        var custom = PolicyParser.Parse("{\"profile\":\"native\",\"archiveDirectories\":[\"_legacy\"]}", known);
        Assert.Equal(["_legacy"], custom.ArchiveDirectories);

        var disabled = PolicyParser.Parse("{\"profile\":\"native\",\"archiveDirectories\":[]}", known);
        Assert.Empty(disabled.ArchiveDirectories);

        Assert.Throws<InvalidDataException>(() =>
            PolicyParser.Parse("{\"profile\":\"native\",\"archiveDirectories\":[\"../escape\"]}", known));

        Assert.Equal(AdoptionMode.Auto, defaultPolicy.Mode);
        Assert.Equal(AdoptionMode.Greenfield, PolicyParser.Parse("{\"profile\":\"native\",\"mode\":\"greenfield\"}", known).Mode);
        Assert.Equal(AdoptionMode.Brownfield, PolicyParser.Parse("{\"profile\":\"native\",\"mode\":\"brownfield\"}", known).Mode);
        Assert.Throws<InvalidDataException>(() =>
            PolicyParser.Parse("{\"profile\":\"native\",\"mode\":\"chaos\"}", known));
    }

    [Fact]
    public void Clean_large_greenfield_project_stays_greenfield_while_legacy_signals_trigger_brownfield()
    {
        var cleanLarge = ProjectScaleAssessment.Classify(
            activeSourceFileCount: 250,
            archivedSourceFileCount: 0,
            projectCount: 5,
            ArchivePaths.DefaultDirectories,
            requestedMode: AdoptionMode.Auto,
            hasLegacySignals: false);
        Assert.Equal(ProjectScaleKind.Greenfield, cleanLarge.Kind);
        Assert.Equal(AdoptionMode.Greenfield, cleanLarge.EffectiveMode);

        var forcedGreenfield = ProjectScaleAssessment.Classify(
            activeSourceFileCount: 500,
            archivedSourceFileCount: 0,
            projectCount: 10,
            ArchivePaths.DefaultDirectories,
            requestedMode: AdoptionMode.Greenfield,
            hasLegacySignals: true);
        Assert.Equal(ProjectScaleKind.Greenfield, forcedGreenfield.Kind);

        var forcedBrownfieldSmall = ProjectScaleAssessment.Classify(
            activeSourceFileCount: 4,
            archivedSourceFileCount: 0,
            projectCount: 1,
            ArchivePaths.DefaultDirectories,
            requestedMode: AdoptionMode.Brownfield,
            hasLegacySignals: false);
        Assert.Equal(ProjectScaleKind.EnterpriseBrownfield, forcedBrownfieldSmall.Kind);

        var doctorUnloaded = ProjectScaleAssessment.Classify(15, 0, 0, ArchivePaths.DefaultDirectories, requestedMode: AdoptionMode.Auto, hasLegacySignals: true);
        Assert.Contains("project graph not yet evaluated", doctorUnloaded.Guidance, StringComparison.Ordinal);
        Assert.DoesNotContain("0 project(s)", doctorUnloaded.Guidance, StringComparison.Ordinal);
    }
}

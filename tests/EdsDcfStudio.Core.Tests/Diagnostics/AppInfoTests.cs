using EdsDcfStudio.Core.Diagnostics;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Tests.Diagnostics;

public sealed class AppInfoTests
{
    [Theory]
    [InlineData("0.4.0+3f2c1a9d8e7b6a5f4e3d2c1b0a99887766554433", "0.4.0", "3f2c1a9d8e7b6a5f4e3d2c1b0a99887766554433")]
    [InlineData("0.4.1-ci.7+3f2c1a9d", "0.4.1-ci.7", "3f2c1a9d")]
    [InlineData("0.0.0", "0.0.0", null)]
    [InlineData("1.2.3+", "1.2.3", null)]
    public void The_informational_version_splits_into_version_and_commit(string informational, string version, string? commit)
        => AppInfo.SplitInformationalVersion(informational).Should().Be((version, commit));

    [Fact]
    public void Commits_are_quoted_by_their_first_eight_characters()
    {
        AppInfo info = Sample() with { Commit = "3f2c1a9d8e7b6a5f4e3d2c1b0a99887766554433" };

        info.ShortCommit.Should().Be("3f2c1a9d");
        (info with { Commit = null }).ShortCommit.Should().BeNull();
    }

    [Fact]
    public void The_running_application_reports_its_runtime_platform_and_library()
    {
        AppInfo info = AppInfo.FromAssembly(typeof(DeviceDocument).Assembly);

        info.Version.Should().NotBeNullOrWhiteSpace();
        info.Runtime.Should().StartWith(".NET");
        info.OperatingSystem.Should().NotBeNullOrWhiteSpace();
        info.EdsDcfNetVersion.Should().MatchRegex(@"^\d+\.\d+\.\d+");
        info.UiFrameworkVersion.Should().BeNull("no UI framework assembly was given");
    }

    [Fact]
    public void The_report_holds_everything_a_bug_report_needs()
        => Sample().ToReport().ReplaceLineEndings("\n").Should().Be(
            """
            EdsDcf Studio 0.4.0
            Commit: 3f2c1a9d
            EdsDcfNet: 1.18.0
            Avalonia: 12.2.2
            Runtime: .NET 10.0.1
            Platform: macOS 15.2 (Arm64)
            """.ReplaceLineEndings("\n"));

    private static AppInfo Sample() => new("0.4.0", "3f2c1a9d", ".NET 10.0.1", "macOS 15.2", "Arm64", "1.18.0", "12.2.2");
}

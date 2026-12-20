namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class AboutViewModelTests
{
    [Fact]
    public void The_about_panel_states_version_commit_runtime_and_platform()
    {
        var harness = new Harness();

        harness.About.Should().BeEquivalentTo(new
        {
            Version = "0.4.0",
            Commit = "3f2c1a9d",
            Runtime = ".NET 10.0.1",
            Platform = "TestOS 1.0 (Arm64)",
            EdsDcfNetVersion = "1.18.0",
            UiFrameworkVersion = "12.2.2",
        });
    }

    [Fact]
    public void A_build_without_a_recorded_commit_says_so_in_the_current_language()
    {
        var harness = new Harness(info: Harness.Info with { Commit = null });
        harness.About.Commit.Should().Be("unknown");

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");

        harness.About.Commit.Should().Be("unbekannt");
    }

    [Fact]
    public void The_report_for_the_clipboard_stays_english_and_carries_the_full_commit()
    {
        var harness = new Harness(systemCulture: "ja-JP");

        harness.About.Report.Should().Contain("EdsDcf Studio 0.4.0").And.Contain("Commit: 3f2c1a9d8e7b6a5f");
    }

    [Fact]
    public void The_project_links_point_to_the_repository_and_to_sponsoring()
    {
        var harness = new Harness();

        harness.About.RepositoryUrl.Should().Be(new Uri("https://github.com/dborgards/eds-dcf-studio"));
        harness.About.SponsorUrl.Should().Be(new Uri("https://github.com/sponsors/dborgards"));
        harness.About.IssuesUrl.AbsoluteUri.Should().StartWith("https://github.com/dborgards/eds-dcf-studio/issues");
    }
}

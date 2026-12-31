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
    public async Task The_manual_opens_in_the_language_of_the_application()
    {
        var manual = new FakeManual();
        var harness = new Harness(manual: manual);

        await harness.About.OpenManualCommand.ExecuteAsync(null);
        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");
        await harness.About.OpenManualCommand.ExecuteAsync(null);

        manual.Opened.Should().Equal("en", "de");
    }

    [Fact]
    public async Task A_manual_that_does_not_open_is_reported_in_the_status_bar()
    {
        var harness = new Harness(manual: new FakeManual(opens: false));

        await harness.About.OpenManualCommand.ExecuteAsync(null);

        harness.Main.StatusText.Should().Contain("studio.eds-dcf.net");
    }

    [Fact]
    public async Task The_page_of_the_latest_release_opens_only_when_the_user_asks()
    {
        var releases = new FakeReleasePage();
        var harness = new Harness(releases: releases);
        releases.Opened.Should().Be(0);

        await harness.About.OpenReleasesCommand.ExecuteAsync(null);
        releases.Opened.Should().Be(1);

        harness.Main.Palette.Open();
        harness.Main.Palette.Query = "update";
        harness.Main.Palette.Results.Should().ContainSingle(r => r.Title == "Look for a new version");
        harness.Main.Palette.Query = "look for a new version";
        harness.Main.Palette.RunSelected();
        releases.Opened.Should().Be(2);
    }

    [Fact]
    public async Task A_release_page_that_does_not_open_is_reported_in_the_status_bar()
    {
        var harness = new Harness(releases: new FakeReleasePage(opens: false));

        await harness.About.OpenReleasesCommand.ExecuteAsync(null);

        harness.Main.StatusText.Should().Contain("github.com/dborgards/eds-dcf-studio/releases");
    }

    [Fact]
    public void Where_a_store_updates_the_application_nothing_points_to_the_releases()
    {
        var harness = new Harness();

        harness.About.OffersReleases.Should().BeFalse();
        harness.About.OpenReleasesCommand.CanExecute(null).Should().BeFalse();
        harness.Main.Palette.Open();
        harness.Main.Palette.Query = "look for a new version";
        harness.Main.Palette.Results.Should().NotContain(r => r.Title == "Look for a new version");
    }

    [Fact]
    public void The_project_links_point_to_the_repository_and_to_sponsoring()
    {
        var harness = new Harness();

        harness.About.RepositoryUrl.Should().Be(new Uri("https://github.com/dborgards/eds-dcf-studio"));
        harness.About.SponsorUrl.Should().Be(new Uri("https://github.com/sponsors/dborgards"));
        harness.About.IssuesUrl.AbsoluteUri.Should().StartWith("https://github.com/dborgards/eds-dcf-studio/issues");
    }

    [Fact]
    public void The_vendor_list_is_named_with_the_day_of_its_copy_in_the_language()
    {
        var harness = new Harness();
        DateOnly day = EdsDcfStudio.Core.Vendors.VendorDirectory.Bundled.AsOf!.Value;

        harness.About.VendorList.Should().Contain("can-cia.org").And.Contain(day.ToString("d", harness.Localizer.Culture));

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");

        harness.About.VendorList.Should().StartWith("Herstellernamen").And.Contain(day.ToString("d", harness.Localizer.Culture));
    }
}

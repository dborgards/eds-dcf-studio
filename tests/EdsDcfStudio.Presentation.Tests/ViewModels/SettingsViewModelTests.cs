using EdsDcfStudio.Core.Settings;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class SettingsViewModelTests
{
    [Fact]
    public void Without_stored_settings_language_and_theme_follow_the_system()
    {
        var harness = new Harness(systemCulture: "it-IT");

        harness.Settings.SelectedLanguage.Tag.Should().BeNull();
        harness.Settings.SelectedTheme.Preference.Should().Be(ThemePreference.System);
        harness.Localizer.Language.Tag.Should().Be("it");
        harness.Theme.Applied.Should().Equal(ThemePreference.System);
        harness.Store.Saves.Should().Be(0, "nothing was chosen, so nothing is written");
    }

    [Fact]
    public void Stored_settings_are_applied_at_start_up()
    {
        var harness = new Harness(stored: new AppSettings { Language = "ko", Theme = ThemePreference.Dark });

        harness.Settings.SelectedLanguage.Tag.Should().Be("ko");
        harness.Settings.SelectedTheme.Preference.Should().Be(ThemePreference.Dark);
        harness.Localizer.Language.Tag.Should().Be("ko");
        harness.Theme.Applied.Should().Equal(ThemePreference.Dark);
    }

    [Fact]
    public void Folding_the_problems_panel_is_stored_and_keeps_what_others_stored()
    {
        var harness = new Harness(stored: new AppSettings { Language = "de" });
        harness.Store.Save(harness.Store.Current with { RecentFiles = ["a.eds"] });
        int saves = harness.Store.Saves;

        harness.Settings.ToggleProblemsCommand.Execute(null);

        harness.Settings.ProblemsCollapsed.Should().BeTrue();
        harness.Store.Current.ProblemsCollapsed.Should().BeTrue();
        harness.Store.Current.RecentFiles.Should().Equal("a.eds");
        harness.Store.Current.Language.Should().Be("de");
        harness.Store.Saves.Should().Be(saves + 1);

        harness.Settings.ToggleProblemsCommand.Execute(null);

        harness.Settings.ProblemsCollapsed.Should().BeFalse();
        harness.Store.Current.ProblemsCollapsed.Should().BeFalse();
    }

    [Fact]
    public void A_folded_problems_panel_is_folded_again_at_start_up()
    {
        var harness = new Harness(stored: new AppSettings { ProblemsCollapsed = true });

        harness.Settings.ProblemsCollapsed.Should().BeTrue();
        harness.Store.Saves.Should().Be(0, "nothing was changed, so nothing is written");
    }

    [Fact]
    public void Choosing_a_language_switches_immediately_and_is_stored()
    {
        var harness = new Harness();

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");

        harness.Localizer.Language.Tag.Should().Be("de");
        harness.Store.Current.Language.Should().Be("de");
    }

    [Fact]
    public void Choosing_a_theme_switches_immediately_and_is_stored()
    {
        var harness = new Harness();

        harness.Settings.SelectedTheme = harness.Settings.Themes.Single(t => t.Preference == ThemePreference.Light);

        harness.Theme.Applied.Should().Equal(ThemePreference.System, ThemePreference.Light);
        harness.Store.Current.Theme.Should().Be(ThemePreference.Light);
    }

    [Fact]
    public void Returning_to_the_system_default_clears_the_stored_language()
    {
        var harness = new Harness(systemCulture: "es-ES", stored: new AppSettings { Language = "ja" });

        harness.Settings.SelectedLanguage = harness.Settings.Languages[0];

        harness.Localizer.Language.Tag.Should().Be("es");
        harness.Store.Current.Language.Should().BeNull();
    }

    [Fact]
    public void The_selectors_offer_the_system_entry_first_and_are_relabelled_with_the_language()
    {
        var harness = new Harness();
        harness.Settings.Languages.Select(l => l.DisplayName).Should()
            .Equal("System default", "English", "Deutsch", "Français", "Español", "Italiano", "简体中文", "한국어", "日本語");
        harness.Settings.Themes.Select(t => t.DisplayName).Should().Equal("System", "Light", "Dark");

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "fr");

        harness.Settings.Languages[0].DisplayName.Should().Be("Par défaut du système");
        harness.Settings.Themes.Select(t => t.DisplayName).Should().Equal("Système", "Clair", "Sombre");
    }
}

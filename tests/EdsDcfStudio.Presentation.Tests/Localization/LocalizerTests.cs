using System.Globalization;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.Tests.Localization;

public sealed class LocalizerTests
{
    [Theory]
    [InlineData("en-US", "en")]
    [InlineData("de-AT", "de")]
    [InlineData("fr-CA", "fr")]
    [InlineData("es-MX", "es")]
    [InlineData("it-CH", "it")]
    [InlineData("zh-CN", "zh-Hans")]
    [InlineData("zh-TW", "zh-Hans")]
    [InlineData("ko-KR", "ko")]
    [InlineData("ja-JP", "ja")]
    [InlineData("pt-BR", "en")]
    public void The_system_culture_resolves_to_the_closest_shipped_language(string systemCulture, string expectedTag)
        => AppLanguages.Resolve(CultureInfo.GetCultureInfo(systemCulture)).Tag.Should().Be(expectedTag);

    [Fact]
    public void A_new_localizer_follows_the_system_language()
    {
        var localizer = new Localizer(CultureInfo.GetCultureInfo("de-DE"));

        localizer.FollowsSystem.Should().BeTrue();
        localizer.Language.Tag.Should().Be("de");
        localizer["Theme_Dark"].Should().Be("Dunkel");
    }

    [Fact]
    public void Switching_the_language_changes_the_text_and_announces_it()
    {
        var localizer = new Localizer(CultureInfo.GetCultureInfo("en-US"));
        int announcements = 0;
        localizer.LanguageChanged += (_, _) => announcements++;

        localizer.SetLanguage("ja");

        localizer.FollowsSystem.Should().BeFalse();
        localizer["Common_Cancel"].Should().Be("キャンセル");
        announcements.Should().Be(1);
    }

    [Fact]
    public void Setting_no_language_returns_to_the_system_language()
    {
        var localizer = new Localizer(CultureInfo.GetCultureInfo("fr-FR"));
        localizer.SetLanguage("ko");

        localizer.SetLanguage(null);

        localizer.FollowsSystem.Should().BeTrue();
        localizer.Language.Tag.Should().Be("fr");
    }

    [Fact]
    public void An_explicit_choice_of_the_system_language_is_still_an_explicit_choice()
    {
        var localizer = new Localizer(CultureInfo.GetCultureInfo("en-US"));

        localizer.SetLanguage("en");

        localizer.FollowsSystem.Should().BeFalse("the user picked English; a later change of the system language must not override that");
    }

    [Fact]
    public void A_missing_key_is_visible_instead_of_silently_empty()
        => new Localizer(CultureInfo.GetCultureInfo("en-US"))["No_Such_Key"].Should().Be("!No_Such_Key!");

    [Fact]
    public void Arguments_are_filled_into_the_translated_pattern()
        => new Localizer(CultureInfo.GetCultureInfo("de-DE")).Format("Issues_Summary", 2, 3)
            .Should().Be("2 Fehler, 3 Warnungen");
}

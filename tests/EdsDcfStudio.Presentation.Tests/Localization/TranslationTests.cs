using System.Globalization;
using System.Text.RegularExpressions;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.Tests.Localization;

/// <summary>
/// Guards the translations: a key missing in one language, or a placeholder dropped in
/// translation, would otherwise only show up in front of a user of that language.
/// </summary>
public sealed partial class TranslationTests
{
    public static TheoryData<string> Languages => [.. AppLanguages.All.Select(l => l.Tag)];

    [Fact]
    public void The_application_ships_the_eight_agreed_languages()
        => AppLanguages.All.Select(l => l.Tag)
            .Should().Equal("en", "de", "fr", "es", "it", "zh-Hans", "ko", "ja");

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_language_translates_every_key(string tag)
        => Localizer.ReadKeys(CultureInfo.GetCultureInfo(tag)).Should().BeEquivalentTo(Localizer.Keys);

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_translation_keeps_the_placeholders_of_the_english_text(string tag)
    {
        CultureInfo culture = CultureInfo.GetCultureInfo(tag);

        foreach (string key in Localizer.Keys)
        {
            string english = Localizer.ReadValue(key, CultureInfo.InvariantCulture)!;
            string translated = Localizer.ReadValue(key, culture)!;

            translated.Should().NotBeNullOrWhiteSpace($"'{key}' needs a text in {tag}");
            Placeholders(translated).Should().BeEquivalentTo(Placeholders(english), $"'{key}' in {tag} must use the same placeholders");
        }
    }

    internal static IEnumerable<string> Placeholders(string text)
        => PlaceholderPattern().Matches(text).Select(m => m.Value).Distinct().Order();

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex PlaceholderPattern();
}

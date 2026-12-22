using System.Globalization;
using EdsDcfNet.Validation;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.Tests.Localization;

/// <summary>
/// Guards the plain-language rule texts (ADR 0014): they follow the rule catalogue of EdsDcfNet,
/// so a rule the library adds, renames or drops cannot go unnoticed.
/// </summary>
public sealed class RuleTextTests
{
    private static readonly string[] Parts = ["Title", "Explanation", "Action"];

    private static string[] CatalogueCodes => [.. CanOpenValidationRuleCatalog.All.Select(r => r.Id).Distinct(StringComparer.Ordinal)];

    private static string[] NeutralKeys => [.. Localizer.ReadRuleKeys(CultureInfo.InvariantCulture)];

    public static TheoryData<string> Languages => TranslationTests.Languages;

    [Fact]
    public void Every_rule_of_the_catalogue_has_a_title_an_explanation_and_an_action()
    {
        string[] keys = NeutralKeys;

        foreach (string code in CatalogueCodes)
        {
            foreach (string part in Parts)
            {
                keys.Should().Contain($"{code}_{part}", $"rule {code} needs its {part}");
            }

            var localizer = new Localizer(CultureInfo.GetCultureInfo("en-US"));
            RuleText? text = localizer.FindRuleText(code);
            text.Should().NotBeNull($"rule {code} has texts");
            text!.Title.Should().NotBeNullOrWhiteSpace(code);
            text.Explanation.Should().NotBeNullOrWhiteSpace(code);
            text.Action.Should().NotBeNullOrWhiteSpace(code);
        }
    }

    [Fact]
    public void No_text_is_kept_for_a_code_the_catalogue_does_not_know()
    {
        string[] codes = CatalogueCodes;

        NeutralKeys.Where(k => !codes.Any(c => Parts.Any(p => k == $"{c}_{p}")))
            .Should().BeEmpty("a rule that left the catalogue takes its texts with it");
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_language_translates_every_rule_text(string tag)
        => Localizer.ReadRuleKeys(CultureInfo.GetCultureInfo(tag)).Should().BeEquivalentTo(NeutralKeys);

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_translated_rule_text_keeps_the_placeholders_of_the_english_text(string tag)
    {
        CultureInfo culture = CultureInfo.GetCultureInfo(tag);

        foreach (string key in NeutralKeys)
        {
            string english = Localizer.ReadRuleValue(key, CultureInfo.InvariantCulture)!;
            string? translated = Localizer.ReadRuleValue(key, culture);

            translated.Should().NotBeNullOrWhiteSpace($"'{key}' needs a text in {tag}");
            TranslationTests.Placeholders(translated!).Should()
                .BeEquivalentTo(TranslationTests.Placeholders(english), $"'{key}' in {tag} must use the same placeholders");
        }
    }

    [Fact]
    public void An_unknown_code_has_no_text()
    {
        var localizer = new Localizer(CultureInfo.GetCultureInfo("en-US"));

        localizer.FindRuleText("NOPE999").Should().BeNull();
        localizer.FindRuleText("").Should().BeNull();
        localizer.FindRuleText(null).Should().BeNull();
    }

    [Fact]
    public void The_texts_follow_the_language()
    {
        var localizer = new Localizer(CultureInfo.GetCultureInfo("en-US"));
        string code = CatalogueCodes[0];
        RuleText english = localizer.FindRuleText(code)!;

        localizer.SetLanguage("de");

        localizer.FindRuleText(code).Should().NotBe(english);
    }
}

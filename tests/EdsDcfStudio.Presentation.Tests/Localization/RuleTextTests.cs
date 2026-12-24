using System.Globalization;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.Tests.Localization;

/// <summary>
/// Guards the plain-language rule texts (ADR 0014): they follow the rule catalogue of EdsDcfNet,
/// so a rule the library adds, renames or drops cannot go unnoticed. The studio's own rules
/// (ADR 0035) are held to the same.
/// </summary>
public sealed class RuleTextTests
{
    private static readonly string[] Parts = ["Title", "Explanation", "Action"];

    private static string[] CatalogueCodes => [.. CanOpenValidationRuleCatalog.All.Concat(DataSheetCheck.Rules).Select(r => r.Id).Distinct(StringComparer.Ordinal)];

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
    public void No_text_is_kept_for_a_code_or_cause_the_catalogue_does_not_know()
    {
        string[] codes = CatalogueCodes;

        string[] ids = [.. codes, .. codes.SelectMany(c => CanOpenValidationRuleCatalog.GetCauses(c))];

        NeutralKeys.Where(k => !ids.Any(c => Parts.Any(p => k == $"{c}_{p}")))
            .Should().BeEmpty("a rule or cause that left the catalogue, or was renamed, takes its texts with it");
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

    // Texts per cause are optional; a cause that has any has all three, in all languages.
    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_cause_with_a_text_has_all_three_parts_in_every_language(string tag)
    {
        string[] causes = [.. NeutralKeys.Where(k => k.Contains('.', StringComparison.Ordinal))
            .Select(k => k[..k.LastIndexOf('_')])
            .Distinct(StringComparer.Ordinal)];
        CultureInfo culture = CultureInfo.GetCultureInfo(tag);

        causes.Should().NotBeEmpty();
        foreach (string cause in causes)
        {
            CanOpenValidationRuleCatalog.GetCauses(cause[..cause.IndexOf('.', StringComparison.Ordinal)])
                .Should().Contain(cause);
            foreach (string part in Parts)
            {
                Localizer.ReadRuleValue($"{cause}_{part}", CultureInfo.InvariantCulture).Should().NotBeNullOrWhiteSpace(cause);
                Localizer.ReadRuleValue($"{cause}_{part}", culture).Should().NotBeNullOrWhiteSpace($"{cause} in {tag}");
            }
        }
    }

    [Theory]
    [InlineData("PRF001")]
    [InlineData("PRF004")]
    public void Every_cause_of_the_rules_covered_so_far_has_its_own_text(string code)
    {
        var localizer = new Localizer(CultureInfo.GetCultureInfo("en-US"));
        RuleText general = localizer.FindRuleText(code)!;

        foreach (string cause in CanOpenValidationRuleCatalog.GetCauses(code))
        {
            localizer.FindRuleText(code, cause).Should().NotBe(general, cause);
        }
    }

    [Fact]
    public void The_text_of_the_cause_wins_over_the_text_of_the_code()
    {
        var localizer = new Localizer(CultureInfo.GetCultureInfo("en-US"));

        RuleText? text = localizer.FindRuleText("PRF004", "PRF004.cia408-resolution-reserved");

        text!.Title.Should().Be("CiA 408 variant not stated");
        text.Should().NotBe(localizer.FindRuleText("PRF004"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("PRF004.no-such-cause")]
    [InlineData("PRF002.access-type")]
    public void A_cause_without_a_text_falls_back_to_the_text_of_the_code(string? cause)
    {
        var localizer = new Localizer(CultureInfo.GetCultureInfo("en-US"));
        string code = cause is { Length: > 0 } ? cause[..6] : "PRF004";

        localizer.FindRuleText(code, cause).Should().NotBeNull().And.Be(localizer.FindRuleText(code));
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

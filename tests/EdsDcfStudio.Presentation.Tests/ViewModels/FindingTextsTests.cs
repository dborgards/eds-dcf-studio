using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class FindingTextsTests
{
    private static ValidationIssueViewModel Finding(Harness harness, string? code, string message = "raw library message")
    {
        var issue = new ValidationIssueViewModel(new ValidationIssue("ObjectDictionary.Objects[0x1018]", message, code, ValidationSeverity.Error), null);
        issue.Relocalize(harness.Localizer);
        return issue;
    }

    private static string KnownCode => CanOpenValidationRuleCatalog.All.First().Id;

    [Fact]
    public void A_finding_with_a_known_code_has_the_studios_plain_texts()
    {
        ValidationIssueViewModel finding = Finding(new Harness(), KnownCode);

        finding.HasPlainText.Should().BeTrue();
        finding.PlainTitle.Should().NotBeNullOrWhiteSpace();
        finding.Explanation.Should().NotBeNullOrWhiteSpace();
        finding.Action.Should().NotBeNullOrWhiteSpace();
        finding.DisplayTitle.Should().Be(finding.PlainTitle);
        finding.DetailsExpanded.Should().BeFalse("the technical details are behind the plain text");
        finding.Message.Should().Be("raw library message");
    }

    [Fact]
    public void A_finding_with_an_unknown_code_looks_as_before()
    {
        ValidationIssueViewModel finding = Finding(new Harness(), "NOPE999");

        finding.HasPlainText.Should().BeFalse();
        (finding.PlainTitle, finding.Explanation, finding.Action).Should().Be((null, null, null));
        finding.DisplayTitle.Should().Be(finding.RuleTitle);
        finding.DetailsExpanded.Should().BeTrue("nothing is hidden when there is no plain text");
        finding.ToClipboardText().Should().Contain("NOPE999").And.Contain("raw library message");
    }

    [Fact]
    public void A_finding_without_a_code_looks_as_before()
    {
        ValidationIssueViewModel finding = Finding(new Harness(), null);

        finding.HasPlainText.Should().BeFalse();
        finding.DisplayTitle.Should().BeNull();
        finding.DetailsExpanded.Should().BeTrue();
    }

    [Fact]
    public void The_texts_are_not_taken_from_the_message()
    {
        Finding(new Harness(), null, message: "Malformed section header '[1000'.").HasPlainText.Should().BeFalse();
    }

    [Fact]
    public void The_texts_follow_the_language()
    {
        var harness = new Harness();
        ValidationIssueViewModel finding = Finding(harness, KnownCode);
        string[] english = [finding.PlainTitle!, finding.Explanation!, finding.Action!];
        var changed = new List<string?>();
        finding.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        harness.Localizer.SetLanguage("de");
        finding.Relocalize(harness.Localizer);

        new[] { finding.PlainTitle!, finding.Explanation!, finding.Action! }.Should().NotEqual(english);
        changed.Should().Contain(["PlainTitle", "Explanation", "Action", "DisplayTitle"]);
    }

    [Theory]
    [InlineData("REF001", "The object is not in the EDS")]
    [InlineData("REF002", "Objects of the EDS are missing in the DCF")]
    [InlineData("PDO005", "A PDO maps the same object more than once")]
    [InlineData("NOPE999", "")]
    public void The_list_of_changed_rules_names_the_formats_in_a_title(string code, string title)
        => new RuleChangeViewModel(new RuleChange(code, IniValidationSeverity.Warning), new Harness().Localizer)
            .DisplayTitle.Should().Be(title);

    [Fact]
    public void The_copied_text_leads_with_the_plain_texts_and_keeps_code_and_message()
    {
        ValidationIssueViewModel finding = Finding(new Harness(), KnownCode);

        string[] lines = finding.ToClipboardText().Split(Environment.NewLine);

        lines.Should().StartWith([finding.PlainTitle!, finding.Explanation!, finding.Action!]);
        lines.Should().Contain(KnownCode).And.Contain("raw library message");
    }

    [Fact]
    public void A_choice_of_the_user_about_the_details_stays_when_the_language_changes()
    {
        var harness = new Harness();
        ValidationIssueViewModel finding = Finding(harness, KnownCode);

        finding.DetailsExpanded = true;
        harness.Localizer.SetLanguage("de");
        finding.Relocalize(harness.Localizer);

        finding.DetailsExpanded.Should().BeTrue();
    }
}

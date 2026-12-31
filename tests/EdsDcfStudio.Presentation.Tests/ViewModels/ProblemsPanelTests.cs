using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class ProblemsPanelTests
{
    /// <summary>Reports the findings it is given, of the model and of the raw text, and counts the questions.</summary>
    private sealed class FixedFindings(ValidationIssue[] model, IniValidationIssue[] raw) : IDeviceDocumentService
    {
        private readonly DeviceDocumentService _inner = new();

        public int SourceValidations { get; private set; }

        public SourceValidationOptions? LastOptions { get; private set; }

        public Task<DeviceDocument> OpenAsync(string filePath, CancellationToken cancellationToken = default) => _inner.OpenAsync(filePath, cancellationToken);

        public DeviceDocument CreateFromTemplate(DeviceTemplate template, NewDeviceOptions options) => _inner.CreateFromTemplate(template, options);

        public DeviceDocument CreateConfiguration(DeviceDocument dataSheet, DcfOptions options) => _inner.CreateConfiguration(dataSheet, options);
        public ConversionResult Convert(DeviceDocument source) => _inner.Convert(source);


        public Task<DeviceDocument> SaveAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default) => _inner.SaveAsync(document, filePath, cancellationToken);

        public Task<DeviceDocument?> SaveAsNewFileAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default) => _inner.SaveAsNewFileAsync(document, filePath, cancellationToken);

        public IReadOnlyList<ValidationIssue> Validate(DeviceDocument document) => model;

        public string? GetSourceText(DeviceDocument document) => _inner.GetSourceText(document);

        public PendingText GetPendingText(DeviceDocument document) => _inner.GetPendingText(document);

        public DeviceDocument? ReadSavedState(DeviceDocument document) => _inner.ReadSavedState(document);

        public IReadOnlyList<IniValidationIssue> ValidateSource(DeviceDocument document, string sourceText, SourceValidationOptions? options = null)
        {
            SourceValidations++;
            LastOptions = options;
            return raw;
        }
    }

    private static ValidationIssue Model(string path, ValidationSeverity severity = ValidationSeverity.Warning, string? code = null, string message = "message")
        => new(path, message, code, severity);

    private static IniValidationIssue Raw(int line, string? section, string code, IniValidationSeverity severity = IniValidationSeverity.Error, string? key = null, string message = "raw message")
        => new(severity, code, "file.eds", line, section, key, null, message);

    private static async Task<(Harness Harness, DocumentViewModel Document, FixedFindings Service, string[] Lines)> OpenAsync(ValidationIssue[] model, params IniValidationIssue[] raw)
    {
        var harness = new Harness();
        var service = new FixedFindings(model, raw);
        DeviceDocument document = await new DeviceDocumentService().OpenAsync(Harness.TestFile("sample-device.eds"), TestContext.Current.CancellationToken);
        var view = new DocumentViewModel(document, service, harness.Localizer, harness.Clipboard);
        return (harness, view, service, SourceMap.SplitLines(await File.ReadAllTextAsync(Harness.TestFile("sample-device.eds"), TestContext.Current.CancellationToken)));
    }

    private static int LineOf(string[] lines, string text) => Array.FindIndex(lines, l => l.Trim() == text) + 1;

    private static string[] Titles(DocumentViewModel document) => [.. document.Problems.OfType<ProblemGroupViewModel>().Select(g => g.Title)];

    [Fact]
    public async Task A_finding_of_the_raw_text_is_mapped_to_its_object_and_shows_its_line()
    {
        (_, DocumentViewModel document, _, string[] lines) = await OpenAsync([], Raw(LineOf(SourceMapLines(), "[1018sub1]") + 1, "1018sub1", "RAW001", key: "DefaultValue"));

        ValidationIssueViewModel finding = document.Issues.Should().ContainSingle().Subject;

        finding.IsFromSource.Should().BeTrue();
        (finding.ObjectIndex, finding.SubIndex).Should().Be(((ushort?)0x1018, (byte?)1));
        finding.Address.Should().Be("0x1018:01");
        finding.Location.Should().Be("0x1018:01");
        finding.LineText.Should().Be($"Line {LineOf(lines, "[1018sub1]") + 1}");
        finding.Code.Should().Be("RAW001");
    }

    [Fact]
    public async Task A_finding_of_the_raw_text_that_belongs_to_no_object_shows_its_section_and_key()
    {
        (_, DocumentViewModel document, _, string[] lines) = await OpenAsync([], Raw(LineOf(SourceMapLines(), "[FileInfo]") + 1, "FileInfo", "RAW002", key: "FileName"));

        ValidationIssueViewModel finding = document.Issues.Should().ContainSingle().Subject;

        finding.ObjectIndex.Should().BeNull();
        finding.Location.Should().Be("[FileInfo] FileName");
        finding.Line.Should().Be(LineOf(lines, "[FileInfo]") + 1);
    }

    [Fact]
    public async Task A_finding_of_the_model_gets_the_line_of_its_object()
    {
        (_, DocumentViewModel document, _, string[] lines) = await OpenAsync(
            [Model("ObjectDictionary.Objects[0x6040]"), Model("FileInfo.FileName")]);

        document.Issues.Single(i => i.ObjectIndex == 0x6040).Line.Should().Be(LineOf(lines, "[6040]"));
        document.Issues.Single(i => i.ObjectIndex is null).Line.Should().BeNull();
        document.Issues.Single(i => i.ObjectIndex is null).LineText.Should().BeEmpty();
    }

    [Fact]
    public async Task Both_kinds_are_one_list_with_errors_first()
    {
        (_, DocumentViewModel document, _, _) = await OpenAsync(
            [Model("ObjectDictionary.Objects[0x1018]", ValidationSeverity.Warning, "MOD1"), Model("FileInfo.FileName", ValidationSeverity.Error, "MOD2")],
            Raw(LineOf(SourceMapLines(), "[6040]"), "6040", "RAW1", IniValidationSeverity.Warning));

        document.Issues.Select(i => i.Code).Should().Equal("MOD2", "MOD1", "RAW1");
        document.Problems.Should().Equal(document.Issues, "without grouping the list is flat");
    }

    [Fact]
    public async Task The_same_rule_at_the_same_object_is_shown_once_with_the_line()
    {
        (_, DocumentViewModel document, _, _) = await OpenAsync(
            [
                Model("ObjectDictionary.Objects[0x6040]", ValidationSeverity.Error, "OBJ1"),
                Model("ObjectDictionary.Objects[0x6040]", ValidationSeverity.Error, "OBJ2"),
                Model("ObjectDictionary.Objects[0x1018]", ValidationSeverity.Error, "OBJ1"),
                Model("ObjectDictionary.Objects[0x6041]", ValidationSeverity.Error),
            ],
            Raw(LineOf(SourceMapLines(), "[6040]") + 1, "6040", "OBJ1"));

        document.Issues.Where(i => i.ObjectIndex == 0x6040).Select(i => (i.Code, i.IsFromSource))
            .Should().BeEquivalentTo([("OBJ1", true), ("OBJ2", false)]);
        document.Issues.Should().HaveCount(4, "the same code at another object, and a finding without a code, stay");
    }

    [Fact]
    public async Task The_raw_text_is_checked_once_when_the_document_is_validated_and_the_source_pane_uses_the_result()
    {
        (_, DocumentViewModel document, FixedFindings service, string[] lines) = await OpenAsync(
            [], Raw(LineOf(SourceMapLines(), "[6040]") + 1, "6040", "RAW1"));
        service.SourceValidations.Should().Be(1, "the panel has the findings before the source is shown");

        document.ShowSource = true;

        service.SourceValidations.Should().Be(1);
        document.Source!.Lines[LineOf(lines, "[6040]")].IsError.Should().BeTrue();

        document.Validate();

        service.SourceValidations.Should().Be(2);
        document.Source.Lines[LineOf(lines, "[6040]")].IsError.Should().BeTrue();
    }

    [Fact]
    public async Task Grouping_by_severity_has_a_header_with_the_count_for_each_severity()
    {
        (_, DocumentViewModel document, _, _) = await OpenAsync(
            [Model("A.B"), Model("A.C", ValidationSeverity.Error), Model("A.D"), Model("A.E")]);

        document.Grouping = ProblemGrouping.Severity;

        document.Problems.Select(r => r.IsHeader).Should().Equal(true, false, true, false, false, false);
        document.Problems.OfType<ProblemGroupViewModel>().Select(g => (g.Title, g.Count)).Should().Equal(("Errors", 1), ("Warnings", 3));
        document.Problems[0].Should().Match<ProblemGroupViewModel>(g => g.IsErrorGroup);
        document.VisibleIssues.Should().HaveCount(4).And.OnlyContain(i => i.IsFinding);
    }

    [Fact]
    public async Task Grouping_by_rule_puts_findings_without_a_code_last()
    {
        (_, DocumentViewModel document, _, _) = await OpenAsync(
            [Model("A.B"), Model("A.C", code: "ZZZ1"), Model("A.D", code: "AAA1"), Model("A.E", code: "ZZZ1")]);

        document.Grouping = ProblemGrouping.Rule;

        Titles(document).Should().Equal("AAA1", "ZZZ1", "No rule code");
        document.Problems.OfType<ProblemGroupViewModel>().Select(g => g.Count).Should().Equal(1, 2, 1);
        document.Problems.OfType<ProblemGroupViewModel>().Select(g => g.IsCode).Should().Equal(true, true, false);
    }

    [Fact]
    public async Task Grouping_by_object_joins_sub_objects_with_their_object_and_puts_the_rest_last()
    {
        (_, DocumentViewModel document, _, _) = await OpenAsync(
            [
                Model("FileInfo.FileName"),
                Model("ObjectDictionary.Objects[0x6040]"),
                Model("ObjectDictionary.Objects[0x1018].SubObjects[0x01]"),
                Model("ObjectDictionary.Objects[0x1018]"),
            ]);

        document.Grouping = ProblemGrouping.Object;

        Titles(document).Should().HaveCount(3);
        Titles(document)[0].Should().StartWith("0x1018");
        Titles(document)[1].Should().StartWith("0x6040");
        Titles(document)[2].Should().Be("Not tied to an object");
        document.Problems.OfType<ProblemGroupViewModel>().Select(g => g.Count).Should().Equal(2, 1, 1);
    }

    [Fact]
    public async Task The_severity_toggles_and_the_text_narrow_the_list_and_the_summary_says_how_many_are_shown()
    {
        (_, DocumentViewModel document, _, _) = await OpenAsync(
            [
                Model("ObjectDictionary.Objects[0x1018]", ValidationSeverity.Error, "OBJ006", "Sub-objects are missing"),
                Model("ObjectDictionary.Objects[0x6040]", ValidationSeverity.Warning, "OBJ010", "Name is empty"),
                Model("FileInfo.FileName", ValidationSeverity.Warning, null, "File name differs"),
            ]);
        document.IsProblemFilterActive.Should().BeFalse();
        document.IssueSummary.Should().Be("1 errors, 2 warnings");

        document.ShowErrors = false;
        document.Problems.Should().HaveCount(2).And.OnlyContain(r => ((ValidationIssueViewModel)r).IsWarning);
        document.IssueSummary.Should().Be("2 of 3 shown (1 errors, 2 warnings)");

        document.ShowErrors = true;
        document.ProblemFilterText = "obj0";
        document.VisibleIssues.Select(i => i.Code).Should().Equal("OBJ006", "OBJ010"); // code, ignoring case

        document.ProblemFilterText = "0x6040";
        document.VisibleIssues.Should().ContainSingle().Which.Code.Should().Be("OBJ010"); // location

        document.ProblemFilterText = "DIFFERS";
        document.VisibleIssues.Should().ContainSingle().Which.Path.Should().Be("FileInfo.FileName"); // message

        document.ProblemFilterText = "nothing like it";
        document.Problems.Should().BeEmpty();
        document.NoProblemMatches.Should().BeTrue();
        document.IssueSummary.Should().Be("0 of 3 shown (1 errors, 2 warnings)");

        document.ProblemFilterText = string.Empty;
        document.IssueSummary.Should().Be("1 errors, 2 warnings");
        document.NoProblemMatches.Should().BeFalse();
    }

    [Fact]
    public async Task A_group_without_a_visible_finding_has_no_header()
    {
        (_, DocumentViewModel document, _, _) = await OpenAsync([Model("A.B"), Model("A.C", ValidationSeverity.Error)]);
        document.Grouping = ProblemGrouping.Severity;

        document.ShowWarnings = false;

        Titles(document).Should().Equal("Errors");
        document.Problems.Should().HaveCount(2);
    }

    [Fact]
    public async Task F8_steps_through_the_findings_that_are_shown_in_display_order_and_skips_headers()
    {
        (_, DocumentViewModel document, _, _) = await OpenAsync(
            [
                Model("ObjectDictionary.Objects[0x6040]", code: "B"),
                Model("ObjectDictionary.Objects[0x1018]", code: "A"),
                Model("ObjectDictionary.Objects[0x1017]", code: "A"),
                Model("ObjectDictionary.Objects[0x1000]", ValidationSeverity.Error, "C"),
            ]);
        document.Grouping = ProblemGrouping.Rule;
        document.ShowErrors = false;
        // Shown: rule A (0x1017, 0x1018 — in the order of their paths), then rule B (0x6040).

        document.SelectNextIssue();
        document.SelectedEntry!.FullAddress.Should().Be("0x1017");
        document.SelectNextIssue();
        document.SelectedEntry!.FullAddress.Should().Be("0x1018");
        document.SelectNextIssue();
        document.SelectedEntry!.FullAddress.Should().Be("0x6040");
        document.SelectNextIssue();
        document.SelectedEntry!.FullAddress.Should().Be("0x1017", "after the last finding that is shown comes the first");
        document.SelectPreviousIssue();
        document.SelectedEntry!.FullAddress.Should().Be("0x6040");
        document.SelectedIssue.Should().NotBeNull().And.BeAssignableTo<ValidationIssueViewModel>();
    }

    [Fact]
    public async Task The_chosen_finding_stays_chosen_when_the_panel_is_regrouped_or_filtered_and_is_dropped_by_a_new_validation()
    {
        (_, DocumentViewModel document, _, _) = await OpenAsync(
            [Model("ObjectDictionary.Objects[0x1018]", ValidationSeverity.Error), Model("ObjectDictionary.Objects[0x6040]")]);
        document.SelectNextIssue();
        ValidationIssueViewModel chosen = document.SelectedIssue!;
        document.GoTo(0x1018, 0x01);

        document.Grouping = ProblemGrouping.Severity;
        document.SelectedIssue.Should().BeSameAs(chosen);
        document.SelectedEntry!.FullAddress.Should().Be("0x1018:01", "regrouping is not choosing the finding again");

        document.ShowErrors = false;
        document.VisibleIssues.Should().NotContain(chosen);
        document.SelectedIssue.Should().BeSameAs(chosen, "a finding stays chosen as long as it is among the findings, also when the panel hides it");

        document.Validate();
        document.SelectedIssue.Should().BeNull();
    }

    [Fact]
    public async Task Choosing_a_finding_shows_its_line_when_the_source_is_shown()
    {
        (_, DocumentViewModel document, _, string[] lines) = await OpenAsync(
            [], Raw(LineOf(SourceMapLines(), "[1018sub1]") + 1, "1018sub1", "RAW1", key: "DefaultValue"));
        document.ShowSource = true;
        List<int> revealed = [];
        document.SourceRevealRequested += (_, line) => revealed.Add(line);
        int line = LineOf(lines, "[1018sub1]") + 1;

        document.SelectedIssue = document.Issues[0];

        document.SelectedEntry!.FullAddress.Should().Be("0x1018:01");
        document.Source!.SelectedLine!.Number.Should().Be(line);
        revealed.Should().EndWith(line, "the finding's line is the last thing brought into sight");
        document.Source.Lines.Where(l => l.IsHighlighted).Select(l => l.Number).Should().Contain(line, "the section of the object is marked too");
    }

    [Fact]
    public async Task A_finding_with_a_line_and_no_object_still_shows_its_line_and_leaves_the_selection_alone()
    {
        (_, DocumentViewModel document, _, string[] lines) = await OpenAsync(
            [], Raw(LineOf(SourceMapLines(), "[FileInfo]") + 1, "FileInfo", "RAW1", key: "FileName"));
        document.ShowSource = true;
        document.GoTo(0x6040, null);
        List<int> revealed = [];
        document.SourceRevealRequested += (_, line) => revealed.Add(line);

        document.SelectNextIssue();

        document.SelectedEntry!.FullAddress.Should().Be("0x6040");
        document.Source!.SelectedLine!.Number.Should().Be(LineOf(lines, "[FileInfo]") + 1);
        revealed.Should().Equal(LineOf(lines, "[FileInfo]") + 1);
    }

    [Fact]
    public async Task Without_the_source_a_finding_only_selects_its_object()
    {
        (_, DocumentViewModel document, _, _) = await OpenAsync(
            [], Raw(LineOf(SourceMapLines(), "[6040]") + 1, "6040", "RAW1"));
        List<int> revealed = [];
        document.SourceRevealRequested += (_, line) => revealed.Add(line);

        document.SelectNextIssue();

        document.SelectedEntry!.FullAddress.Should().Be("0x6040");
        revealed.Should().BeEmpty();
        document.Source.Should().BeNull();
    }

    [Fact]
    public async Task A_finding_of_the_model_takes_the_user_to_its_line_too()
    {
        (_, DocumentViewModel document, _, string[] lines) = await OpenAsync([Model("ObjectDictionary.Objects[0x6040]")]);
        document.ShowSource = true;

        document.SelectNextIssue();

        document.Source!.SelectedLine!.Number.Should().Be(LineOf(lines, "[6040]"));
    }

    [Fact]
    public async Task Group_headers_the_line_text_and_the_summary_follow_the_language()
    {
        (Harness harness, DocumentViewModel document, _, _) = await OpenAsync(
            [Model("ObjectDictionary.Objects[0x6040]", ValidationSeverity.Error)],
            Raw(LineOf(SourceMapLines(), "[1018]") + 1, "1018", "RAW1", IniValidationSeverity.Warning));
        document.Grouping = ProblemGrouping.Severity;
        Titles(document).Should().Equal("Errors", "Warnings");
        document.Issues[0].LineText.Should().StartWith("Line ");

        harness.Localizer.SetLanguage("de");
        document.Relocalize(); // the window's view model does this for each document when the language changes

        Titles(document).Should().Equal("Fehler", "Warnungen");
        document.Issues.Single(i => i.HasLine && i.IsFromSource).LineText.Should().StartWith("Zeile ");
        document.GroupingChoices.Select(c => c.Title).Should().Contain("Schweregrad");
        document.IssueSummary.Should().Be("1 Fehler, 1 Warnungen");

        document.ShowErrors = false;
        document.IssueSummary.Should().Be("1 von 2 angezeigt (1 Fehler, 1 Warnungen)");
    }

    [Fact]
    public void Matching_ignores_case_and_looks_at_code_location_and_message_only()
    {
        var finding = new ValidationIssueViewModel(Model("ObjectDictionary.Objects[0x1018]", ValidationSeverity.Error, "OBJ006", "Sub-objects are missing"), null);

        ProblemList.Matches(finding, true, true, "obj006").Should().BeTrue();
        ProblemList.Matches(finding, true, true, "0X1018").Should().BeTrue();
        ProblemList.Matches(finding, true, true, "MISSING").Should().BeTrue();
        ProblemList.Matches(finding, true, true, "ObjectDictionary").Should().BeFalse("the path is not searched, the location is the address");
        ProblemList.Matches(finding, false, true, null).Should().BeFalse();
        ProblemList.Matches(finding, true, false, "  ").Should().BeTrue();
    }

    [Fact]
    public async Task A_few_thousand_findings_group_and_filter_without_trouble()
    {
        ValidationIssue[] many = [.. Enumerable.Range(0, 5000).Select(i => Model($"ObjectDictionary.Objects[0x{2000 + (i % 700):X4}]", i % 3 == 0 ? ValidationSeverity.Error : ValidationSeverity.Warning, $"R{i % 40:D3}"))];
        (_, DocumentViewModel document, _, _) = await OpenAsync(many);

        document.Grouping = ProblemGrouping.Object;
        document.Problems.OfType<ProblemGroupViewModel>().Should().HaveCount(700);
        document.Grouping = ProblemGrouping.Rule;
        document.ProblemFilterText = "r00";

        document.VisibleIssues.Should().NotBeEmpty().And.OnlyContain(i => i.Code!.StartsWith("R00", StringComparison.Ordinal));
        document.Problems.Count.Should().Be(document.VisibleIssues.Count + document.Problems.OfType<ProblemGroupViewModel>().Count());
    }

    private static IniValidationIssue RawWithValue(int line, string code, string value)
        => new(IniValidationSeverity.Error, code, "file.eds", line, "1018sub1", "DefaultValue", value, "raw message");

    [Fact]
    public async Task A_finding_with_a_catalogued_code_carries_its_rule_title_reference_and_value()
    {
        int line = LineOf(SourceMapLines(), "[1018sub1]") + 1;
        (_, DocumentViewModel document, _, _) = await OpenAsync([], RawWithValue(line, "OBJ005", "300"));

        ValidationIssueViewModel finding = document.Issues.Single();

        finding.HasRule.Should().BeTrue();
        finding.RuleTitle.Should().NotBeNullOrWhiteSpace();
        finding.Rule!.Id.Should().Be("OBJ005");
        finding.SpecReference.Should().Be(finding.Rule.SpecReference).And.NotBeNullOrWhiteSpace();
        finding.HasSpecReference.Should().BeTrue();
        finding.Value.Should().Be("300");
        finding.HasValue.Should().BeTrue();
        finding.HasHelp.Should().Be(finding.Rule.HelpUri is not null);
    }

    [Fact]
    public async Task A_finding_without_a_known_rule_has_no_rule_details()
    {
        (_, DocumentViewModel document, _, _) = await OpenAsync([Model("FileInfo.FileName"), Model("FileInfo.Other", code: "NOT-A-RULE")]);

        document.Issues.Should().OnlyContain(i => !i.HasRule && i.RuleTitle == null && !i.HasSpecReference && !i.HasHelp && !i.HasValue);
    }

    [Fact]
    public async Task A_group_by_rule_names_the_rule_after_its_code()
    {
        (_, DocumentViewModel document, _, _) = await OpenAsync(
            [Model("FileInfo.A", code: "OBJ005"), Model("FileInfo.B", code: "NOT-A-RULE")]);

        document.Grouping = ProblemGrouping.Rule;

        string title = EdsDcfStudio.Core.Validation.RuleCatalog.Find("OBJ005")!.Title;
        Titles(document).Should().Equal("NOT-A-RULE", $"OBJ005  {title}");
    }

    [Fact]
    public async Task Showing_a_finding_in_the_source_turns_the_source_on_and_reveals_its_line()
    {
        int line = LineOf(SourceMapLines(), "[1018sub1]") + 1;
        (_, DocumentViewModel document, _, _) = await OpenAsync([], Raw(line, "1018sub1", "OBJ005", key: "DefaultValue"));
        List<int> revealed = [];
        document.SourceRevealRequested += (_, l) => revealed.Add(l);
        document.ShowIssueInSourceCommand.CanExecute(null).Should().BeFalse("no finding is chosen");

        document.SelectedIssue = document.Issues[0];
        document.ShowSource.Should().BeFalse();
        document.ShowIssueInSourceCommand.CanExecute(null).Should().BeTrue();
        document.ShowIssueInSourceCommand.Execute(null);

        document.ShowSource.Should().BeTrue();
        document.Source!.SelectedLine!.Number.Should().Be(line);
        revealed.Should().EndWith(line);
    }

    [Fact]
    public async Task A_finding_without_a_line_cannot_be_shown_in_the_source()
    {
        (_, DocumentViewModel document, _, _) = await OpenAsync([Model("FileInfo.FileName")]);

        document.SelectedIssue = document.Issues[0];

        document.ShowIssueInSourceCommand.CanExecute(null).Should().BeFalse();
        document.ShowSource.Should().BeFalse();
    }

    [Fact]
    public async Task Copying_a_finding_puts_the_plain_texts_then_code_location_line_message_and_reference_on_separate_lines()
    {
        int line = LineOf(SourceMapLines(), "[1018sub1]") + 1;
        (Harness harness, DocumentViewModel document, _, _) = await OpenAsync([], RawWithValue(line, "OBJ005", "300"));
        document.SelectedIssue = document.Issues[0];
        ValidationIssueViewModel finding = document.SelectedIssue;
        finding.HasPlainText.Should().BeTrue();
        string reference = finding.SpecReference!;

        await document.CopyIssueCommand.ExecuteAsync(null);

        harness.Clipboard.Last.Should().Be(string.Join(
            Environment.NewLine, finding.PlainTitle, finding.Explanation, finding.Action, "OBJ005", "0x1018:01", $"Line {line}", "raw message", reference));
    }

    [Fact]
    public async Task Copying_a_finding_without_plain_text_puts_code_location_line_message_and_reference_on_separate_lines()
    {
        int line = LineOf(SourceMapLines(), "[1018sub1]") + 1;
        (Harness harness, DocumentViewModel document, _, _) = await OpenAsync([], RawWithValue(line, "NOPE999", "300"));
        document.SelectedIssue = document.Issues[0];

        await document.CopyIssueCommand.ExecuteAsync(null);

        harness.Clipboard.Last.Should().Be(string.Join(Environment.NewLine, "NOPE999", "0x1018:01", $"Line {line}", "raw message"));
    }

    [Fact]
    public async Task Dismissing_the_finding_clears_the_selection_and_keeps_the_object()
    {
        (_, DocumentViewModel document, _, _) = await OpenAsync([Model("ObjectDictionary.Objects[0x6040]")]);
        document.SelectedIssue = document.Issues[0];

        document.DismissIssueCommand.Execute(null);

        document.SelectedIssue.Should().BeNull();
        document.SelectedEntry!.FullAddress.Should().Be("0x6040");
        document.CopyIssueCommand.CanExecute(null).Should().BeFalse();
    }

    // The map of sample-device.eds, to find where a section starts.
    private static string[] SourceMapLines() => SourceMap.SplitLines(File.ReadAllText(Harness.TestFile("sample-device.eds")));
}

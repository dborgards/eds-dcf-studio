using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class FindingsOnEntriesTests
{
    /// <summary>Reports the findings it holds now, so a test can "fix" the file between two validations.</summary>
    private sealed class MutableFindings : IDeviceDocumentService
    {
        private readonly DeviceDocumentService _inner = new();

        public List<ValidationIssue> Model { get; } = [];

        public Task<DeviceDocument> OpenAsync(string filePath, CancellationToken cancellationToken = default) => _inner.OpenAsync(filePath, cancellationToken);

        public DeviceDocument CreateFromTemplate(DeviceTemplate template, NewDeviceOptions options) => _inner.CreateFromTemplate(template, options);

        public DeviceDocument CreateConfiguration(DeviceDocument dataSheet, DcfOptions options) => _inner.CreateConfiguration(dataSheet, options);
        public ConversionResult Convert(DeviceDocument source) => _inner.Convert(source);


        public Task<DeviceDocument> SaveAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default) => _inner.SaveAsync(document, filePath, cancellationToken);

        public Task<DeviceDocument?> SaveAsNewFileAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default) => _inner.SaveAsNewFileAsync(document, filePath, cancellationToken);

        public IReadOnlyList<ValidationIssue> Validate(DeviceDocument document) => [.. Model];

        public string? GetSourceText(DeviceDocument document) => _inner.GetSourceText(document);

        public PendingText GetPendingText(DeviceDocument document) => _inner.GetPendingText(document);

        public DeviceDocument? ReadSavedState(DeviceDocument document) => _inner.ReadSavedState(document);

        public IReadOnlyList<IniValidationIssue> ValidateSource(DeviceDocument document, string sourceText, SourceValidationOptions? options = null) => [];
    }

    private static ValidationIssue Error(string path, string message = "message") => new(path, message, "ERR1", ValidationSeverity.Error);

    private static ValidationIssue Warning(string path, string message = "message") => new(path, message, "WRN1", ValidationSeverity.Warning);

    private static async Task<(Harness Harness, DocumentViewModel Document, MutableFindings Service)> OpenAsync(params ValidationIssue[] model)
    {
        var harness = new Harness();
        var service = new MutableFindings();
        service.Model.AddRange(model);
        DeviceDocument document = await new DeviceDocumentService().OpenAsync(Harness.TestFile("sample-device.eds"), TestContext.Current.CancellationToken);
        return (harness, new DocumentViewModel(document, service, harness.Localizer, harness.Clipboard), service);
    }

    private static ObjectEntryViewModel Entry(DocumentViewModel document, ushort index, byte? subIndex = null)
        => document.Entries.Single(e => e.Index == index && e.SubIndex == subIndex);

    private static ObjectAreaViewModel Area(DocumentViewModel document, ObjectArea area)
        => document.Areas.OfType<ObjectAreaViewModel>().Single(a => a.Area == area);

    [Fact]
    public async Task An_object_counts_its_own_findings_and_those_of_its_sub_objects_and_a_sub_object_its_own()
    {
        (_, DocumentViewModel document, _) = await OpenAsync(
            Error("ObjectDictionary.Objects[0x1018]"),
            Warning("ObjectDictionary.Objects[0x1018].SubObjects[0x01]"),
            Warning("ObjectDictionary.Objects[0x1018].SubObjects[0x01]"),
            Error("ObjectDictionary.Objects[0x6040]"));

        ObjectEntryViewModel identity = Entry(document, 0x1018);
        (identity.ErrorCount, identity.WarningCount).Should().Be((1, 2));
        (identity.HasErrors, identity.HasWarnings, identity.HasFindings, identity.HasOnlyWarnings).Should().Be((true, true, true, false));
        identity.FindingsText.Should().Be("1 errors, 2 warnings");
        ObjectEntryViewModel vendor = Entry(document, 0x1018, 1);
        (vendor.ErrorCount, vendor.WarningCount).Should().Be((0, 2));
        vendor.HasOnlyWarnings.Should().BeTrue();
        Entry(document, 0x1018, 2).HasFindings.Should().BeFalse();
        Entry(document, 0x1018, 2).FindingsText.Should().BeEmpty();
        Entry(document, 0x1000).HasFindings.Should().BeFalse();
        Entry(document, 0x6040).ErrorCount.Should().Be(1);
    }

    [Fact]
    public async Task An_area_shows_whether_anything_below_it_has_errors_or_warnings()
    {
        (_, DocumentViewModel document, _) = await OpenAsync(
            Warning("ObjectDictionary.Objects[0x1000]"),
            Warning("ObjectDictionary.Objects[0x1018].SubObjects[0x01]"),
            Error("ObjectDictionary.Objects[0x6040]"));

        ObjectAreaViewModel communication = Area(document, ObjectArea.Communication);
        (communication.ErrorCount, communication.WarningCount).Should().Be((0, 2));
        communication.HasOnlyWarnings.Should().BeTrue();
        Area(document, ObjectArea.DeviceProfile).HasErrors.Should().BeTrue();
        Area(document, ObjectArea.Manufacturer).HasFindings.Should().BeFalse();
    }

    [Fact]
    public async Task A_finding_on_a_missing_sub_object_belongs_to_its_object_and_one_on_a_missing_object_to_nothing()
    {
        (_, DocumentViewModel document, _) = await OpenAsync(
            Error("ObjectDictionary.Objects[0x1018].SubObjects[0x07]"),
            Error("ObjectDictionary.Objects[0x1F00]"),
            Error("FileInfo.FileName"));

        Entry(document, 0x1018).ErrorCount.Should().Be(1);
        document.Entries.Where(e => e.Index != 0x1018).Should().OnlyContain(e => !e.HasFindings);
        document.Areas.OfType<ObjectAreaViewModel>().Sum(a => a.ErrorCount).Should().Be(1);
        document.Issues.Should().HaveCount(3, "the findings of nothing are still listed in the panel");
    }

    [Fact]
    public async Task The_counts_follow_a_new_validation_in_place_and_go_back_to_zero_when_a_finding_is_gone()
    {
        (_, DocumentViewModel document, MutableFindings service) = await OpenAsync(
            Error("ObjectDictionary.Objects[0x1018].SubObjects[0x01]"), Warning("ObjectDictionary.Objects[0x6040]"));
        ObjectAreaViewModel communication = Area(document, ObjectArea.Communication);
        ObjectEntryViewModel identity = Entry(document, 0x1018);
        identity.IsExpanded = true;
        document.GoTo(0x1018, 1);
        int areaCount = document.Areas.Count;

        service.Model.RemoveAt(0);
        document.Validate();

        Area(document, ObjectArea.Communication).Should().BeSameAs(communication, "the tree is not rebuilt");
        document.Areas.Count.Should().Be(areaCount);
        identity.IsExpanded.Should().BeTrue();
        document.SelectedEntry.Should().BeSameAs(Entry(document, 0x1018, 1));
        (identity.ErrorCount, identity.WarningCount).Should().Be((0, 0));
        communication.HasFindings.Should().BeFalse();
        communication.FindingsText.Should().BeEmpty();
        Entry(document, 0x1018, 1).HasFindings.Should().BeFalse();
        document.SelectedEntryIssues.Should().BeEmpty();
        document.HasSelectedEntryIssues.Should().BeFalse();
        Entry(document, 0x6040).WarningCount.Should().Be(1);
    }

    [Fact]
    public async Task The_counts_text_follows_a_change_of_language()
    {
        (Harness harness, DocumentViewModel document, _) = await OpenAsync(Error("ObjectDictionary.Objects[0x6040]"), Warning("ObjectDictionary.Objects[0x6040]"));

        harness.Localizer.SetLanguage("de");
        document.Relocalize();

        Entry(document, 0x6040).FindingsText.Should().Be("1 Fehler, 1 Warnungen");
        Area(document, ObjectArea.DeviceProfile).FindingsText.Should().Be("1 Fehler, 1 Warnungen");
    }

    [Fact]
    public async Task The_details_list_the_findings_of_the_selected_object_with_those_of_its_sub_objects()
    {
        (_, DocumentViewModel document, _) = await OpenAsync(
            Error("ObjectDictionary.Objects[0x1018]"),
            Warning("ObjectDictionary.Objects[0x1018].SubObjects[0x01]"),
            Warning("ObjectDictionary.Objects[0x6040]"));
        document.SelectedEntryIssues.Should().BeEmpty("nothing is selected");

        document.GoTo(0x1018, null);

        document.HasSelectedEntryIssues.Should().BeTrue();
        document.SelectedEntryIssues.Should().HaveCount(2).And.OnlyContain(i => i.ObjectIndex == 0x1018);
        document.SelectedEntryIssues.Select(i => i.SubIndex).Should().Equal(null, (byte?)1);

        document.GoTo(0x1018, 1);

        document.SelectedEntryIssues.Should().ContainSingle().Which.SubIndex.Should().Be(1);

        document.GoTo(0x1000, null);

        document.HasSelectedEntryIssues.Should().BeFalse();
        document.SelectedNode = Area(document, ObjectArea.DeviceProfile);
        document.SelectedEntryIssues.Should().BeEmpty("an area has no details");
    }

    [Fact]
    public async Task Choosing_from_the_details_shows_the_finding_card_even_when_the_problems_filter_hides_the_finding()
    {
        (_, DocumentViewModel document, _) = await OpenAsync(
            Error("ObjectDictionary.Objects[0x6040]", "first"),
            Warning("ObjectDictionary.Objects[0x1018]", "second"));
        document.ShowErrors = false;
        document.VisibleIssues.Should().ContainSingle().Which.Message.Should().Be("second");
        document.GoTo(0x6040, null);
        ValidationIssueViewModel hidden = document.SelectedEntryIssues.Should().ContainSingle().Subject;
        document.VisibleIssues.Should().NotContain(hidden);
        var chosen = new List<ValidationIssueViewModel>();
        document.IssueChosen += (_, i) => chosen.Add(i);

        document.ChooseIssueCommand.Execute(hidden);

        document.SelectedIssue.Should().BeSameAs(hidden);
        chosen.Should().Equal(hidden);

        // It stays chosen while the panel is rebuilt, and a second choice goes there again.
        document.ProblemFilterText = "second";
        document.Grouping = ProblemGrouping.Rule;
        document.SelectedIssue.Should().BeSameAs(hidden);
        chosen.Should().Equal(hidden);
        document.GoTo(0x1000, null);
        document.ChooseIssueCommand.Execute(hidden);
        chosen.Should().HaveCount(2);
        document.SelectedEntry!.Index.Should().Be(0x6040);

        // A new validation drops it, as before.
        document.Validate();
        document.SelectedIssue.Should().BeNull();
    }

    [Fact]
    public async Task F8_starts_at_the_first_and_Shift_F8_at_the_last_visible_finding_when_the_chosen_one_is_hidden()
    {
        (_, DocumentViewModel document, _) = await OpenAsync(
            Error("ObjectDictionary.Objects[0x6040]"),
            Warning("ObjectDictionary.Objects[0x1018]"),
            Warning("ObjectDictionary.Objects[0x2000]"));
        document.ShowErrors = false;
        document.GoTo(0x6040, null);
        document.ChooseIssueCommand.Execute(document.SelectedEntryIssues[0]);
        document.VisibleIssues.Should().NotContain(document.SelectedIssue!);

        document.SelectNextIssue();

        document.SelectedIssue.Should().BeSameAs(document.VisibleIssues[0]);

        document.ChooseIssueCommand.Execute(document.Issues[0]);
        document.SelectPreviousIssue();

        document.SelectedIssue.Should().BeSameAs(document.VisibleIssues[^1]);
    }

    [Fact]
    public async Task The_filter_keeps_the_entries_with_findings_in_the_table_and_in_the_tree()
    {
        (_, DocumentViewModel document, MutableFindings service) = await OpenAsync(Warning("ObjectDictionary.Objects[0x1018].SubObjects[0x01]"));
        document.Filter.OffersFindings.Should().BeTrue();

        document.Filter.FindingsOnly = true;

        document.Rows.Select(r => (r.Index, r.SubIndex)).Should().Equal(((ushort)0x1018, null), ((ushort)0x1018, 1));
        document.Filter.ActiveCount.Should().Be(1);
        document.Areas.OfType<ObjectAreaViewModel>().Should().ContainSingle().Which.Children.Should().ContainSingle();

        // When the findings are gone the choice stays offered, to be taken back.
        service.Model.Clear();
        document.Validate();

        document.Rows.Should().BeEmpty();
        document.IsTreeEmpty.Should().BeTrue();
        document.Filter.OffersFindings.Should().BeTrue();

        document.Filter.ClearCommand.Execute(null);

        document.Filter.FindingsOnly.Should().BeFalse();
        document.Rows.Should().HaveCount(document.Entries.Count);
        document.Filter.OffersFindings.Should().BeFalse("there is nothing to filter by");
    }

    [Fact]
    public async Task The_choice_is_not_offered_when_the_document_has_no_findings()
    {
        (_, DocumentViewModel document, _) = await OpenAsync();

        document.Filter.OffersFindings.Should().BeFalse();
        document.Filter.Matches(Entry(document, 0x1000)).Should().BeTrue();
    }
}

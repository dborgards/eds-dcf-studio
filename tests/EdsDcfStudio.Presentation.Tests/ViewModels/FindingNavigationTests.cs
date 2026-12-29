using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class FindingNavigationTests
{
    /// <summary>Reports the findings it is given instead of the ones the validator finds.</summary>
    private sealed class FixedFindings(params ValidationIssue[] issues) : IDeviceDocumentService
    {
        private readonly DeviceDocumentService _inner = new();

        public Task<DeviceDocument> OpenAsync(string filePath, CancellationToken cancellationToken = default) => _inner.OpenAsync(filePath, cancellationToken);

        public DeviceDocument CreateFromTemplate(DeviceTemplate template, NewDeviceOptions options) => _inner.CreateFromTemplate(template, options);

        public DeviceDocument CreateConfiguration(DeviceDocument dataSheet, DcfOptions options) => _inner.CreateConfiguration(dataSheet, options);
        public ConversionResult Convert(DeviceDocument source) => _inner.Convert(source);


        public Task<DeviceDocument> SaveAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default) => _inner.SaveAsync(document, filePath, cancellationToken);

        public Task<DeviceDocument?> SaveAsNewFileAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default) => _inner.SaveAsNewFileAsync(document, filePath, cancellationToken);

        public IReadOnlyList<ValidationIssue> Validate(DeviceDocument document) => issues;

        public string? GetSourceText(DeviceDocument document) => _inner.GetSourceText(document);

        public PendingText GetPendingText(DeviceDocument document) => _inner.GetPendingText(document);

        public DeviceDocument? ReadSavedState(DeviceDocument document) => _inner.ReadSavedState(document);

        public IReadOnlyList<IniValidationIssue> ValidateSource(DeviceDocument document, string sourceText, SourceValidationOptions? options = null) => _inner.ValidateSource(document, sourceText, options);
    }

    private static async Task<(Harness Harness, DocumentViewModel Document)> OpenAsync(params ValidationIssue[] issues)
    {
        var harness = new Harness();
        DeviceDocument document = await new DeviceDocumentService().OpenAsync(Harness.TestFile("sample-node.dcf"));
        var view = new DocumentViewModel(document, new FixedFindings(issues), harness.Localizer, harness.Clipboard);
        return (harness, view);
    }

    private static ValidationIssue Warning(string path) => new(path, "message", null, ValidationSeverity.Warning);

    private static ValidationIssue Error(string path) => new(path, "message", null, ValidationSeverity.Error);

    [Fact]
    public async Task F8_goes_to_the_next_finding_and_selects_its_object_and_wraps_around()
    {
        (_, DocumentViewModel document) = await OpenAsync(
            Error("ObjectDictionary.Objects[0x1018]"),
            Error("ObjectDictionary.Objects[0x1018].SubObjects[0x02]"),
            Warning("ObjectDictionary.Objects[0x6040]"));

        document.SelectNextIssue();
        document.SelectedIssue.Should().BeSameAs(document.Issues[0]);
        document.SelectedEntry!.FullAddress.Should().Be("0x1018");

        document.SelectNextIssue();
        document.SelectedEntry!.FullAddress.Should().Be("0x1018:02");

        document.SelectNextIssue();
        document.SelectedEntry!.FullAddress.Should().Be("0x6040");

        document.SelectNextIssue();
        document.SelectedIssue.Should().BeSameAs(document.Issues[0], "after the last finding comes the first");
        document.SelectedEntry!.FullAddress.Should().Be("0x1018");
    }

    [Fact]
    public async Task Shift_F8_goes_to_the_previous_finding_and_starts_at_the_last()
    {
        (_, DocumentViewModel document) = await OpenAsync(
            Error("ObjectDictionary.Objects[0x1018]"),
            Warning("ObjectDictionary.Objects[0x6040]"));

        document.SelectPreviousIssue();
        document.SelectedIssue.Should().BeSameAs(document.Issues[^1]);
        document.SelectedEntry!.FullAddress.Should().Be("0x6040");

        document.SelectPreviousIssue();
        document.SelectedEntry!.FullAddress.Should().Be("0x1018");

        document.SelectPreviousIssue();
        document.SelectedEntry!.FullAddress.Should().Be("0x6040", "before the first finding comes the last");
    }

    [Fact]
    public async Task A_finding_without_an_object_is_selected_and_leaves_the_selection_alone()
    {
        (_, DocumentViewModel document) = await OpenAsync(Warning("FileInfo.FileName"), Warning("ObjectDictionary.Objects[0x1017]"));
        document.GoTo(0x6040, null);

        document.SelectNextIssue();

        document.SelectedIssue.Should().BeSameAs(document.Issues[0]);
        document.SelectedEntry!.IndexText.Should().Be("0x6040");
    }

    [Fact]
    public async Task A_finding_about_a_sub_object_the_file_lacks_selects_its_object()
    {
        (_, DocumentViewModel document) = await OpenAsync(Warning("ObjectDictionary.Objects[0x1018].SubObjects[0x09]"));

        document.SelectNextIssue();

        document.SelectedEntry!.FullAddress.Should().Be("0x1018");
    }

    [Fact]
    public async Task Without_findings_F8_does_nothing()
    {
        (_, DocumentViewModel document) = await OpenAsync();
        document.GoTo(0x6040, null);

        document.SelectNextIssue();
        document.SelectPreviousIssue();

        document.SelectedIssue.Should().BeNull();
        document.SelectedEntry!.IndexText.Should().Be("0x6040");
    }

    [Fact]
    public async Task The_only_finding_takes_the_user_back_to_its_object()
    {
        (_, DocumentViewModel document) = await OpenAsync(Warning("ObjectDictionary.Objects[0x1018]"));

        document.SelectNextIssue();
        document.GoTo(0x6040, null);
        document.SelectNextIssue();

        document.SelectedEntry!.IndexText.Should().Be("0x1018");
    }

    [Fact]
    public async Task Choosing_a_finding_with_the_mouse_goes_to_its_object_too()
    {
        (_, DocumentViewModel document) = await OpenAsync(Warning("ObjectDictionary.Objects[0x2000]"));

        document.SelectedIssue = document.Issues[0];

        document.SelectedEntry!.IndexText.Should().Be("0x2000");
    }

    [Fact]
    public async Task Choosing_the_selected_finding_again_goes_back_to_its_object()
    {
        (_, DocumentViewModel document) = await OpenAsync(
            Error("ObjectDictionary.Objects[0x1018]"),
            Warning("ObjectDictionary.Objects[0x6040]"));
        document.SelectedIssue = document.Issues[0];
        document.GoTo(0x1018, 0x01);

        document.GoToSelectedIssue();

        document.SelectedEntry!.FullAddress.Should().Be("0x1018");
    }

    [Fact]
    public async Task Going_on_to_another_object_closes_the_card_of_the_finding()
    {
        (_, DocumentViewModel document) = await OpenAsync(
            Error("ObjectDictionary.Objects[0x1018]"),
            Warning("ObjectDictionary.Objects[0x6040]"));
        document.SelectedIssue = document.Issues[0];
        document.SelectedEntry!.FullAddress.Should().Be("0x1018");

        document.GoTo(0x1018, 0x01);
        document.SelectedIssue.Should().BeSameAs(document.Issues[0], "a finding about the whole object also belongs above its sub-objects");

        document.GoTo(0x6040, null);
        document.SelectedIssue.Should().BeNull("the card would head the details of another object");

        // Choosing the other finding selects its object, and that selection keeps the card.
        document.SelectedIssue = document.Issues[1];
        document.SelectedEntry!.FullAddress.Should().Be("0x6040");
        document.SelectedIssue.Should().BeSameAs(document.Issues[1]);

        document.SelectedIssue = document.Issues[0];
        document.SelectedEntry!.FullAddress.Should().Be("0x1018");
        document.SelectedIssue.Should().BeSameAs(document.Issues[0]);
    }

    // An ARRAY 0x6300 with the sub-objects 00, 01 and 02.
    private const string ArrayEds = """
        [FileInfo]
        FileName=array.eds
        FileVersion=1
        FileRevision=0
        EDSVersion=4.0

        [DeviceInfo]
        VendorName=Example Vendor
        ProductName=Array Device

        [MandatoryObjects]
        SupportedObjects=0

        [OptionalObjects]
        SupportedObjects=1
        1=0x6300

        [6300]
        ParameterName=Outputs
        ObjectType=0x8
        SubNumber=3

        [6300sub0]
        ParameterName=Number of Outputs
        ObjectType=0x7
        DataType=0x0005
        AccessType=ro
        DefaultValue=2
        PDOMapping=0

        [6300sub1]
        ParameterName=Output 1
        ObjectType=0x7
        DataType=0x0005
        AccessType=rw
        PDOMapping=0

        [6300sub2]
        ParameterName=Output 2
        ObjectType=0x7
        DataType=0x0005
        AccessType=rw
        PDOMapping=0
        """;

    private static async Task<DocumentViewModel> OpenArrayAsync(bool table, params ValidationIssue[] issues)
    {
        using var files = new TempFiles();
        string path = Path.Join(files.Directory, "array.eds");
        await File.WriteAllTextAsync(path, ArrayEds);
        var harness = new Harness();
        DeviceDocument document = await new DeviceDocumentService().OpenAsync(path);
        return new DocumentViewModel(document, new FixedFindings(issues), harness.Localizer, harness.Clipboard) { IsTableView = table };
    }

    private static ValidationIssueViewModel Finding(DocumentViewModel document, byte? subIndex)
        => document.Issues.Single(i => i.ObjectIndex == 0x6300 && i.SubIndex == subIndex);

    private const string Sub1 = "ObjectDictionary.Objects[0x6300].SubObjects[0x01]";
    private const string Sub2 = "ObjectDictionary.Objects[0x6300].SubObjects[0x02]";

    [Theory]
    [InlineData(false, (byte)2)]
    [InlineData(true, (byte)2)]
    [InlineData(false, (byte)0)]
    [InlineData(false, null)]
    [InlineData(true, null)]
    public async Task The_card_of_a_sub_object_closes_when_another_entry_of_its_object_is_chosen(bool table, byte? other)
    {
        DocumentViewModel document = await OpenArrayAsync(table, Error(Sub1));
        ValidationIssueViewModel finding = Finding(document, 1);
        document.SelectedIssue = finding;
        document.SelectedEntry!.FullAddress.Should().Be("0x6300:01");

        document.SelectedNode = document.Entries.Single(e => e.Index == 0x6300 && e.SubIndex == other);

        document.SelectedIssue.Should().BeNull("the card would head the details of another entry");

        document.ChooseIssue(finding);
        document.SelectedIssue.Should().BeSameAs(finding);
        document.SelectedEntry!.FullAddress.Should().Be("0x6300:01");
    }

    [Theory]
    [InlineData((byte)1)]
    [InlineData((byte)2)]
    [InlineData(null)]
    public async Task The_card_of_a_whole_object_stays_on_its_entries(byte? chosen)
    {
        DocumentViewModel document = await OpenArrayAsync(table: true, Error("ObjectDictionary.Objects[0x6300]"));
        document.SelectedIssue = Finding(document, null);

        document.SelectedNode = document.Entries.Single(e => e.Index == 0x6300 && e.SubIndex == chosen);

        document.SelectedIssue.Should().BeSameAs(Finding(document, null));
    }

    [Fact]
    public async Task The_card_of_a_missing_sub_object_stays_on_the_object_and_closes_on_another_sub_object()
    {
        DocumentViewModel document = await OpenArrayAsync(table: false, Error("ObjectDictionary.Objects[0x6300].SubObjects[0x09]"));
        document.SelectedIssue = Finding(document, 9);
        document.SelectedEntry!.FullAddress.Should().Be("0x6300");

        document.GoTo(0x6300, 0x02);
        document.SelectedIssue.Should().BeNull();

        document.ChooseIssue(Finding(document, 9));
        document.SelectedIssue.Should().BeSameAs(Finding(document, 9));
    }

    [Fact]
    public async Task Several_rows_close_the_card_when_the_primary_entry_is_another_sub_object()
    {
        DocumentViewModel document = await OpenArrayAsync(table: true, Error(Sub1));
        document.SelectedIssue = Finding(document, 1);
        ObjectEntryViewModel one = document.SelectedEntry!;

        document.SelectRows([one, document.Entries.Single(e => e.FullAddress == "0x6300:02")]);

        document.SelectedIssue.Should().BeNull();
    }

    [Fact]
    public async Task Next_finding_steps_between_sibling_sub_objects()
    {
        DocumentViewModel document = await OpenArrayAsync(table: true, Error(Sub1), Error(Sub2));
        ValidationIssueViewModel first = Finding(document, 1);
        ValidationIssueViewModel second = Finding(document, 2);
        document.SelectedIssue = first;

        document.SelectNextIssue();
        document.SelectedIssue.Should().BeSameAs(second);
        document.SelectedEntry!.FullAddress.Should().Be("0x6300:02");

        document.SelectPreviousIssue();
        document.SelectedIssue.Should().BeSameAs(first);
        document.SelectedEntry!.FullAddress.Should().Be("0x6300:01");
    }

    [Fact]
    public async Task A_finding_whose_object_the_search_hides_is_shown()
    {
        (_, DocumentViewModel document) = await OpenAsync(Warning("ObjectDictionary.Objects[0x6040]"));
        document.SearchText = "heartbeat";

        document.SelectNextIssue();

        document.SearchText.Should().BeEmpty();
        document.SelectedEntry!.IndexText.Should().Be("0x6040");
    }

    [Fact]
    public async Task Validating_again_forgets_the_chosen_finding()
    {
        (_, DocumentViewModel document) = await OpenAsync(Warning("ObjectDictionary.Objects[0x6040]"));
        document.SelectNextIssue();

        document.Validate();

        document.SelectedIssue.Should().BeNull();
    }

    [Fact]
    public async Task The_window_commands_work_on_the_document_in_front_only()
    {
        var harness = new Harness();
        harness.Main.NextFindingCommand.Execute(null); // no document: nothing happens
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));

        harness.Main.NextFindingCommand.Execute(null);
        harness.Main.PreviousFindingCommand.Execute(null);

        harness.Document.SelectedIssue.Should().BeNull("the file has no findings");
    }

    [Fact]
    public async Task Ctrl_F_asks_the_view_to_focus_the_search_box_only_while_a_document_shows()
    {
        var harness = new Harness();
        int requests = 0;
        harness.Main.FocusSearchRequested += (_, _) => requests++;

        harness.Main.FocusSearchCommand.Execute(null);
        requests.Should().Be(0);

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        harness.Main.FocusSearchCommand.Execute(null);
        requests.Should().Be(1);
    }
}

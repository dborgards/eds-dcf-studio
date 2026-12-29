using EdsDcfNet;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class SourceViewTests
{
    private static async Task<Harness> OpenAsync(string fileName = "sample-node.dcf")
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile(fileName));
        return harness;
    }

    private static string[] FileLines(string fileName)
        => SourceMap.SplitLines(File.ReadAllText(Harness.TestFile(fileName)));

    private static int LineOf(DocumentViewModel document, string text)
        => document.Source!.Lines.Single(l => l.Text.Trim() == text).Number;

    private static async Task<string> BrokenEdsAsync()
    {
        string content = (await File.ReadAllTextAsync(Harness.TestFile("sample-device.eds"), TestContext.Current.CancellationToken))
            .Replace("DefaultValue=2\r\nPDOMapping=0", "DefaultValue=300\r\nPDOMapping=0", StringComparison.Ordinal)
            .Replace("DefaultValue=2\nPDOMapping=0", "DefaultValue=300\nPDOMapping=0", StringComparison.Ordinal);
        string path = Path.Join(Path.GetTempPath(), $"studio-{Guid.NewGuid():N}.eds");
        await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken);
        return path;
    }

    [Fact]
    public async Task The_source_and_the_file_overview_are_never_shown_together()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        List<string?> changed = [];
        document.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        (document.ShowOverview, (document.PaneInCentre && document.ShowSource), (document.PaneBesideTable && document.ShowSource))
            .Should().Be((true, false, false));

        document.ShowSource = true;

        (document.ShowOverview, (document.PaneInCentre && document.ShowSource), (document.PaneBesideTable && document.ShowSource))
            .Should().Be((false, true, false));
        changed.Should().Contain([nameof(DocumentViewModel.ShowOverview), nameof(DocumentViewModel.ShowSource)]);

        changed.Clear();
        document.IsTableView = true;

        (document.ShowOverview, (document.PaneInCentre && document.ShowSource), (document.PaneBesideTable && document.ShowSource))
            .Should().Be((false, false, true));
        changed.Should().Contain([nameof(DocumentViewModel.PaneInCentre), nameof(DocumentViewModel.PaneBesideTable)]);

        document.ShowSource = false;

        (document.ShowOverview, (document.PaneInCentre && document.ShowSource), (document.PaneBesideTable && document.ShowSource))
            .Should().Be((false, false, false));
    }

    [Fact]
    public async Task The_source_is_off_when_a_document_opens_and_is_built_when_it_is_first_shown()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;

        document.ShowSource.Should().BeFalse();
        document.Source.Should().BeNull("a document that never shows its source does not pay for it");

        document.ShowSource = true;

        document.Source.Should().NotBeNull();
        document.Source!.HasText.Should().BeTrue();
        document.Source.IsPreview.Should().BeFalse();
    }

    [Fact]
    public async Task There_is_one_line_for_each_line_of_the_file_with_a_padded_number()
    {
        Harness harness = await OpenAsync();
        harness.Document.ShowSource = true;

        string[] expected = FileLines("sample-node.dcf");
        IReadOnlyList<SourceLineViewModel> lines = harness.Document.Source!.Lines;

        lines.Select(l => l.Text).Should().Equal(expected);
        lines.Select(l => l.Number).Should().Equal(Enumerable.Range(1, expected.Length));
        lines.Select(l => l.NumberText.Length).Should().AllBeEquivalentTo(expected.Length.ToString(System.Globalization.CultureInfo.InvariantCulture).Length);
        lines[0].NumberText.Should().EndWith("1");
        harness.Document.Source.Summary.Should().Be($"Lines: {expected.Length}");
    }

    [Fact]
    public async Task Selecting_an_object_marks_its_section_and_asks_for_its_header_to_be_shown()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.ShowSource = true;
        var revealed = new List<int>();
        document.SourceRevealRequested += (_, line) => revealed.Add(line);

        document.GoTo(0x1018, 1).Should().BeTrue();

        int header = LineOf(document, "[1018sub1]");
        document.Source!.HighlightedLines.Should().Be((header, header + 6));
        document.Source.Lines.Where(l => l.IsHighlighted).Select(l => l.Number)
            .Should().Equal(Enumerable.Range(header, 7));
        revealed.Should().Equal(header);
        document.Source.SelectedLine.Should().BeNull("only the user chooses a line");
    }

    [Fact]
    public async Task Selecting_another_object_moves_the_mark()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.ShowSource = true;

        document.GoTo(0x1018, 1);
        document.GoTo(0x1000, null);

        int header = LineOf(document, "[1000]");
        document.Source!.Lines.Where(l => l.IsHighlighted).Select(l => l.Number).First().Should().Be(header);
        document.Source.Lines.Count(l => l.IsHighlighted).Should().Be(document.Source.HighlightedLines.Last - header + 1);
    }

    [Fact]
    public async Task The_pane_follows_nothing_while_it_is_hidden_and_catches_up_when_shown()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.GoTo(0x6040, null);
        document.Source.Should().BeNull();

        document.ShowSource = true;

        document.Source!.HighlightedLines.First.Should().Be(LineOf(document, "[6040]"));
    }

    [Fact]
    public async Task Choosing_a_line_selects_the_object_that_owns_it_in_the_tree()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.ShowSource = true;
        var treeReveals = new List<ObjectEntryViewModel>();
        var sourceReveals = new List<int>();
        document.RevealRequested += (_, entry) => treeReveals.Add(entry);
        document.SourceRevealRequested += (_, line) => sourceReveals.Add(line);

        // The line below the header, in the middle of the section.
        document.Source!.SelectedLine = document.Source.Lines[LineOf(document, "[1018sub1]") + 1];

        document.SelectedEntry!.FullAddress.Should().Be("0x1018:01");
        document.SelectedNode.Should().BeSameAs(document.SelectedEntry);
        treeReveals.Should().ContainSingle();
        sourceReveals.Should().BeEmpty("the user is looking at the line already");
        document.Source.HighlightedLines.First.Should().Be(LineOf(document, "[1018sub1]"));
    }

    [Fact]
    public async Task Choosing_a_line_selects_the_object_in_the_table_as_well()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.IsTableView = true;
        document.ShowSource = true;

        document.Source!.SelectedLine = document.Source.Lines[LineOf(document, "[6000]") - 1];

        document.SelectedRow!.FullAddress.Should().Be("0x6000");
        document.Rows.Should().Contain(document.SelectedRow);
    }

    [Fact]
    public async Task A_hidden_object_is_brought_back_by_the_rules_of_navigation()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.ShowSource = true;
        document.SearchText = "Identity";
        document.Areas.SelectMany(a => a.Children).Should().ContainSingle();

        document.Source!.SelectedLine = document.Source.Lines[LineOf(document, "[6040]") - 1];

        document.SearchText.Should().BeEmpty("the search hid the object");
        document.SelectedEntry!.FullAddress.Should().Be("0x6040");
    }

    [Fact]
    public async Task A_line_that_belongs_to_no_object_becomes_the_chosen_line_and_leaves_the_selection_alone()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.ShowSource = true;
        document.GoTo(0x1018, 2);
        (int, int) marked = document.Source!.HighlightedLines;

        SourceLineViewModel fileInfo = document.Source.Lines[LineOf(document, "[FileInfo]") - 1];
        document.Source.SelectedLine = fileInfo;

        document.Source.SelectedLine.Should().BeSameAs(fileInfo);
        document.SelectedEntry!.FullAddress.Should().Be("0x1018:02");
        document.Source.HighlightedLines.Should().Be(marked);

        // A comment line at the top counts as well.
        document.Source.SelectedLine = document.Source.Lines[0];
        document.SelectedEntry.FullAddress.Should().Be("0x1018:02");
    }

    [Fact]
    public async Task The_two_directions_do_not_call_each_other()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.ShowSource = true;
        var selectedLineChanges = 0;
        var selectionChanges = 0;
        document.Source!.PropertyChanged += (_, e) => selectedLineChanges += e.PropertyName == nameof(SourceViewModel.SelectedLine) ? 1 : 0;
        document.PropertyChanged += (_, e) => selectionChanges += e.PropertyName == nameof(DocumentViewModel.SelectedNode) ? 1 : 0;

        // Object → source: the chosen line is not touched.
        document.GoTo(0x1018, 1);
        selectedLineChanges.Should().Be(0);
        selectionChanges.Should().Be(1);

        // Source → object: the selection changes once, the line once.
        document.Source.SelectedLine = document.Source.Lines[LineOf(document, "[6000]")];
        selectedLineChanges.Should().Be(1);
        selectionChanges.Should().Be(2);

        // The same line again changes nothing.
        document.Source.SelectedLine = document.Source.SelectedLine;
        selectionChanges.Should().Be(2);
        document.SelectedEntry!.FullAddress.Should().Be("0x6000");
    }

    [Fact]
    public async Task Typing_in_the_search_does_not_scroll_the_source()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.ShowSource = true;
        document.GoTo(0x1018, null);
        var sourceReveals = new List<int>();
        document.SourceRevealRequested += (_, line) => sourceReveals.Add(line);

        document.SearchText = "Identity";
        document.SearchText = "Ident";

        sourceReveals.Should().BeEmpty();
        document.Source!.HighlightedLines.First.Should().Be(LineOf(document, "[1018]"));
    }

    [Fact]
    public async Task Selecting_an_area_removes_the_mark()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.ShowSource = true;
        document.GoTo(0x1000, null);

        document.SelectedNode = document.Areas[0];

        document.Source!.HighlightedLines.Should().Be((0, 0));
        document.Source.Lines.Should().OnlyContain(l => !l.IsHighlighted);
    }

    // An XDD in which the vendor has no name and sub-index 1 of 1018h neither.
    private static async Task<string> BrokenXddAsync()
    {
        string text = (await File.ReadAllTextAsync(Harness.TestFile(Path.Join("roundtrip", "lf.xdd")), TestContext.Current.CancellationToken))
            .Replace("<co:vendorName>Example Vendor<", "<co:vendorName><", StringComparison.Ordinal)
            .Replace("name=\"Vendor ID\"", "name=\"\"", StringComparison.Ordinal);
        string path = Path.Join(Path.GetTempPath(), $"studio-{Guid.NewGuid():N}.xdd");
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        return path;
    }

    private static int LineWith(DocumentViewModel document, string text)
        => document.Source!.Lines.Single(l => l.Text.Contains(text, StringComparison.Ordinal)).Number;

    [Fact]
    public async Task The_text_of_an_xml_file_is_linked_to_the_selection_in_both_directions()
    {
        string path = await BrokenXddAsync();
        try
        {
            var harness = new Harness();
            await harness.Main.OpenFileAsync(path);
            DocumentViewModel document = harness.Document;
            document.ShowSource = true;
            SourceViewModel source = document.Source!;
            source.Lines[0].Text.Should().StartWith("<?xml");

            document.GoTo(0x1018, 1);
            int line = LineWith(document, "name=\"\"");
            source.HighlightedLines.Should().Be((line, line));

            source.SelectedLine = source.Lines[LineWith(document, "index=\"1000\"") - 1];
            document.SelectedEntry!.FullAddress.Should().Be("0x1000");

            source.SelectedLine = source.Lines[0];
            document.SelectedEntry!.FullAddress.Should().Be("0x1000", "the line belongs to no object");

            source.Highlight(0x5FFF, null, reveal: true);
            source.HighlightedLines.Should().Be((0, 0), "the file has no such object");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task The_analysis_of_an_xml_text_gives_the_findings_of_the_model_their_lines()
    {
        string path = await BrokenXddAsync();
        try
        {
            var service = new DeviceDocumentService();
            DeviceDocument document = await service.OpenAsync(path, TestContext.Current.CancellationToken);
            var analysis = SourceAnalysis.Of(document, service);

            ProblemList.Merge(service.Validate(document), analysis).Should().NotBeEmpty().And.OnlyContain(i => i.Line != null);
            SourceAnalysis.From(EdsDcfStudio.Core.Validation.DocumentAnalysis.Empty).Should().BeSameAs(SourceAnalysis.Empty);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task A_finding_of_an_xml_file_is_marked_at_its_line_and_leads_there()
    {
        string path = await BrokenXddAsync();
        try
        {
            var harness = new Harness();
            await harness.Main.OpenFileAsync(path);
            DocumentViewModel document = harness.Document;
            document.SelectedIssue = document.Issues.Single(i => i.Path == "DeviceInfo.VendorName");
            document.ShowIssueInSourceCommand.CanExecute(null).Should().BeTrue();
            document.ShowIssueInSourceCommand.Execute(null);

            SourceViewModel source = document.Source!;
            source.SelectedLine!.Text.Should().Contain("<co:vendorName>");
            source.SelectedLine.IsError.Should().BeTrue();
            source.SelectedLine.MarkerToolTip.Should().Contain(document.SelectedIssue!.Message);
            source.MarkedLineCount.Should().Be(document.Issues.Select(i => i.Line).Distinct().Count());

            document.SelectedIssue = document.Issues.Single(i => i.ObjectIndex == 0x1018 && i.SubIndex == 1);
            source.SelectedLine!.Number.Should().Be(LineWith(document, "name=\"\""));
            document.SelectedEntry!.FullAddress.Should().Be("0x1018:01");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Findings_of_the_raw_text_are_marked_in_the_gutter_with_their_code_and_message()
    {
        string path = await BrokenEdsAsync();
        try
        {
            var harness = new Harness();
            await harness.Main.OpenFileAsync(path);
            DocumentViewModel document = harness.Document;
            document.ShowSource = true;

            int line = LineOf(document, "DefaultValue=300");
            SourceLineViewModel marked = document.Source!.Lines[line - 1];
            marked.IsError.Should().BeTrue();
            marked.HasMarker.Should().BeTrue();
            marked.MarkerToolTip.Should().NotBeNullOrWhiteSpace().And.Contain(": ");
            document.Source.MarkedLineCount.Should().BeGreaterThan(0);
            document.Source.Lines.Where(l => l.IsError).Should().Contain(marked);
            document.Source.Lines[0].HasMarker.Should().BeFalse();

            // The same findings are in the problems panel, with their line.
            document.Issues.Should().Contain(i => i.IsFromSource && i.Line == line && i.IsError);

            // Validating again keeps the markers.
            document.Validate();
            document.Source.Lines[line - 1].IsError.Should().BeTrue();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task A_validator_that_fails_leaves_the_text_without_markers()
    {
        var harness = new Harness();
        DeviceDocument document = await new DeviceDocumentService().OpenAsync(Harness.TestFile("sample-device.eds"), TestContext.Current.CancellationToken);
        var view = new DocumentViewModel(document, new ThrowingSourceValidation(), harness.Localizer, harness.Clipboard);

        Action show = () => view.ShowSource = true;

        show.Should().NotThrow();
        view.Source!.Lines.Should().NotBeEmpty().And.OnlyContain(l => !l.HasMarker);
    }

    private sealed class ThrowingSourceValidation : IDeviceDocumentService
    {
        private readonly DeviceDocumentService _inner = new();

        public Task<DeviceDocument> OpenAsync(string filePath, CancellationToken cancellationToken = default) => _inner.OpenAsync(filePath, cancellationToken);

        public DeviceDocument CreateFromTemplate(DeviceTemplate template, NewDeviceOptions options) => _inner.CreateFromTemplate(template, options);

        public DeviceDocument CreateConfiguration(DeviceDocument dataSheet, DcfOptions options) => _inner.CreateConfiguration(dataSheet, options);
        public ConversionResult Convert(DeviceDocument source) => _inner.Convert(source);


        public Task<DeviceDocument> SaveAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default) => _inner.SaveAsync(document, filePath, cancellationToken);

        public Task<DeviceDocument?> SaveAsNewFileAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default) => _inner.SaveAsNewFileAsync(document, filePath, cancellationToken);

        public IReadOnlyList<EdsDcfNet.Validation.ValidationIssue> Validate(DeviceDocument document) => _inner.Validate(document);

        public string? GetSourceText(DeviceDocument document) => _inner.GetSourceText(document);

        public PendingText GetPendingText(DeviceDocument document) => _inner.GetPendingText(document);

        public DeviceDocument? ReadSavedState(DeviceDocument document) => _inner.ReadSavedState(document);

        // The real service never lets this escape; a stand-in that returns nothing is what the view model sees then.
        public IReadOnlyList<EdsDcfNet.Validation.IniValidationIssue> ValidateSource(DeviceDocument document, string sourceText, SourceValidationOptions? options = null) => [];
    }

    [Fact]
    public async Task The_summary_is_rendered_again_when_the_language_changes()
    {
        Harness harness = await OpenAsync();
        harness.Document.ShowSource = true;
        int count = harness.Document.Source!.Lines.Count;

        harness.Localizer.SetLanguage("de");

        harness.Document.Source.Summary.Should().Be($"Zeilen: {count}");
    }

    [Fact]
    public void A_new_document_shows_what_saving_would_write_and_follows_the_selection_too()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.ProductName = "Valve PV-16";
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        DocumentViewModel document = harness.Document;

        document.ShowSource = true;

        document.IsNew.Should().BeTrue();
        document.Source!.IsPreview.Should().BeTrue();
        document.Source.HasText.Should().BeTrue();
        document.Source.Lines.Select(l => l.Text).Should().Contain("[FileInfo]").And.Contain("ProductName=Valve PV-16");

        document.GoTo(0x1018, 1);
        document.Source.HighlightedLines.First.Should().Be(LineOf(document, "[1018sub1]"));
    }

    [Fact]
    public async Task After_saving_the_pane_shows_the_text_of_the_file()
    {
        string path = Path.Join(Path.GetTempPath(), $"studio-{Guid.NewGuid():N}.eds");
        try
        {
            var harness = new Harness(saveTo: path);
            harness.Main.NewCommand.Execute(null);
            harness.Main.NewDevice.ProductName = "Valve PV-16";
            harness.Main.NewDevice.VendorName = "Test Vendor";
            harness.Main.NewDevice.CreateCommand.Execute(null);
            DocumentViewModel document = harness.Document;
            document.ShowSource = true;
            document.GoTo(0x1018, 1);
            document.Source!.IsPreview.Should().BeTrue();

            await harness.Main.SaveCommand.ExecuteAsync(null);

            document.IsNew.Should().BeFalse();
            document.Source.IsPreview.Should().BeFalse();
            document.Source.Lines.Select(l => l.Text).Should().Equal(SourceMap.SplitLines(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)));
            document.Source.HighlightedLines.First.Should().Be(LineOf(document, "[1018sub1]"), "the mark follows the new text");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task The_palette_offers_the_source_and_the_way_back()
    {
        Harness harness = await OpenAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;

        palette.Open();
        palette.Query = "source";
        palette.Results.Select(r => r.Title).Should().Contain("Show source");
        palette.Run(palette.Results.Single(r => r.Title == "Show source"));
        harness.Document.ShowSource.Should().BeTrue();

        palette.Open();
        palette.Query = "source";
        palette.Results.Single(r => r.Title == "Show source").IsAvailable.Should().BeFalse("it shows already");
        palette.Query = "overview";
        palette.Run(palette.Results.Single(r => r.Title == "Show overview"));
        harness.Document.ShowSource.Should().BeFalse();
    }

    [Fact]
    public async Task The_state_belongs_to_the_document()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel first = harness.Document;
        first.ShowSource = true;

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));

        harness.Document.Should().NotBeSameAs(first);
        harness.Document.ShowSource.Should().BeFalse();
        first.ShowSource.Should().BeTrue();
    }
}

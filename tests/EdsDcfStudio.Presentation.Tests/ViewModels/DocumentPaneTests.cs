using System.Text.Json;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>The view bar: one view of the document at a time, the CAN-IDs, and what can be made of the document.</summary>
public sealed class DocumentPaneTests
{
    private static async Task<Harness> OpenAsync(string name = "sample-node.dcf")
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile(name));
        return harness;
    }

    [Fact]
    public async Task Beside_the_tree_a_view_always_shows()
    {
        DocumentViewModel document = (await OpenAsync()).Document;
        document.Pane.Should().Be(DocumentPane.Overview);

        document.SelectPaneCommand.Execute(DocumentPane.CanIds);
        document.SelectPaneCommand.Execute(DocumentPane.CanIds);
        document.Pane.Should().Be(DocumentPane.CanIds);

        document.ShowPdos = false;
        document.Pane.Should().Be(DocumentPane.CanIds, "turning off a view that does not show changes nothing");
        document.ShowCanIds = false;
        document.Pane.Should().Be(DocumentPane.Overview);
    }

    [Fact]
    public async Task The_table_takes_the_place_of_the_overview_and_gives_it_back()
    {
        DocumentViewModel document = (await OpenAsync()).Document;

        document.IsTableView = true;
        (document.Pane, document.PaneBesideTable).Should().Be((DocumentPane.None, false));
        document.IsTableView = false;
        document.Pane.Should().Be(DocumentPane.Overview);

        document.IsTableView = true;
        document.SelectPaneCommand.Execute(DocumentPane.Overview);
        (document.ShowOverview, document.PaneBesideTable).Should().Be((true, true), "the overview can also stand beside the table");
        document.SelectPaneCommand.Execute(DocumentPane.Overview);
        document.Pane.Should().Be(DocumentPane.None);

        document.ShowTargets = true;
        document.ClosePaneCommand.Execute(null);
        document.Pane.Should().Be(DocumentPane.None);
    }

    [Fact]
    public async Task The_CAN_IDs_are_narrowed_by_range_format_and_text()
    {
        DocumentViewModel document = (await OpenAsync("pdo-drive.eds")).Document;
        document.ShowCanIds = true;
        CanIdsViewModel view = document.CanIds!;
        int all = view.Rows.Count;
        all.Should().BePositive();
        view.Bands.Count(b => !b.Extended).Should().Be(16);
        view.ClearCommand.CanExecute(null).Should().BeFalse();

        view.SelectBandCommand.Execute(view.Bands[0]);
        (view.FormatIndex, view.SelectedBand).Should().Be((1, view.Bands[0].Label));
        view.Rows.Should().OnlyContain(r => r.Assignment.Identifier < 128);

        view.ClearCommand.Execute(null);
        (view.Rows.Count, view.SelectedBand).Should().Be((all, string.Empty));

        view.Filter = "unmatched-xyz";
        view.IsEmpty.Should().BeTrue();
        view.Filter = "tpdo";
        view.Rows.Should().NotBeEmpty().And.OnlyContain(r => r.Service.StartsWith("TPDO"));
        view.FormatIndex = 2;
        view.Rows.Should().OnlyContain(r => r.Assignment.Extended);
    }

    [Fact]
    public async Task A_row_of_the_CAN_IDs_and_the_selected_object_follow_each_other()
    {
        DocumentViewModel document = (await OpenAsync("pdo-drive.eds")).Document;
        document.GoTo(0x1800, 1);
        document.ShowCanIds = true;
        document.CanIds!.SelectedRow!.Address.Should().Be("0x1800:01");

        document.CanIds.SelectedRow = document.CanIds.Rows.First(r => r.Assignment.Index == 0x1400);
        document.SelectedEntry!.Index.Should().Be(0x1400);
        document.GoTo(0x1000, null);
        document.CanIds.SelectedRow.Should().BeNull();
    }

    [Fact]
    public async Task The_CAN_IDs_follow_a_change_and_the_language()
    {
        Harness harness = await OpenAsync("pdo-drive.eds");
        DocumentViewModel document = harness.Document;
        document.ShowCanIds = true;
        document.GoTo(0x1800, 1);
        Type("0x20000123");
        document.CanIds!.Rows.Single(r => r.Address == "0x1800:01").CanId.Should().Be("0x00000123");
        IdBand extended = document.CanIds.Bands.Single(b => b.Label == "0x00000123");
        extended.ToString().Should().Be("0x00000123 · 1 / 1");
        document.CanIds.SelectBandCommand.Execute(extended);
        document.CanIds.Rows.Should().ContainSingle();

        document.GoTo(0x1801, 1);
        Type("0x20000123");
        document.CanIds.Bands.Single(b => b.Label == "0x00000123").ToString().Should().EndWith("!");
        document.CanIds.Rows.Should().HaveCount(2).And.OnlyContain(r => r.Alert);

        harness.Main.Settings.SelectedLanguage = harness.Main.Settings.Languages.Single(l => l.Tag == "de");
        document.CanIds.Formats[0].Should().Be("Alle");
        document.CanIds.FormatIndex.Should().Be(2);
        document.CanIds.Rows[0].State.Should().Be("Konflikt");

        void Type(string text)
        {
            EditableFieldViewModel field = document.SelectedEntry!.DefaultValueField;
            field.BeginEdit();
            field.EditText = text;
            field.Commit().Should().BeTrue();
        }
    }

    [Fact]
    public async Task The_palette_offers_the_views_that_do_not_show()
    {
        Harness harness = await OpenAsync();
        harness.Document.ShowCanIds = true;
        Titles().Should().Contain(["Show overview", "Show PDOs", "Check target compatibility", "Supplier acceptance report…", "Compare with another file…"])
            .And.NotContain(["Show CAN-ID allocation", "Close the view beside the table"]);

        foreach ((string title, DocumentPane pane) in new[]
        {
            ("Show overview", DocumentPane.Overview), ("Show PDOs", DocumentPane.Pdos), ("Show profile objects", DocumentPane.Profile),
            ("Check formulas for all node-IDs", DocumentPane.NodeIds), ("Check target compatibility", DocumentPane.Targets),
            ("Show source", DocumentPane.Source), ("Show CAN-ID allocation", DocumentPane.CanIds),
        })
        {
            Run(title);
            harness.Document.Pane.Should().Be(pane);
        }

        harness.Document.IsTableView = true;
        Run("Close the view beside the table");
        harness.Document.Pane.Should().Be(DocumentPane.None);

        IEnumerable<string> Titles()
        {
            harness.Main.Palette.Open();
            return [.. harness.Main.Palette.Results.Select(e => e.Title)];
        }

        void Run(string title)
        {
            harness.Main.Palette.Open();
            harness.Main.Palette.Query = title;
            harness.Main.Palette.SelectedItem = harness.Main.Palette.Results.First(e => e.Title == title);
            harness.Main.Palette.RunSelected();
        }
    }

    [Theory]
    [InlineData("sample-device.eds")]
    [InlineData("sample-node.dcf")]
    [InlineData("convert-device.xdd")]
    [InlineData("roundtrip/crlf.xdc")]
    [InlineData("safety-encoder.eds")]
    public async Task The_archive_describes_the_open_file_and_holds_its_digest(string name)
    {
        string path = Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var harness = new Harness(reportTo: path);
            harness.Main.ExportReviewCommand.CanExecute(ReviewExport.Archive).Should().BeFalse("no document is open");
            await harness.Main.OpenFileAsync(Harness.TestFile(name));
            await harness.Main.ExportReviewCommand.ExecuteAsync(ReviewExport.Archive);
            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
            json.RootElement.GetProperty("sha256").GetString().Should().HaveLength(64);
            json.RootElement.GetProperty("fileName").GetString().Should().Be(Path.GetFileName(name));
            json.RootElement.GetProperty("validation").GetProperty("findings").ValueKind.Should().Be(JsonValueKind.Array);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Compare_with_puts_the_document_in_front_on_the_right_and_keeps_a_comparison_it_is_part_of()
    {
        Harness harness = await OpenAsync("valve-1.0.eds");
        DocumentViewModel first = harness.Document;
        harness.Main.CompareWithCommand.Execute(null);
        harness.Main.IsShowingCompare.Should().BeTrue();
        (harness.Main.Compare.Left, harness.Main.Compare.Right?.Document).Should().Be((null, first));

        await harness.Main.OpenFileAsync(Harness.TestFile("valve-2.0.eds"));
        DocumentViewModel second = harness.Main.ActiveDocument!;
        harness.Main.CompareWithCommand.Execute(null);
        (harness.Main.Compare.Left?.Document, harness.Main.Compare.Right?.Document).Should().Be((first, second));

        harness.Main.ActiveDocument = first;
        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        harness.Main.CompareWithCommand.Execute(null);
        (harness.Main.Compare.Left?.Document, harness.Main.Compare.Right?.Document).Should().Be((first, second));
    }

    [Fact]
    public async Task Active_identifiers_fill_the_map_and_a_missing_one_leads_to_its_object()
    {
        string path = Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".dcf");
        string text = (await File.ReadAllTextAsync(Harness.TestFile("safety-encoder.dcf"), TestContext.Current.CancellationToken)).ReplaceLineEndings("\n");
        int from = text.IndexOf("[1302sub5]", StringComparison.OrdinalIgnoreCase);
        await File.WriteAllTextAsync(path, text.Remove(from, text.IndexOf("\n[", from, StringComparison.Ordinal) + 1 - from), TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        File.Delete(path);
        DocumentViewModel document = harness.Document;
        document.ShowCanIds = true;
        CanIdsViewModel view = document.CanIds!;

        IdBand band = view.Bands.First(b => b.Used > 0);
        (band.ShortLabel, band.Contains(null)).Should().Be(("0x100", false));
        band.ToString().Should().Be($"0x100 – 0x17F · {band.Occupancy}");
        view.Rows[0].ToString().Should().Contain("SRDO").And.Contain("Active");

        CanIdRow missing = view.Rows.Single(r => r.Address == "0x1302:05");
        (missing.CanId, missing.Raw, missing.State).Should().Be(("—", "—", "Missing"));
        view.SelectedRow = missing;
        document.SelectedEntry!.Index.Should().Be(0x1302);
    }

    [Theory]
    [InlineData(false, DocumentPane.Overview)]
    [InlineData(true, DocumentPane.None)]
    public async Task Saving_in_a_format_without_target_systems_leaves_their_view(bool table, DocumentPane left)
    {
        Harness harness = await OpenAsync("sample-device.eds");
        DocumentViewModel document = harness.Document;
        DeviceDocument other = await new DeviceDocumentService().OpenAsync(Harness.TestFile("convert-device.xdd"), TestContext.Current.CancellationToken);
        document.IsTableView = table;
        document.ShowTargets = true;

        document.Saved(document.Document);
        document.ShowTargets.Should().BeTrue();
        document.Saved(other);

        (document.CanCheckTargets, document.Pane).Should().Be((false, left));
    }

    [Fact]
    public async Task Without_a_document_nothing_is_compared_or_exported()
    {
        var harness = new Harness();
        harness.Main.CompareWithCommand.Execute(null);
        harness.Main.IsShowingCompare.Should().BeFalse();
        await harness.Main.ExportReviewCommand.ExecuteAsync(ReviewExport.Device);
        harness.FilePicker.SuggestedReportName.Should().BeNull();
    }

    [Theory]
    [InlineData(ReviewExport.Device, "sample-node-device")]
    [InlineData(ReviewExport.Supplier, "sample-node-supplier")]
    [InlineData(ReviewExport.Identifiers, "sample-node-identifiers")]
    public async Task A_report_names_its_file_after_the_document(ReviewExport kind, string name)
    {
        Harness harness = await OpenAsync();
        await harness.Main.ExportReviewCommand.ExecuteAsync(kind);
        harness.FilePicker.SuggestedReportName.Should().Be(name);
    }

    [Theory]
    [InlineData(".html")]
    [InlineData(".pdf")]
    public async Task A_report_is_written_in_the_chosen_format(string extension)
    {
        string path = Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString("N") + extension);
        try
        {
            var harness = new Harness(reportTo: path);
            await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
            await harness.Main.ExportReviewCommand.ExecuteAsync(ReviewExport.Supplier);
            new FileInfo(path).Length.Should().BePositive();
        }
        finally
        {
            File.Delete(path);
        }
    }
}

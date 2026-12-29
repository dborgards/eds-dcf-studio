using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class DataSheetPanelTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    private async Task<Harness> OpenAsync(string testFile, string? pickedFile = null)
    {
        var harness = new Harness(pickedFile: pickedFile);
        await harness.Main.OpenFileAsync(_files.Copy(testFile));
        return harness;
    }

    // The EDS allows a heartbeat time of 100 ms at most; the DCF configures 500.
    private string StricterDataSheet(string name = "sample-device.eds")
    {
        string path = Path.Join(_files.Directory, name);
        File.WriteAllText(
            path,
            File.ReadAllText(Harness.TestFile("sample-device.eds")).ReplaceLineEndings("\n")
                .Replace("AccessType=rw\nDefaultValue=0\n", "AccessType=rw\nDefaultValue=0\nLowLimit=0\nHighLimit=100\n", StringComparison.Ordinal));
        return path;
    }

    [Fact]
    public async Task The_chip_names_the_data_sheet_and_the_finding_has_plain_words()
    {
        string eds = StricterDataSheet();

        Harness harness = await OpenAsync("sample-node.dcf");

        DataSheetViewModel state = harness.Document.DataSheetState;
        (state.IsVisible, state.IsChecked, state.IsMuted, state.IsWarning).Should().Be((true, true, false, false));
        (state.ChipText, state.Path, state.Summary).Should().Be(("sample-device.eds", eds, "This DCF is checked against sample-device.eds"));
        ValidationIssueViewModel issue = harness.Document.Issues.Single(i => i.Origin == FindingOrigin.DataSheet);
        (issue.Code, issue.Address, issue.OriginText, issue.PlainTitle).Should().Be(
            ("REF006", "0x1017", "Comparison with the EDS/XDD", "Configured value outside the limits of the EDS"));

        harness.Localizer.SetLanguage("de");
        state.Summary.Should().Be("Diese DCF wird gegen sample-device.eds geprüft");
    }

    [Fact]
    public async Task Only_a_configuration_shows_the_chip()
        => (await OpenAsync("sample-device.eds")).Document.DataSheetState.IsVisible.Should().BeFalse();

    [Fact]
    public async Task A_data_sheet_that_lies_elsewhere_can_be_chosen_and_given_up_again()
    {
        string elsewhere = StricterDataSheet("firmware-2.eds");
        Harness harness = await OpenAsync("sample-node.dcf", elsewhere);
        DataSheetViewModel state = harness.Document.DataSheetState;
        (state.IsMuted, state.Summary).Should().Be((true, "Not checked against the EDS: sample-device.eds is not in the folder of this DCF"));

        await harness.Main.ChooseDataSheetCommand.ExecuteAsync(null);

        (state.IsChecked, state.IsChosen, state.ChipText).Should().Be((true, true, "firmware-2.eds"));
        harness.Document.Issues.Should().Contain(i => i.Code == "REF006");
        harness.Document.IsModified.Should().BeFalse("the choice is not written into the DCF");
        harness.Document.CreateReport("1.0", DateTimeOffset.UnixEpoch).DataSheetPath.Should().Be(elsewhere);

        harness.Main.UseNamedDataSheetCommand.Execute(null);

        (state.IsMuted, state.IsChosen).Should().Be((true, false));
        harness.Document.Issues.Should().NotContain(i => i.Origin == FindingOrigin.DataSheet);
    }

    [Fact]
    public async Task A_file_of_another_format_is_refused()
    {
        Harness harness = await OpenAsync("sample-node.dcf", Harness.TestFile("convert-device.xdd"));

        await harness.Main.ChooseDataSheetCommand.ExecuteAsync(null);

        harness.Document.DataSheetState.IsChosen.Should().BeFalse();
        harness.Main.StatusText.Should().StartWith("convert-device.xdd is not an EDS file");
    }

    [Fact]
    public async Task An_xdc_is_checked_against_an_xdd_and_the_texts_say_so()
    {
        var service = new DeviceDocumentService();
        DeviceDocument xdc = service.Convert(await service.OpenAsync(Harness.TestFile("sample-node.dcf"), TestContext.Current.CancellationToken)).Document;
        string path = Path.Join(_files.Directory, "node.xdc");
        await service.SaveAsync(xdc, path, TestContext.Current.CancellationToken);
        var harness = new Harness(pickedFile: Harness.TestFile("convert-device.xdd"));
        await harness.Main.OpenFileAsync(path);
        DataSheetViewModel state = harness.Document.DataSheetState;
        (state.IsMuted, state.Summary).Should().Be((true, "Not checked against the XDD: node.xdd is not in the folder of this XDC"));
        state.Scope.Should().StartWith("An XDC does not name its XDD.");

        await harness.Main.ChooseDataSheetCommand.ExecuteAsync(null);

        (state.IsChecked, state.Summary).Should().Be((true, "This XDC is checked against convert-device.xdd"));
        ValidationIssueViewModel issue = harness.Document.Issues.First(i => i.Origin == FindingOrigin.DataSheet);
        (issue.PlainTitle + issue.Explanation + issue.Action).Should().Contain("XDD").And.NotContain("EDS").And.NotContain("{");
    }

    [Fact]
    public async Task An_xdc_the_rules_cannot_read_is_not_blamed_on_its_xdd()
    {
        DataSheetViewModel state = (await OpenAsync("sample-node.dcf")).Document.DataSheetState;

        state.Update(new DataSheetReference(DataSheetStatus.NotCheckable, "node.xdd", IsXml: true));

        (state.IsWarning, state.IsChecked, state.IsMuted).Should().Be((true, false, false));
        state.Summary.Should().Be("Not checked against node.xdd: the rules cannot read this XDC");
    }

    [Fact]
    public async Task An_eds_is_refused_for_an_xdc()
    {
        var service = new DeviceDocumentService();
        DeviceDocument xdc = service.Convert(await service.OpenAsync(Harness.TestFile("sample-node.dcf"), TestContext.Current.CancellationToken)).Document;
        string path = Path.Join(_files.Directory, "node.xdc");
        await service.SaveAsync(xdc, path, TestContext.Current.CancellationToken);
        var harness = new Harness(pickedFile: Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(path);

        await harness.Main.ChooseDataSheetCommand.ExecuteAsync(null);

        harness.Document.DataSheetState.IsChosen.Should().BeFalse();
        harness.Main.StatusText.Should().StartWith("sample-device.eds is not an XDD file");
    }

    [Fact]
    public async Task The_setting_switches_the_check_off_and_choosing_a_file_on_again()
    {
        string eds = StricterDataSheet();
        Harness harness = await OpenAsync("sample-node.dcf", eds);

        harness.Settings.CheckDataSheet = false;

        harness.Store.Current.CheckDataSheet.Should().BeFalse();
        harness.Document.DataSheetState.IsMuted.Should().BeTrue();
        harness.Document.Issues.Should().NotContain(i => i.Origin == FindingOrigin.DataSheet);

        await harness.Main.ChooseDataSheetCommand.ExecuteAsync(null);

        harness.Settings.CheckDataSheet.Should().BeTrue();
        harness.Document.DataSheetState.IsChecked.Should().BeTrue();
    }

    [Fact]
    public async Task The_chip_says_why_there_was_no_check()
    {
        string eds = StricterDataSheet("chosen.eds");
        string dcf = _files.Copy("sample-node.dcf");
        File.WriteAllText(dcf, File.ReadAllText(dcf).Replace("LastEDS=sample-device.eds", "LastEDS=", StringComparison.Ordinal));
        var harness = new Harness(pickedFile: eds);
        await harness.Main.OpenFileAsync(dcf);
        DataSheetViewModel state = harness.Document.DataSheetState;
        (state.IsMuted, state.ChipText, state.HasPath, state.Summary).Should().Be((true, "EDS", false, harness.Localizer["DataSheet_NotNamed"]));

        await harness.Main.ChooseDataSheetCommand.ExecuteAsync(null);
        (state.IsChecked, state.HasPath).Should().Be((true, true));

        File.WriteAllText(eds, "this is no EDS");
        harness.Main.UseNamedDataSheetCommand.Execute(null);
        await harness.Main.ChooseDataSheetCommand.ExecuteAsync(null);
        (state.IsWarning, state.IsMuted).Should().Be((true, false));
        state.Summary.Should().Contain("chosen.eds");

        File.Delete(eds);
        harness.Main.UseNamedDataSheetCommand.Execute(null);
        await harness.Main.ChooseDataSheetCommand.ExecuteAsync(null);
        (state.IsMuted, state.IsChosen, state.Summary).Should().Be((true, true, harness.Localizer.Format("DataSheet_ChosenGone", "chosen.eds", "EDS")));
    }

    [Fact]
    public async Task Choosing_does_nothing_without_a_configuration_or_a_file()
    {
        var harness = new Harness(pickedFile: StricterDataSheet("chosen.eds"));
        harness.Main.UseNamedDataSheetCommand.Execute(null);
        await harness.Main.ChooseDataSheetCommand.ExecuteAsync(null);
        harness.Main.ActiveDocument.Should().BeNull();

        await harness.Main.OpenFileAsync(_files.Copy("sample-device.eds"));
        await harness.Main.ChooseDataSheetCommand.ExecuteAsync(null);
        harness.Document.DataSheetState.IsVisible.Should().BeFalse();

        await harness.Main.OpenFileAsync(_files.Copy("sample-node.dcf"));
        harness.FilePicker.OpenPath = null;
        await harness.Main.ChooseDataSheetCommand.ExecuteAsync(null);
        harness.Document.DataSheetState.IsChosen.Should().BeFalse();
    }

    [Fact]
    public async Task A_data_sheet_that_changed_since_the_save_makes_no_finding_look_new()
    {
        _files.Copy("sample-device.eds");
        Harness harness = await OpenAsync("sample-node.dcf");
        StricterDataSheet();

        harness.Document.GoTo(0x2000, null);
        harness.Document.SelectedEntry!.HighLimitField.BeginEditCommand.Execute(null);
        harness.Document.SelectedEntry.HighLimitField.EditText = "2000";
        harness.Document.SelectedEntry.HighLimitField.Commit();

        harness.Document.Issues.Where(i => i.Origin == FindingOrigin.DataSheet).Select(i => (i.Code, i.IsNewSinceSave))
            .Should().BeEquivalentTo([("REF006", false), ("REF005", true)]);
    }

    [Fact]
    public async Task An_edit_is_checked_against_the_data_sheet_and_marked_as_new()
    {
        _files.Copy("sample-device.eds");
        Harness harness = await OpenAsync("sample-node.dcf");
        harness.Document.Issues.Should().NotContain(i => i.Origin == FindingOrigin.DataSheet);
        harness.Document.GoTo(0x2000, null);

        harness.Document.SelectedEntry!.HighLimitField.BeginEditCommand.Execute(null);
        harness.Document.SelectedEntry.HighLimitField.EditText = "2000";
        harness.Document.SelectedEntry.HighLimitField.Commit();

        ValidationIssueViewModel issue = harness.Document.Issues.Single(i => i.Origin == FindingOrigin.DataSheet);
        (issue.Code, issue.IsNewSinceSave).Should().Be(("REF005", true));
    }

    [Fact]
    public async Task A_report_notices_an_EDS_that_was_replaced_with_its_old_time()
    {
        string eds = _files.Copy("sample-device.eds");
        Harness harness = await OpenAsync("sample-node.dcf");
        DateTime written = File.GetLastWriteTimeUtc(eds);
        string text = await File.ReadAllTextAsync(eds, TestContext.Current.CancellationToken);
        string line = text.Split('\n').First(l => l.StartsWith("VendorNumber=", StringComparison.Ordinal)).TrimEnd();
        await File.WriteAllTextAsync(eds, text.Replace(line, line[..^1] + (line[^1] == '9' ? '8' : '9'), StringComparison.Ordinal), TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(eds, written);

        harness.Main.CreateReview()!.Render(ReviewExport.Supplier, ReportFormat.Markdown).Should().Contain("REF007");
    }

    [Fact]
    public async Task A_report_checks_again_against_the_data_sheet_as_it_is_now()
    {
        Harness harness = await OpenAsync("sample-node.dcf");
        harness.Document.Issues.Should().NotContain(i => i.Code == "REF006");
        harness.Main.CreateReview()!.Render(ReviewExport.Supplier, ReportFormat.Markdown).Should().Contain("None — not checked against an EDS");

        string eds = StricterDataSheet();
        string report = harness.Main.CreateReview()!.Render(ReviewExport.Supplier, ReportFormat.Markdown);

        report.Should().Contain("REF006").And.Contain(Path.GetFileName(eds));
        harness.Document.Issues.Should().Contain(i => i.Code == "REF006", "the window says the same as the report");
    }
}

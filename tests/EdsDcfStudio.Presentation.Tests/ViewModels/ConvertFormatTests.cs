using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class ConvertFormatTests : IDisposable
{
    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public ConvertFormatTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static async Task<Harness> Opened(string file = "convert-device.eds", string? saveTo = null)
    {
        var harness = new Harness(saveTo: saveTo);
        await harness.Main.OpenFileAsync(Harness.TestFile(file));
        return harness;
    }

    [Theory]
    [InlineData("sample-device.eds", "Convert to XDD…")]
    [InlineData("sample-node.dcf", "Convert to XDC…")]
    [InlineData("roundtrip/crlf.xdd", "Convert to EDS…")]
    [InlineData("roundtrip/crlf.xdc", "Convert to DCF…")]
    public async Task The_command_names_the_counterpart_of_the_document_in_front(string file, string expected)
    {
        Harness harness = await Opened(file);

        harness.Main.ConvertText.Should().Be(expected);
        harness.Document.ConvertText.Should().Be(expected);
        harness.Main.ConvertFormatCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task The_command_is_only_there_while_a_document_shows()
    {
        var harness = new Harness();
        harness.Main.ConvertFormatCommand.CanExecute(null).Should().BeFalse();
        harness.Main.ConvertText.Should().Be("Convert…");

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        harness.Main.NewCommand.Execute(null);
        harness.Main.ConvertFormatCommand.CanExecute(null).Should().BeFalse("the New page covers the document");
        harness.Main.NewDevice.CancelCommand.Execute(null);

        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);
        harness.Main.ConvertFormatCommand.CanExecute(null).Should().BeFalse("the folder validation covers it");
    }

    [Fact]
    public async Task The_result_is_a_new_tab_and_the_source_stays()
    {
        Harness harness = await Opened();
        DocumentViewModel source = harness.Document;

        harness.Main.ConvertFormatCommand.Execute(null);

        harness.Main.Documents.Should().HaveCount(2);
        DocumentViewModel converted = harness.Document;
        converted.Should().NotBeSameAs(source);
        converted.Title.Should().Be("convert-device.xdd");
        converted.IsNew.Should().BeTrue();
        converted.FormatName.Should().Be("XDD");
        converted.IsReadOnly.Should().BeFalse("it is written by the library's writer, not updated in place");
        converted.History.IsEditable.Should().BeTrue();
        converted.ConvertText.Should().Be("Convert to EDS…");
        converted.CanCreateDcf.Should().BeFalse();
        harness.Main.CanSave.Should().BeTrue();
        source.IsModified.Should().BeFalse();
        source.IsNew.Should().BeFalse();
        source.Conversion.Should().BeNull();
        harness.Main.StatusText.Should().Be("convert-device.xdd created from convert-device.eds. Save it to keep it.");
    }

    [Fact]
    public async Task The_new_tab_reports_the_differences()
    {
        Harness harness = await Opened();

        harness.Main.ConvertFormatCommand.Execute(null);

        ConversionReportViewModel report = harness.Document.Conversion!;
        report.HasEntries.Should().BeTrue();
        report.Summary.Should().Be($"Converted from convert-device.eds. Differences from the source: {report.Entries.Count}.");
        report.IsExpanded.Should().BeFalse();
        report.ToggleText.Should().Be("Show differences");
        report.ToggleCommand.Execute(null);
        report.IsExpanded.Should().BeTrue();
        report.ToggleText.Should().Be("Hide differences");

        report.Entries.Select(e => (e.KindText, e.Place, e.Values)).Should().Contain(
        [
            ("Not carried over", "Comments of the source file: 2", ""),
            ("Changed", "[2000] AccessType", "rww → rw"),
            ("Not carried over", "[DeviceInfo] CompactPDO", "0x5"),
            ("Added", "[1003sub1]", ""),
        ]);
    }

    [Fact]
    public async Task A_conversion_that_loses_nothing_says_so_in_one_line()
    {
        Harness harness = await Opened("roundtrip/crlf.xdd");

        harness.Main.ConvertFormatCommand.Execute(null);

        ConversionReportViewModel report = harness.Document.Conversion!;
        report.HasEntries.Should().BeFalse();
        report.Summary.Should().Be("Converted from crlf.xdd. Everything was carried over.");
    }

    [Fact]
    public async Task The_report_follows_the_language()
    {
        Harness harness = await Opened();
        harness.Main.ConvertFormatCommand.Execute(null);

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");

        ConversionReportViewModel report = harness.Document.Conversion!;
        report.Summary.Should().StartWith("Aus convert-device.eds umgewandelt.");
        report.ToggleText.Should().Be("Abweichungen anzeigen");
        report.Entries.Should().Contain(e => e.KindText == "Nicht übernommen");
        harness.Main.ConvertText.Should().Be("In EDS umwandeln…");
    }

    [Fact]
    public async Task Selecting_an_entry_of_an_object_goes_to_it()
    {
        Harness harness = await Opened();
        harness.Main.ConvertFormatCommand.Execute(null);
        DocumentViewModel converted = harness.Document;
        ConversionReportViewModel report = converted.Conversion!;

        report.SelectedEntry = report.Entries.First(e => e.Loss.Place == "[2000]");
        converted.SelectedEntry!.Index.Should().Be(0x2000);

        report.SelectedEntry = report.Entries.First(e => e.Loss.Place == "[1003sub1]");
        converted.SelectedEntry!.SubIndex.Should().Be(1);

        // An entry of no object leaves the selection.
        report.SelectedEntry = report.Entries.First(e => e.Loss.Place == "[Tool1]");
        converted.SelectedEntry!.SubIndex.Should().Be(1);
    }

    [Fact]
    public async Task Unsaved_changes_are_converted()
    {
        Harness harness = await Opened();
        harness.Document.GoTo(0x2000, null).Should().BeTrue();
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.NameField;
        field.BeginEdit();
        field.EditText = "Changed here";

        // Typed and not applied yet: the command applies it first.
        harness.Main.ConvertFormatCommand.Execute(null);

        harness.Document.Title.Should().Be("convert-device.xdd");
        harness.Document.Document.ObjectDictionary.Objects[0x2000].ParameterName.Should().Be("Changed here");
    }

    [Fact]
    public async Task An_opened_read_only_XDD_converts()
    {
        Harness harness = await Opened("convert-device.xdd");
        harness.Document.IsReadOnly.Should().BeTrue();

        harness.Main.ConvertFormatCommand.Execute(null);

        harness.Document.Title.Should().Be("convert-device.eds");
        harness.Document.IsReadOnly.Should().BeFalse();
        harness.Document.Conversion!.Entries.Should().Contain(e => e.Place == "ProfileBody ApplicationProcess");
    }

    [Fact]
    public async Task A_converted_XDD_can_be_edited_saved_and_is_read_only_like_any_opened_one_afterwards()
    {
        string target = Path.Join(_directory, "out.xdd");
        Harness harness = await Opened(saveTo: target);
        harness.Main.ConvertFormatCommand.Execute(null);

        await harness.Main.SaveCommand.ExecuteAsync(null);

        File.Exists(target).Should().BeTrue();
        harness.Document.Title.Should().Be("out.xdd");
        harness.Document.IsReadOnly.Should().BeTrue();
        harness.Document.Conversion.Should().NotBeNull("the report lives while the document is open");
    }

    [Fact]
    public async Task A_converted_XDD_offers_no_editor_for_what_XML_cannot_hold()
    {
        Harness harness = await Opened();
        harness.Main.ConvertFormatCommand.Execute(null);

        IReadOnlyList<FileRowViewModel> rows = harness.Document.Sections.Single(s => s.Id == "File").Rows;

        rows.Where(r => r.IsEditable).Select(r => r.Label)
            .Should().NotContain(["File revision", "Description"], "a text typed there would be gone with the save")
            .And.Contain("Created by");
    }
}

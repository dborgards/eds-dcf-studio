using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class CreateDcfTests : IDisposable
{
    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public CreateDcfTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static async Task<Harness> Opened(string file = "sample-device.eds", string? saveTo = null)
    {
        var harness = new Harness(saveTo: saveTo);
        await harness.Main.OpenFileAsync(Harness.TestFile(file));
        return harness;
    }

    private static DcfFormViewModel Show(Harness harness)
    {
        harness.Main.CreateDcfCommand.Execute(null);
        return harness.Main.DcfForm ?? throw new InvalidOperationException("The page did not open.");
    }

    [Fact]
    public async Task The_command_is_only_there_for_an_eds_that_shows()
    {
        var harness = new Harness();
        harness.Main.CreateDcfCommand.CanExecute(null).Should().BeFalse("nothing is open");

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        harness.Main.CreateDcfCommand.CanExecute(null).Should().BeFalse("a DCF is configured already");

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        harness.Main.CreateDcfCommand.CanExecute(null).Should().BeTrue();

        harness.Main.NewCommand.Execute(null);
        harness.Main.CreateDcfCommand.CanExecute(null).Should().BeFalse("the New page covers the document");
        harness.Main.NewDevice.CancelCommand.Execute(null);

        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);
        harness.Main.CreateDcfCommand.CanExecute(null).Should().BeFalse("the folder validation covers it");
    }

    [Fact]
    public async Task The_page_covers_the_document_and_can_be_left()
    {
        Harness harness = await Opened();

        DcfFormViewModel form = Show(harness);

        harness.Main.ShowDcfPage.Should().BeTrue();
        harness.Main.ShowDocument.Should().BeFalse();
        harness.Main.SelectedTab.Should().BeNull();
        form.Title.Should().Be("Create DCF from sample-device.eds");

        form.CancelCommand.Execute(null);
        harness.Main.ShowDocument.Should().BeTrue();

        Show(harness);
        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);
        harness.Main.DcfForm.Should().BeNull("Ctrl+W closes the page first");
        harness.Main.Documents.Should().ContainSingle();
    }

    [Fact]
    public async Task Choosing_a_tab_or_the_new_page_leaves_the_page()
    {
        Harness harness = await Opened();
        Show(harness);

        harness.Main.SelectedTab = harness.Main.Documents[0];
        harness.Main.DcfForm.Should().BeNull();

        Show(harness);
        harness.Main.NewCommand.Execute(null);
        harness.Main.DcfForm.Should().BeNull();
        harness.Main.ShowNewPage.Should().BeTrue();
    }

    [Fact]
    public async Task Closing_the_eds_closes_the_page()
    {
        Harness harness = await Opened();
        Show(harness);

        await harness.Main.CloseDocumentCommand.ExecuteAsync(harness.Main.Documents[0]);

        harness.Main.DcfForm.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("128")]
    [InlineData("0x80")]
    [InlineData("-1")]
    [InlineData("05")]
    [InlineData("five")]
    public async Task A_node_id_outside_1_to_127_is_refused(string text)
    {
        Harness harness = await Opened();
        DcfFormViewModel form = Show(harness);
        form.HasNodeIdError.Should().BeFalse("nothing is refused before Create was asked for");
        form.NodeIdText = text;
        form.HasNodeIdError.Should().BeFalse();

        form.CreateCommand.Execute(null);

        harness.Main.Documents.Should().ContainSingle();
        form.NodeIdError.Should().Be("Enter a node-ID from 1 to 127.");

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");
        form.NodeIdError.Should().Be("Gib eine Node-ID von 1 bis 127 ein.");

        form.NodeIdText = "0x7F";
        form.HasNodeIdError.Should().BeFalse("the message follows what is typed once it was shown");
    }

    [Fact]
    public async Task A_network_number_and_names_that_cannot_be_written_are_refused()
    {
        Harness harness = await Opened();
        DcfFormViewModel form = Show(harness);
        form.NodeIdText = "1";
        form.NodeName = new string('n', 247);
        form.NetworkName = "a\u0001b";
        form.NetNumberText = "4294967296";

        form.CreateCommand.Execute(null);

        harness.Main.Documents.Should().ContainSingle();
        form.NodeNameError.Should().Be("At most 246 characters, without control characters.");
        form.NetworkNameError.Should().Be("At most 243 characters, without control characters.");
        form.NetNumberError.Should().Be("Enter a whole number from 0 to 4294967295.");
    }

    [Fact]
    public async Task The_form_offers_the_supported_bit_rates_and_starts_at_250()
    {
        Harness harness = await Opened();

        DcfFormViewModel form = Show(harness);

        form.BitRates.Should().Equal(125, 250, 500, 1000);
        form.SelectedBitRate.Should().Be(250);
        form.ShowNoBitRateHint.Should().BeFalse();
        form.IsSourceModified.Should().BeFalse();
    }

    [Fact]
    public async Task An_eds_without_supported_bit_rates_offers_all()
    {
        Harness harness = await Opened();
        harness.Document.Document.DeviceInfo.SupportedBaudRates = new EdsDcfNet.Models.BaudRates();

        DcfFormViewModel form = Show(harness);

        form.BitRates.Should().Equal(10, 20, 50, 125, 250, 500, 800, 1000);
        form.ShowNoBitRateHint.Should().BeTrue();
    }

    [Fact]
    public async Task Creating_opens_a_new_dcf_and_leaves_the_eds_alone()
    {
        Harness harness = await Opened();
        DocumentViewModel eds = harness.Document;
        DcfFormViewModel form = Show(harness);
        form.NodeIdText = "0x11";
        form.SelectedBitRate = 500;
        form.NodeName = "Valve 17";

        form.CreateCommand.Execute(null);

        harness.Main.DcfForm.Should().BeNull();
        harness.Main.Documents.Should().HaveCount(2);
        harness.Main.ShowDocument.Should().BeTrue();
        harness.Main.IsDocumentNew.Should().BeTrue();
        harness.Main.WindowTitle.Should().Be("sample-device.dcf – EdsDcf Studio");
        harness.Main.SaveCommand.CanExecute(null).Should().BeTrue();
        harness.Main.CreateDcfCommand.CanExecute(null).Should().BeFalse();
        harness.Document.FormatName.Should().Be("DCF");
        harness.Document.Document.Commissioning.Should().BeEquivalentTo(new { NodeId = (byte)17, Baudrate = (ushort)500, NodeName = "Valve 17" });
        harness.Document.Issues.Where(i => i.IsError).Should().BeEmpty();
        harness.Main.StatusText.Should().Be("sample-device.dcf created from sample-device.eds. Save it to keep it.");

        eds.IsModified.Should().BeFalse();
        eds.CanUndo.Should().BeFalse();
        eds.Document.Commissioning.Should().BeNull();
    }

    [Fact]
    public async Task Node_id_values_of_the_new_document_use_its_node_id()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.SelectedTemplate = harness.Main.NewDevice.Templates.First(t => t.Specification == "CiA 401");
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        DcfFormViewModel form = Show(harness);
        form.NodeIdText = "5";

        form.CreateCommand.Execute(null);

        harness.Document.Document.FileInfo.LastEds.Should().BeEmpty("the EDS was never saved");
        harness.Document.GoTo(0x1800, 1);
        ObjectEntryViewModel cobId = harness.Document.SelectedEntry!;
        cobId.ValueField.Text.Should().Be("0x185");
        cobId.DefaultValueField.Other.Should().Be("0x185 · 389");
    }

    [Fact]
    public async Task The_dcf_of_an_eds_with_unsaved_changes_holds_them()
    {
        Harness harness = await Opened();
        harness.Document.GoTo(0x1017, null);
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = "1000";

        DcfFormViewModel form = Show(harness);
        form.IsSourceModified.Should().BeTrue("typed text is applied first");
        form.NodeIdText = "1";
        form.CreateCommand.Execute(null);

        harness.Document.Document.ObjectDictionary.Objects[0x1017].DefaultValue.Should().Be("1000");
        harness.Main.Documents[0].CanUndo.Should().BeTrue("the history of the EDS stays");
    }

    [Fact]
    public async Task Invalid_typed_text_keeps_the_page_closed()
    {
        Harness harness = await Opened();
        harness.Document.GoTo(0x1017, null);
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = "much too much";

        harness.Main.CreateDcfCommand.Execute(null);

        harness.Main.DcfForm.Should().BeNull();
        field.IsEditing.Should().BeTrue();
    }

    [Fact]
    public async Task Saving_the_new_dcf_asks_for_a_place_and_writes_a_dcf()
    {
        string path = Path.Join(_directory, "node17.dcf");
        Harness harness = await Opened(saveTo: path);
        DcfFormViewModel form = Show(harness);
        form.NodeIdText = "17";
        form.CreateCommand.Execute(null);

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedFileName.Should().Be("sample-device.dcf");
        harness.FilePicker.SuggestedFormat.Should().Be(DeviceDescriptionFormat.Dcf);
        harness.Main.IsDocumentNew.Should().BeFalse();
        harness.Main.WindowTitle.Should().Be("node17.dcf – EdsDcf Studio");

        var reopened = new Harness();
        await reopened.Main.OpenFileAsync(path);
        reopened.Document.FormatName.Should().Be("DCF");
        reopened.Document.Document.Commissioning!.NodeId.Should().Be(17);
    }

    [Fact]
    public async Task A_new_dcf_is_not_written_under_another_extension()
    {
        string path = Path.Join(_directory, "node.eds");
        Harness harness = await Opened(saveTo: path);
        DcfFormViewModel form = Show(harness);
        form.NodeIdText = "17";
        form.CreateCommand.Execute(null);

        await harness.Main.SaveCommand.ExecuteAsync(null);

        File.Exists(path).Should().BeFalse();
        harness.Main.IsDocumentNew.Should().BeTrue();
        harness.Main.StatusText.Should().Contain(".dcf");
    }

    [Fact]
    public async Task The_palette_offers_the_command_only_for_an_eds()
    {
        Harness harness = await Opened();

        harness.Main.OpenPaletteCommand.Execute(null);
        harness.Main.Palette.Query = "DCF";

        harness.Main.Palette.Results.Select(i => i.Title).Should().Contain("Create DCF…");
    }

    // The signature of the EDS is that of node-ID 1, or wrong.
    [Theory]
    [InlineData("0x5609", "The signature in 0x13FF was calculated anew: SRDO 1. The signature in 0x13FF does not match the parameters of this node or cannot be calculated; check it: SRDO 3.")]
    [InlineData("0x1234", "The signature in 0x13FF does not match the parameters of this node or cannot be calculated; check it: SRDO 1, SRDO 3.")]
    public async Task What_became_of_the_signatures_is_told(string signature, string expected)
    {
        string path = Path.Join(_directory, "safety.eds");
        string text = (await File.ReadAllTextAsync(Harness.TestFile("safety-encoder.eds"), TestContext.Current.CancellationToken))
            .Replace("DefaultValue=0x00000101", "DefaultValue=0xFF+2*$NODEID", StringComparison.Ordinal)
            .Replace("DefaultValue=0x00000102", "DefaultValue=0x100+2*$NODEID", StringComparison.Ordinal)
            .Replace("DefaultValue=0x5609", $"DefaultValue={signature}", StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        DcfFormViewModel form = Show(harness);
        form.NodeIdText = "3";

        form.CreateCommand.Execute(null);

        harness.Main.StatusText.Should().Contain("created from safety.eds. Save it to keep it.").And.Contain(expected);
    }

    // The third SRDO of the file has a wrong signature, and the first one here none.
    [Theory]
    [InlineData("1", " The signature in 0x13FF does not match the parameters of this node or cannot be calculated; check it: SRDO 3.")]
    [InlineData("0", "")]
    public async Task Nothing_is_told_about_an_SRDO_without_a_signature_or_one_that_is_off(string direction, string expected)
    {
        string path = Path.Join(_directory, "safety.eds");
        string text = (await File.ReadAllTextAsync(Harness.TestFile("safety-encoder.eds"), TestContext.Current.CancellationToken)).Replace("DefaultValue=0x5609", "DefaultValue=", StringComparison.Ordinal);
        int at = text.IndexOf("DefaultValue=", text.IndexOf("[1303sub1]", StringComparison.Ordinal), StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, $"{text[..at]}DefaultValue={direction}{text[text.IndexOf('\n', at)..]}", TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        DcfFormViewModel form = Show(harness);
        form.NodeIdText = "3";

        form.CreateCommand.Execute(null);

        harness.Main.StatusText.Should().Be($"safety.dcf created from safety.eds. Save it to keep it.{expected}");
    }
}

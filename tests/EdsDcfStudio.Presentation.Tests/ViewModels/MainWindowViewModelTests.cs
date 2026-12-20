using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class MainWindowViewModelTests
{
    [Fact]
    public void Without_a_document_the_welcome_state_is_shown()
    {
        var harness = new Harness();

        harness.Main.HasDocument.Should().BeFalse();
        harness.Main.Documents.Should().BeEmpty();
        harness.Main.ShowWelcome.Should().BeTrue();
        harness.Main.StatusText.Should().Be("Ready");
        harness.Main.WindowTitle.Should().Be("EdsDcf Studio");
        harness.Main.ValidateCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Opening_a_file_shows_its_objects_grouped_by_area()
    {
        var harness = new Harness();

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));

        harness.Main.HasDocument.Should().BeTrue();
        harness.Main.WindowTitle.Should().Be("sample-device.eds – EdsDcf Studio");
        harness.Main.StatusText.Should().Be("sample-device.eds · 7 objects");

        harness.Document.Areas.Cast<ObjectAreaViewModel>().Select(a => (a.Area, a.Title, a.Children.Count)).Should().Equal(
            (ObjectArea.Communication, "Communication profile", 4),
            (ObjectArea.Manufacturer, "Manufacturer-specific", 1),
            (ObjectArea.DeviceProfile, "Device profile", 2));

        ObjectEntryViewModel identity = harness.Document.Areas[0].Children.Cast<ObjectEntryViewModel>().Single(e => e.Index == 0x1018);
        identity.Address.Should().Be("0x1018");
        identity.ObjectType.Should().Be("RECORD");
        identity.Children.Cast<ObjectEntryViewModel>().Select(c => c.Address).Should().Equal("0x00", "0x01", "0x02");
    }

    [Fact]
    public async Task The_open_command_opens_the_file_the_user_picked()
    {
        var harness = new Harness(pickedFile: Harness.TestFile("sample-node.dcf"));

        await harness.Main.OpenCommand.ExecuteAsync(null);

        harness.Document.Document.Commissioning!.NodeId.Should().Be(5);
    }

    [Fact]
    public async Task Cancelling_the_file_dialog_changes_nothing()
    {
        var harness = new Harness(pickedFile: null);

        await harness.Main.OpenCommand.ExecuteAsync(null);

        harness.Main.HasDocument.Should().BeFalse();
        harness.Main.StatusText.Should().Be("Ready");
    }

    [Theory]
    [InlineData("heartbeat", new[] { "0x1017" })]
    [InlineData("0x60", new[] { "0x6000", "0x6040" })]
    [InlineData("1018", new[] { "0x1018" })]
    [InlineData("vendor id", new[] { "0x1018" })]
    public async Task Searching_filters_by_name_index_and_sub_object_name(string search, string[] expected)
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));

        harness.Document.SearchText = search;

        harness.Document.Areas.SelectMany(a => a.Children).Cast<ObjectEntryViewModel>().Select(e => e.Address)
            .Should().Equal(expected);
        harness.Document.IsTreeEmpty.Should().BeFalse();
    }

    [Fact]
    public async Task A_search_without_matches_says_so_instead_of_showing_an_empty_tree()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));

        harness.Document.SearchText = "no such object";

        harness.Document.Areas.Should().BeEmpty();
        harness.Document.IsTreeEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task Selecting_an_object_exposes_it_for_the_detail_pane_and_selecting_an_area_does_not()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        ObjectTreeNodeViewModel area = harness.Document.Areas[1];

        harness.Document.SelectedNode = area.Children[0];
        harness.Document.SelectedEntry.Should().BeEquivalentTo(new
        {
            IndexText = "0x2000",
            Name = "Valve Setpoint",
            DataType = "INTEGER16",
            Access = "rww",
            LowLimit = "-1000",
            HighLimit = "1000",
            PdoMapping = true,
        });

        harness.Document.SelectedNode = area;
        harness.Document.SelectedEntry.Should().BeNull();
    }

    [Fact]
    public async Task A_file_that_cannot_be_opened_keeps_the_current_document_and_explains_why()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));

        await harness.Main.OpenFileAsync(Harness.TestFile("notes.txt"));

        harness.Document.Document.FileName.Should().Be("sample-device.eds");
        harness.Main.StatusText.Should().Be("notes.txt is not a supported file type. Open an EDS, DCF, XDD or XDC file.");
        harness.Main.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task Opening_a_file_validates_it_and_summarises_the_result()
    {
        var harness = new Harness();

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));

        harness.Main.ValidateCommand.CanExecute(null).Should().BeTrue();
        harness.Document.IssueSummary.Should().NotBeEmpty();
        harness.Document.Issues.Where(i => i.IsError).Should().BeEmpty();
    }

    [Fact]
    public async Task Switching_the_language_retranslates_what_is_already_on_screen()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");

        harness.Main.StatusText.Should().Be("sample-device.eds · 7 Objekte");
        harness.Document.Areas.Cast<ObjectAreaViewModel>().Select(a => a.Title)
            .Should().Equal("Kommunikationsprofil", "Herstellerspezifisch", "Geräteprofil");
    }
}

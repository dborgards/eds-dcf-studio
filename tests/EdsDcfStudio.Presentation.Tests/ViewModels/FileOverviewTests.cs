using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class FileOverviewTests
{
    private static async Task<Harness> OpenAsync(string file)
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile(file));
        return harness;
    }

    private static string ValueOf(FileSectionViewModel section, string label) => section.Rows.Single(r => r.Label == label).Value;

    [Fact]
    public async Task A_file_shows_the_sections_it_has_and_only_those()
    {
        Harness harness = await OpenAsync("sample-device.eds");

        // [Comments] is there but says Lines=0; there are no modules, tools or unknown sections.

        harness.Document.Sections.Select(s => s.Id).Should().Equal("File", "Device", "DummyUsage");
        harness.Document.Sections.Should().OnlyContain(s => s.Rows.Count > 0);
    }

    [Fact]
    public async Task A_file_with_every_section_shows_a_card_for_each()
    {
        Harness harness = await OpenAsync("sample-sections.eds");

        harness.Document.Sections.Select(s => s.Id).Should().Equal(
            "File", "Device", "DummyUsage", "Comments", "Modules", "Tools", "Unknown:VendorExtras");
        harness.Document.Sections.Select(s => s.Title).Should().Equal(
            "File", "Device details", "Dummy usage", "Comments", "Supported modules", "Tools", "VendorExtras");
    }

    [Fact]
    public async Task The_file_card_shows_what_the_file_says_about_itself()
    {
        Harness harness = await OpenAsync("sample-sections.eds");
        FileSectionViewModel file = harness.Document.Sections[0];

        ValueOf(file, "File name").Should().Be("sample-sections.eds");
        ValueOf(file, "EDS version").Should().Be("4.0");
        ValueOf(file, "Description").Should().Be("Device with optional sections");
        ValueOf(file, "Created by").Should().Be("Test Author");
        ValueOf(file, "Created").Should().Be(FileInfoDate.Display("01-05-2026", "09:15AM", harness.Localizer.Culture)).And.StartWith("1/5/2026");
        ValueOf(file, "Modified by").Should().Be("Test Editor");
        file.Rows.Select(r => r.Label).Should().NotContain("Based on", "the file has no LastEDS");

        // The language decides how a date is written; the file keeps CiA 306's format.
        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");
        harness.Document.Sections[0].Rows.Single(r => r.Label == "Erstellt").Value.Should().Be("05.01.2026 09:15");
    }

    [Fact]
    public async Task The_device_card_shows_numbers_baud_rates_and_capabilities()
    {
        Harness harness = await OpenAsync("sample-sections.eds");
        FileSectionViewModel device = harness.Document.Sections[1];

        ValueOf(device, "Vendor number").Should().Be("0x000001AB");
        ValueOf(device, "Product number").Should().Be("0x00000042");
        device.Rows.Single(r => r.Label == "Supported bit rates").Chips.Should().Equal("10 kbit/s", "250 kbit/s", "1000 kbit/s");
        ValueOf(device, "SimpleBootUpMaster").Should().Be("No");
        ValueOf(device, "SimpleBootUpSlave").Should().Be("Yes");
        ValueOf(device, "Granularity").Should().Be("8");
        ValueOf(device, "NrOfRXPDO").Should().Be("4");
        ValueOf(device, "NrOfTXPDO").Should().Be("2");
        ValueOf(device, "LSS_Supported").Should().Be("Yes");
        device.Rows.Where(r => r.IsKeyword).Select(r => r.Label).Should().Contain(["Granularity", "LSS_Supported"]);
    }

    [Fact]
    public async Task The_optional_sections_show_their_content()
    {
        Harness harness = await OpenAsync("sample-sections.eds");
        FileSectionViewModel Section(string id) => harness.Document.Sections.Single(s => s.Id == id);

        Section("DummyUsage").Rows.Select(r => (r.Label, r.Value)).Should().Equal(("Dummy0001", "0"), ("Dummy0002", "1"));
        Section("Comments").Rows.Select(r => (r.Label, r.Value)).Should().Equal(
            ("Line1", "First comment line"), ("Line2", "Second comment line"));
        Section("Modules").Rows.Single().Value.Should().Be("Digital input module · 1.2 · DIM-8");
        Section("Tools").Rows.Single().Should().Match<FileRowViewModel>(r => r.Label == "Configurator" && r.Value == "configurator.exe /open");
        Section("Unknown:VendorExtras").Rows.Select(r => (r.Label, r.Value)).Should().BeEquivalentTo([("Mode", "fast"), ("Level", "3")]);
        Section("Unknown:VendorExtras").Keyword.Should().Be("VendorExtras");
    }

    [Fact]
    public async Task A_configuration_names_the_file_it_was_made_from()
    {
        Harness harness = await OpenAsync("sample-node.dcf");

        harness.Document.Sections.Select(s => s.Id).Should().Equal("File", "Device", "Commissioning", "DummyUsage");
        ValueOf(harness.Document.Sections[0], "Based on").Should().Be("sample-device.eds");
    }

    [Fact]
    public async Task The_headings_and_labels_follow_the_language_but_keywords_stay()
    {
        Harness harness = await OpenAsync("sample-sections.eds");
        FileSectionViewModel device = harness.Document.Sections[1];

        harness.Localizer.SetLanguage("de");

        harness.Document.Sections[0].Title.Should().Be("Datei");
        device.Title.Should().Be("Gerätedetails");
        device.Rows.Select(r => r.Label).Should().Contain(["Herstellernummer", "Granularity"]);
        ValueOf(device, "SimpleBootUpSlave").Should().Be("Ja");
        harness.Document.Sections.Single(s => s.Id == "Unknown:VendorExtras").Title.Should().Be("VendorExtras");
    }

    [Fact]
    public async Task Saving_a_new_device_updates_the_file_card()
    {
        string directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
        string saveTo = Path.Join(directory, "saved-valve.eds");
        Directory.CreateDirectory(directory);
        var harness = new Harness(saveTo: saveTo);
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        DocumentViewModel created = harness.Main.ActiveDocument!;
        IReadOnlyList<FileSectionViewModel> before = created.Sections;

        await harness.Main.SaveCommand.ExecuteAsync(null);

        created.Sections.Should().NotBeSameAs(before);
        ValueOf(created.Sections.Single(s => s.Id == "File"), "File name").Should().Be("saved-valve.eds");

        Directory.Delete(directory, recursive: true);
    }
}

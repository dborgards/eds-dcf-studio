using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class NewDeviceTests : IDisposable
{
    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public NewDeviceTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void New_shows_the_page_with_the_device_specifications_to_start_from()
    {
        var harness = new Harness();

        harness.Main.NewCommand.Execute(null);

        harness.Main.IsCreating.Should().BeTrue();
        harness.Main.ShowWelcome.Should().BeFalse();
        harness.Main.NewDevice.Templates.Select(t => (t.Specification, t.Title)).Should().Equal(
            ("CiA 301", "Generic device"),
            ("CiA 401", "I/O module"),
            ("CiA 402", "Drive"),
            ("CiA 404", "Measuring device"),
            ("CiA 406", "Encoder"),
            ("CiA 408", "Hydraulic valve"));
        harness.Main.NewDevice.SelectedTemplate.Specification.Should().Be("CiA 301");
    }

    [Fact]
    public void Creating_shows_a_device_with_the_objects_of_the_chosen_specification()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.SelectedTemplate = harness.Main.NewDevice.Templates.Single(t => t.Specification == "CiA 408");
        harness.Main.NewDevice.VendorName = "Example Hydraulics";
        harness.Main.NewDevice.ProductName = "Valve PV-16";

        harness.Main.NewDevice.CreateCommand.Execute(null);

        harness.Main.IsCreating.Should().BeFalse();
        harness.Main.ShowDocument.Should().BeTrue();
        harness.Main.IsDocumentNew.Should().BeTrue();
        harness.Main.WindowTitle.Should().Be("valve-pv-16.eds – EdsDcf Studio");
        harness.Document.Document.DeviceInfo.ProductName.Should().Be("Valve PV-16");
        harness.Document.Areas.SelectMany(a => a.Children).Cast<ObjectEntryViewModel>().Select(e => e.Address)
            .Should().Contain(["0x1000", "0x1018", "0x6040", "0x6300"]);
        harness.Document.Issues.Where(i => i.IsError).Should().BeEmpty();
        harness.Main.StatusText.Should().Be("valve-pv-16.eds created from “Hydraulic valve”. Save it to keep it.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Nothing_is_created_without_a_vendor_name(string vendor)
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        NewDeviceViewModel page = harness.Main.NewDevice;
        page.HasVendorNameError.Should().BeFalse("nothing is refused before Create was asked for");
        page.VendorName = vendor;

        page.CreateCommand.Execute(null);

        harness.Main.IsCreating.Should().BeTrue();
        harness.Main.Documents.Should().BeEmpty();
        page.VendorNameError.Should().Be("Enter the vendor name. CiA 306 requires it in the file.");

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");
        page.VendorNameError.Should().Be("Geben Sie den Herstellernamen ein. CiA 306 verlangt ihn in der Datei.");

        page.VendorName = "Example Hydraulics";
        page.HasVendorNameError.Should().BeFalse();
        page.VendorName = string.Empty;
        page.HasVendorNameError.Should().BeTrue("the message follows what is typed once it was shown");

        page.VendorName = "Example Hydraulics";
        page.CreateCommand.Execute(null);
        harness.Main.Documents.Should().ContainSingle();
    }

    [Fact]
    public void Opening_the_page_again_starts_without_a_message()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.CreateCommand.Execute(null);
        harness.Main.NewDevice.CancelCommand.Execute(null);

        harness.Main.NewCommand.Execute(null);

        harness.Main.NewDevice.HasVendorNameError.Should().BeFalse();
        harness.Main.NewDevice.VendorName = " ";
        harness.Main.NewDevice.HasVendorNameError.Should().BeFalse();
    }

    [Theory]
    [InlineData("CiA 301")]
    [InlineData("CiA 401")]
    [InlineData("CiA 402")]
    [InlineData("CiA 404")]
    [InlineData("CiA 406")]
    [InlineData("CiA 408")]
    public void A_device_with_only_the_required_field_filled_in_has_no_errors(string specification)
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.SelectedTemplate = harness.Main.NewDevice.Templates.Single(t => t.Specification == specification);
        harness.Main.NewDevice.VendorName = "Example Hydraulics";

        harness.Main.NewDevice.CreateCommand.Execute(null);

        harness.Document.Issues.Where(i => i.IsError).Should().BeEmpty();
    }

    [Theory]
    [InlineData("CiA 301")]
    [InlineData("CiA 401")]
    [InlineData("CiA 402")]
    [InlineData("CiA 404")]
    [InlineData("CiA 406")]
    [InlineData("CiA 408")]
    public void An_order_code_takes_away_the_finding_about_it(string specification)
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        NewDeviceViewModel page = harness.Main.NewDevice;
        page.SelectedTemplate = page.Templates.Single(t => t.Specification == specification);
        page.VendorName = "Test Vendor";
        page.ProductName = "Valve PV-16";
        page.CreateCommand.Execute(null);
        harness.Document.Issues.Should().ContainSingle(i => i.Message.Contains("OrderCode", StringComparison.Ordinal), "the field is optional");

        harness.Main.NewCommand.Execute(null);
        page.SelectedTemplate = page.Templates.Single(t => t.Specification == specification);
        page.ProductName = "Valve PV-16";
        page.OrderCode = "  PV-16-24  ";
        page.CreateCommand.Execute(null);

        harness.Document.Document.DeviceInfo.OrderCode.Should().Be("PV-16-24");
        harness.Document.Issues.Should().NotContain(i => i.Message.Contains("OrderCode", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cancelling_returns_to_what_was_shown_before()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        harness.Main.NewCommand.Execute(null);
        harness.Main.ShowDocument.Should().BeFalse();

        harness.Main.NewDevice.CancelCommand.Execute(null);

        harness.Main.ShowDocument.Should().BeTrue();
        harness.Document.Document.FileName.Should().Be("sample-device.eds");
    }

    [Fact]
    public void The_form_keeps_the_vendor_but_not_the_product_for_the_next_device()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Example Hydraulics";
        harness.Main.NewDevice.ProductName = "Valve PV-16";
        harness.Main.NewDevice.OrderCode = "PV-16-24";
        harness.Main.NewDevice.CreateCommand.Execute(null);

        harness.Main.NewCommand.Execute(null);

        harness.Main.NewDevice.VendorName.Should().Be("Example Hydraulics");
        harness.Main.NewDevice.ProductName.Should().BeEmpty();
        harness.Main.NewDevice.OrderCode.Should().BeEmpty();
    }

    [Fact]
    public async Task Only_a_new_document_can_be_saved()
    {
        var harness = new Harness();
        harness.Main.SaveCommand.CanExecute(null).Should().BeFalse("there is nothing to save");

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        harness.Main.SaveCommand.CanExecute(null).Should().BeFalse("writing existing files comes with milestone M3");

        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        harness.Main.SaveCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task Saving_a_new_device_writes_the_file_and_keeps_the_view_as_it_is()
    {
        string path = Path.Join(_directory, "valve.eds");
        var harness = new Harness(saveTo: path);
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.ProductName = "Valve PV-16";
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.OrderCode = "PV-16-24";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        harness.Document.SelectedNode = harness.Document.Areas[0].Children[0];

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedFileName.Should().Be("valve-pv-16.eds");
        File.ReadAllLines(path).Should().Contain("OrderCode=PV-16-24");
        harness.Main.IsDocumentNew.Should().BeFalse();
        harness.Main.SaveCommand.CanExecute(null).Should().BeFalse();
        harness.Main.WindowTitle.Should().Be("valve.eds – EdsDcf Studio");
        harness.Main.StatusText.Should().Be("Saved valve.eds");
        harness.Document.SelectedEntry.Should().NotBeNull("saving must not disturb the selection");
    }

    [Fact]
    public async Task A_failed_save_keeps_the_new_device_and_explains_why()
    {
        var harness = new Harness(saveTo: Path.Join(_directory, "missing-folder", "valve.eds"));
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Main.IsDocumentNew.Should().BeTrue();
        harness.Main.StatusText.Should().StartWith("valve.eds could not be saved:");
    }

    [Fact]
    public void Template_names_follow_the_language()
    {
        var harness = new Harness();

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");

        harness.Main.NewDevice.Templates.Select(t => t.Title).Should()
            .Equal("Generisches Gerät", "E/A-Modul", "Antrieb", "Messgerät", "Drehgeber", "Hydraulikventil");
        harness.Main.NewDevice.Templates.Select(t => t.Specification).Should()
            .Equal(["CiA 301", "CiA 401", "CiA 402", "CiA 404", "CiA 406", "CiA 408"], "specification numbers are not translated");
    }
}

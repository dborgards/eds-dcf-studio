using EdsDcfNet.Models;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Vendors;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class NewDeviceTests : IDisposable
{
    // An entry of CiA's list with one holder.
    private const uint HolderId = 0x2;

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
            ("CiA 401", "I/O module, analogue"),
            ("CiA 402", "Drive"),
            ("CiA 402", "Drive, velocity"),
            ("CiA 402", "Drive, torque"),
            ("CiA 404", "Measuring device"),
            ("CiA 406", "Encoder"),
            ("CiA 408", "Hydraulic valve"),
            ("CiA 408", "Hydraulic valve, pressure"));
        harness.Main.NewDevice.SelectedTemplate.Specification.Should().Be("CiA 301");
    }

    [Fact]
    public void Creating_shows_a_device_with_the_objects_of_the_chosen_specification()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.SelectedTemplate = harness.Main.NewDevice.Templates.First(t => t.Specification == "CiA 408");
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
        page.VendorNameError.Should().Be("Gib den Herstellernamen ein. CiA 306 verlangt ihn in der Datei.");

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
    [InlineData("Generic device")]
    [InlineData("I/O module")]
    [InlineData("I/O module, analogue")]
    [InlineData("Drive")]
    [InlineData("Drive, velocity")]
    [InlineData("Drive, torque")]
    [InlineData("Measuring device")]
    [InlineData("Encoder")]
    [InlineData("Hydraulic valve")]
    [InlineData("Hydraulic valve, pressure")]
    public void A_device_with_only_the_required_field_filled_in_has_no_errors(string title)
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.SelectedTemplate = harness.Main.NewDevice.Templates.Single(t => t.Title == title);
        harness.Main.NewDevice.VendorName = "Example Hydraulics";

        harness.Main.NewDevice.CreateCommand.Execute(null);

        harness.Document.Issues.Where(i => i.IsError).Should().BeEmpty();
    }

    [Theory]
    [InlineData("Generic device")]
    [InlineData("I/O module")]
    [InlineData("I/O module, analogue")]
    [InlineData("Drive")]
    [InlineData("Drive, velocity")]
    [InlineData("Drive, torque")]
    [InlineData("Measuring device")]
    [InlineData("Encoder")]
    [InlineData("Hydraulic valve")]
    [InlineData("Hydraulic valve, pressure")]
    public void An_order_code_takes_away_the_finding_about_it(string title)
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        NewDeviceViewModel page = harness.Main.NewDevice;
        page.SelectedTemplate = page.Templates.Single(t => t.Title == title);
        page.VendorName = "Test Vendor";
        page.ProductName = "Valve PV-16";
        page.CreateCommand.Execute(null);
        harness.Document.Issues.Should().ContainSingle(i => i.Message.Contains("OrderCode", StringComparison.Ordinal), "the field is optional");

        harness.Main.NewCommand.Execute(null);
        page.SelectedTemplate = page.Templates.Single(t => t.Title == title);
        page.ProductName = "Valve PV-16";
        page.OrderCode = "  PV-16-24  ";
        page.CreateCommand.Execute(null);

        harness.Document.Document.DeviceInfo.OrderCode.Should().Be("PV-16-24");
        harness.Document.Issues.Should().NotContain(i => i.Message.Contains("OrderCode", StringComparison.Ordinal));
    }

    [Fact]
    public void Numbers_bit_rates_and_PDOs_of_the_form_are_in_the_new_device()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        NewDeviceViewModel page = harness.Main.NewDevice;
        page.VendorName = "Test Vendor";
        page.VendorNumberText = "0xFFFFFFF0";
        page.ProductNumberText = "4711";
        page.RevisionNumberText = " 0x00010002 ";
        page.BitRates.Where(r => r.BitRate is 125 or 250).ToList().ForEach(r => r.IsSelected = false);
        page.RxPdosText = "2";
        page.TxPdosText = "3";

        page.CreateCommand.Execute(null);

        DeviceInfo info = harness.Document.Document.DeviceInfo;
        (info.VendorNumber, info.ProductNumber, info.RevisionNumber).Should().Be((0xFFFFFFF0, 4711u, 0x10002u));
        info.SupportedBaudRates.BaudRate125.Should().BeFalse();
        info.SupportedBaudRates.BaudRate500.Should().BeTrue();
        (info.NrOfRxPdo, info.NrOfTxPdo).Should().Be(((ushort)2, (ushort)3));
        harness.Document.Areas.SelectMany(a => a.Children).Cast<ObjectEntryViewModel>().Select(e => e.Address)
            .Should().Contain(["0x1401", "0x1601", "0x1802", "0x1A02"]);
        harness.Document.Issues.Where(i => i.IsError).Should().BeEmpty();
    }

    [Fact]
    public void The_form_takes_what_the_specification_has_and_keeps_what_the_user_chose()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        NewDeviceViewModel page = harness.Main.NewDevice;
        Rates().Should().Equal(125, 250, 500, 1000);
        (page.RxPdosText, page.TxPdosText).Should().Be(("0", "0"));

        page.SelectedTemplate = page.Templates.First(t => t.Specification == "CiA 402");
        Rates().Should().Equal(250);
        (page.RxPdosText, page.TxPdosText).Should().Be(("1", "1"));

        page.TxPdosText = "4";
        page.BitRates.Single(r => r.BitRate == 1000).IsSelected = true;
        page.SelectedTemplate = page.Templates.First(t => t.Specification == "CiA 408");
        Rates().Should().Equal(250, 1000);
        (page.RxPdosText, page.TxPdosText).Should().Be(("0", "4"), "only the number that was typed stays");

        harness.Main.NewCommand.Execute(null);
        Rates().Should().Equal(125, 250, 500, 1000);
        (page.RxPdosText, page.TxPdosText).Should().Be(("0", "0"));

        IEnumerable<ushort> Rates() => page.BitRates.Where(r => r.IsSelected).Select(r => r.BitRate);
    }

    [Fact]
    public void What_cannot_be_written_is_refused_at_its_field()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        NewDeviceViewModel page = harness.Main.NewDevice;
        page.SelectedTemplate = page.Templates.First(t => t.Specification == "CiA 402");
        page.VendorName = "Test Vendor";
        page.VendorNumberText = "0x1FFFFFFFF";
        page.ProductNumberText = "PV-16";
        page.RevisionNumberText = "-1";
        page.BitRates.ToList().ForEach(r => r.IsSelected = false);
        page.RxPdosText = "0";
        page.TxPdosText = "513";
        page.HasVendorNumberError.Should().BeFalse("nothing is refused before Create was asked for");

        page.CreateCommand.Execute(null);

        harness.Main.Documents.Should().BeEmpty();
        (page.HasVendorNumberError, page.HasProductNumberError, page.HasRevisionNumberError).Should().Be((true, true, true));
        page.BitRatesError.Should().Be("Choose at least one bit rate.");
        page.RxPdosError.Should().Be("Enter a whole number from 1 to 512.", "the specification comes with one RPDO");
        page.TxPdosError.Should().Be("Enter a whole number from 1 to 512.");

        page.VendorNumberText = page.ProductNumberText = page.RevisionNumberText = string.Empty;
        page.BitRates[0].IsSelected = true;
        page.RxPdosText = page.TxPdosText = "1";
        page.CreateCommand.Execute(null);
        harness.Main.Documents.Should().ContainSingle();
    }

    [Fact]
    public void The_vendor_number_names_its_holder_and_fills_in_an_empty_vendor_name()
    {
        VendorEntry holder = VendorDirectory.Bundled.Find(HolderId).Should().ContainSingle().Subject;
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        NewDeviceViewModel page = harness.Main.NewDevice;

        page.VendorNumberText = $"0x{HolderId:X}";
        page.VendorName.Should().Be(holder.Company);
        page.VendorHolder.Should().Be($"Registered to {holder.Company}");

        page.VendorName = "Example Hydraulics";
        page.VendorHolder.Should().Be($"Registered to {holder.Company}, not to the vendor name entered");
        page.VendorNumberText = "0xFFFFFFF0";
        page.HasVendorHolder.Should().BeFalse("nobody holds it");
        page.VendorName.Should().Be("Example Hydraulics", "a name that was typed stays");

        page.VendorName = string.Empty;
        page.VendorNumberText = $"0x{HolderId:X}";
        page.VendorNumberText = string.Empty;
        page.VendorName.Should().BeEmpty("the name came from the number");
    }

    [Fact]
    public async Task The_EDS_in_front_can_be_the_starting_point_of_its_successor()
    {
        var harness = new Harness();
        harness.Main.NewFromDeviceCommand.CanExecute(null).Should().BeFalse("nothing is open");
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        harness.Main.NewFromDeviceCommand.CanExecute(null).Should().BeFalse("a DCF is one node, not a device type");
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        DeviceInfo source = harness.Document.Document.DeviceInfo;
        int objects = harness.Document.ObjectCount;

        harness.Main.NewFromDeviceCommand.Execute(null);

        NewDeviceViewModel page = harness.Main.NewDevice;
        harness.Main.IsCreating.Should().BeTrue();
        (page.SelectedTemplate.Specification, page.SelectedTemplate.Text).Should().Be(("EDS", "sample-device.eds"));
        page.Templates.Should().HaveCount(DeviceTemplates.All.Count + 1);
        page.SourceHint.Should().Contain("sample-device.eds");
        (page.VendorName, page.ProductName, page.OrderCode).Should().Be((source.VendorName, source.ProductName, source.OrderCode));
        page.VendorNumberText.Should().Be($"0x{source.VendorNumber:X8}");

        page.ProductName = "Successor";
        page.RevisionNumberText = "0x00020000";
        page.CreateCommand.Execute(null);

        harness.Main.Documents.Should().HaveCount(3);
        harness.Document.Title.Should().Be("successor.eds");
        harness.Document.ObjectCount.Should().Be(objects);
        harness.Document.Document.DeviceInfo.RevisionNumber.Should().Be(0x20000);
        harness.Document.Document.DeviceInfo.ProductNumber.Should().Be(source.ProductNumber);
        harness.Main.StatusText.Should().Be("successor.eds created from “sample-device.eds”. Save it to keep it.");
    }

    [Fact]
    public async Task Another_starting_point_takes_away_what_the_existing_device_filled_in()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        harness.Main.NewFromDeviceCommand.Execute(null);
        NewDeviceViewModel page = harness.Main.NewDevice;
        string vendor = page.VendorName;
        page.OrderCode = "TYPED-1";

        page.SelectedTemplate = page.Templates[0];

        (page.VendorName, page.ProductName, page.ProductNumberText).Should().Be((vendor, string.Empty, string.Empty));
        page.OrderCode.Should().Be("TYPED-1");
        page.HasSourceHint.Should().BeFalse();

        harness.Main.NewCommand.Execute(null);
        page.Templates.Should().HaveCount(DeviceTemplates.All.Count, "the page starts afresh");
    }

    [Fact]
    public async Task The_vendor_kept_from_the_last_device_gives_way_to_that_of_the_file()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        DeviceInfo source = harness.Document.Document.DeviceInfo;
        NewDeviceViewModel page = harness.Main.NewDevice;
        harness.Main.NewCommand.Execute(null);
        (page.VendorName, page.VendorNumberText) = ("Last Vendor", "0x12345678");

        harness.Main.NewFromDeviceCommand.Execute(null);
        harness.Main.IsCreating = false;
        harness.Main.NewFromDeviceCommand.Execute(null);

        (page.VendorName, page.VendorNumberText).Should().Be((source.VendorName, $"0x{source.VendorNumber:X8}"));
    }

    [Fact]
    public async Task The_vendor_name_of_the_file_is_no_suggestion_of_the_list()
    {
        string holder = VendorDirectory.Bundled.Find(HolderId).Should().ContainSingle().Subject.Company;
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        (harness.Document.Document.DeviceInfo.VendorName, harness.Document.Document.DeviceInfo.VendorNumber) = (holder, 0xFFFFFFF0);
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorNumberText = $"0x{HolderId:X}";
        harness.Main.NewDevice.VendorName.Should().Be(holder, "the list suggested it");
        harness.Main.IsCreating = false;

        harness.Main.NewFromDeviceCommand.Execute(null);

        (harness.Main.NewDevice.VendorName, harness.Main.NewDevice.VendorNumberText).Should().Be((holder, "0xFFFFFFF0"));
    }

    [Fact]
    public async Task A_vendor_typed_for_this_device_stays_when_a_file_is_chosen()
    {
        var harness = new Harness(pickedFile: Harness.TestFile("sample-device.eds"));
        harness.Main.NewCommand.Execute(null);
        NewDeviceViewModel page = harness.Main.NewDevice;
        (page.VendorName, page.VendorNumberText) = ("Typed Vendor", "0x12345678");

        await page.ChooseSourceCommand.ExecuteAsync(null);

        (page.VendorName, page.VendorNumberText).Should().Be(("Typed Vendor", "0x12345678"));
        page.HasSourceHint.Should().BeTrue();
    }

    [Fact]
    public async Task An_EDS_that_cannot_be_written_is_refused_with_that_reason()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        harness.Document.Document.DataSheet!.ObjectDictionary.Objects[0x1017].ParameterName = "a\u0001b";

        harness.Main.NewFromDeviceCommand.Execute(null);

        harness.Main.NewDevice.SourceError.Should().StartWith("sample-device.eds could not be saved:").And.Contain("U+0001");
        harness.Main.NewDevice.Templates.Should().HaveCount(DeviceTemplates.All.Count);
    }

    [Fact]
    public async Task A_file_can_be_chosen_as_the_starting_point_on_the_page()
    {
        var harness = new Harness(pickedFile: Harness.TestFile("sample-node.dcf"));
        harness.Main.NewCommand.Execute(null);
        NewDeviceViewModel page = harness.Main.NewDevice;

        await page.ChooseSourceCommand.ExecuteAsync(null);
        page.SourceError.Should().StartWith("sample-node.dcf is not an EDS.");
        harness.FilePicker.OpenPath = Harness.TestFile("no-such-file.eds");
        await page.ChooseSourceCommand.ExecuteAsync(null);
        page.SourceError.Should().StartWith("no-such-file.eds could not be read:");
        page.SelectedTemplate.Should().BeSameAs(page.Templates[0]);

        harness.FilePicker.OpenPath = Harness.TestFile("sample-device.eds");
        await page.ChooseSourceCommand.ExecuteAsync(null);
        await page.ChooseSourceCommand.ExecuteAsync(null);

        page.HasSourceError.Should().BeFalse();
        page.Templates.Should().HaveCount(DeviceTemplates.All.Count + 1, "one existing device replaces the other");
        page.SelectedTemplate.Should().BeSameAs(page.Templates[^1]);
        harness.Main.Documents.Should().BeEmpty("the file itself is not opened");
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
            .Equal("Generisches Gerät", "E/A-Modul", "E/A-Modul, analog", "Antrieb", "Antrieb, Geschwindigkeit", "Antrieb, Drehmoment",
                "Messgerät", "Drehgeber", "Hydraulikventil", "Hydraulikventil, Druck");
        harness.Main.NewDevice.Templates.Select(t => t.Specification).Should()
            .Equal(["CiA 301", "CiA 401", "CiA 401", "CiA 402", "CiA 402", "CiA 402", "CiA 404", "CiA 406", "CiA 408", "CiA 408"], "specification numbers are not translated");
    }
}

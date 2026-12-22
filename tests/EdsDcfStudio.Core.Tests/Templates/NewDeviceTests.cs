using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Templates;

public sealed class NewDeviceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 15, 4, 0, TimeSpan.Zero);

    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
    private readonly DeviceDocumentService _service = new(new FixedTime(Now));

    public NewDeviceTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    public static TheoryData<string> TemplateIds => [.. DeviceTemplates.All.Select(t => t.Id)];

    [Fact]
    public void The_application_offers_a_generic_device_and_five_device_profiles()
        => DeviceTemplates.All.Select(t => (t.Id, t.DeviceProfile)).Should().Equal(
            ("cia301", null), ("cia401", 401), ("cia402", 402), ("cia404", 404), ("cia406", 406), ("cia408", 408));

    [Theory]
    [MemberData(nameof(TemplateIds))]
    public void Every_template_yields_a_device_without_validation_errors(string id)
    {
        DeviceDocument document = Create(id);

        _service.Validate(document).Where(i => i.Severity == ValidationSeverity.Error).Should().BeEmpty();
        document.ObjectDictionary.Objects.Keys.Should().Contain([0x1000, 0x1001, 0x1018], "these are mandatory for every CANopen device");
    }

    [Theory]
    [MemberData(nameof(TemplateIds))]
    public void The_vendor_name_is_all_a_template_needs_to_be_free_of_errors(string id)
    {
        DeviceDocument document = _service.CreateFromTemplate(
            DeviceTemplates.All.Single(t => t.Id == id), new NewDeviceOptions("Test Vendor", string.Empty));

        _service.Validate(document).Where(i => i.Severity == ValidationSeverity.Error).Should().BeEmpty();
        document.DeviceInfo.ProductName.Should().Be(NewDeviceOptions.DefaultProductName);
    }

    [Theory]
    [InlineData("cia301", 0u)]
    [InlineData("cia401", 401u)]
    [InlineData("cia402", 402u)]
    [InlineData("cia404", 404u)]
    [InlineData("cia406", 406u)]
    [InlineData("cia408", 408u)]
    public void A_profile_template_declares_its_profile_in_the_device_type(string id, uint expectedProfile)
    {
        string deviceType = Create(id).ObjectDictionary.Objects[0x1000].DefaultValue!;

        uint value = Convert.ToUInt32(deviceType, 16);
        (value & 0xFFFF).Should().Be(expectedProfile, "the low word of object 1000h is the device profile number");
    }

    [Fact]
    public void A_new_device_carries_the_given_identity_and_fresh_file_information()
    {
        DeviceDocument document = _service.CreateFromTemplate(
            DeviceTemplates.All.Single(t => t.Id == "cia408"),
            new NewDeviceOptions("  Example Hydraulics  ", "Proportional Valve PV-16", "  PV-16-24  "));

        document.IsNew.Should().BeTrue();
        document.FilePath.Should().BeNull();
        document.FileName.Should().Be("proportional-valve-pv-16.eds");
        document.DeviceInfo.VendorName.Should().Be("Example Hydraulics");
        document.DeviceInfo.ProductName.Should().Be("Proportional Valve PV-16");
        document.DeviceInfo.OrderCode.Should().Be("PV-16-24");
        document.FileInfo.Should().BeEquivalentTo(new
        {
            FileName = "proportional-valve-pv-16.eds",
            FileVersion = (byte)1,
            FileRevision = (byte)0,
            CreatedBy = "EdsDcf Studio",
            CreationDate = "12-20-2026",
            CreationTime = "03:04PM",
            ModifiedBy = "EdsDcf Studio",
            ModificationDate = "12-20-2026",
        });
    }

    [Theory]
    [InlineData("Sample Valve Controller", "sample-valve-controller.eds")]
    [InlineData("  I/O  Module (8 DI) ", "i-o-module-8-di.eds")]
    [InlineData("Ventil – 16 Größe", "ventil-16-gr-e.eds")]
    [InlineData("日本語", "device.eds")]
    public void The_suggested_file_name_is_a_safe_slug_of_the_product_name(string productName, string expected)
        => DeviceDocumentService.SuggestFileName(productName).Should().Be(expected);

    [Theory]
    [InlineData("valve.eds", DeviceDescriptionFormat.Eds)]
    [InlineData("valve.xdd", DeviceDescriptionFormat.Xdd)]
    public async Task A_new_device_can_be_saved_and_opens_again_unchanged(string fileName, DeviceDescriptionFormat format)
    {
        DeviceDocument created = _service.CreateFromTemplate(
            DeviceTemplates.All.Single(t => t.Id == "cia408"), new NewDeviceOptions("Test Vendor", "Test Device", "TD-1"));
        string path = Path.Join(_directory, fileName);

        DeviceDocument saved = await _service.SaveAsync(created, path, TestContext.Current.CancellationToken);
        DeviceDocument reopened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

        saved.IsNew.Should().BeFalse();
        saved.FilePath.Should().Be(path);
        saved.Format.Should().Be(format);
        reopened.DeviceInfo.ProductName.Should().Be("Test Device");
        reopened.DeviceInfo.OrderCode.Should().Be("TD-1");
        reopened.ObjectDictionary.Objects.Keys.Should().BeEquivalentTo(created.ObjectDictionary.Objects.Keys);
        reopened.ObjectDictionary.Objects[0x6300].SubObjects.Should().HaveCount(2);
        _service.Validate(reopened).Where(i => i.Severity == ValidationSeverity.Error).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(TemplateIds))]
    public async Task Every_new_device_saved_as_EDS_opens_again_with_its_objects_and_profile(string id)
    {
        DeviceDocument created = Create(id);

        DeviceDocument saved = await _service.SaveAsync(created, Path.Join(_directory, "device.eds"), TestContext.Current.CancellationToken);
        DeviceDocument reopened = await _service.OpenAsync(saved.FilePath!, TestContext.Current.CancellationToken);

        reopened.ObjectDictionary.Objects.Keys.Should().BeEquivalentTo(created.ObjectDictionary.Objects.Keys);
        DeviceProfiles.GetDeviceProfile(reopened).Should().Be(DeviceProfiles.GetDeviceProfile(created));
        _service.Validate(reopened).Where(i => i.Severity == ValidationSeverity.Error).Should().BeEmpty();
    }

    [Fact]
    public async Task A_new_device_cannot_be_saved_as_a_configuration()
    {
        Func<Task> save = () => _service.SaveAsync(Create("cia301"), Path.Join(_directory, "node.dcf"), TestContext.Current.CancellationToken);

        (await save.Should().ThrowAsync<DeviceDocumentException>())
            .Which.Error.Should().Be(DeviceDocumentError.UnsupportedFormat);
    }

    [Fact]
    public async Task A_location_that_cannot_be_written_is_reported_as_such()
    {
        string path = Path.Join(_directory, "no-such-folder", "valve.eds");

        Func<Task> save = () => _service.SaveAsync(Create("cia301"), path, TestContext.Current.CancellationToken);

        (await save.Should().ThrowAsync<DeviceDocumentException>())
            .Which.Error.Should().Be(DeviceDocumentError.Unwritable);
    }

    [Fact]
    public async Task A_document_that_was_read_from_a_file_is_saved_to_another_path_of_its_format()
    {
        DeviceDocument opened = await _service.OpenAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken);

        DeviceDocument saved = await _service.SaveAsync(opened, Path.Join(_directory, "copy.eds"), TestContext.Current.CancellationToken);

        saved.FileName.Should().Be("copy.eds", "see SaveOpenedDocumentTests for what the file holds");
        File.Exists(Path.Join(_directory, "copy.eds")).Should().BeTrue();
    }

    private DeviceDocument Create(string id)
        => _service.CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == id), new NewDeviceOptions("Test Vendor", "Test Device"));

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}

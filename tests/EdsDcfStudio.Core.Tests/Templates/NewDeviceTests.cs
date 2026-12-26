using EdsDcfNet.Models;
using EdsDcfNet.PdoTesting;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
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
    public void The_application_offers_a_generic_device_and_five_device_profiles_with_variants()
        => DeviceTemplates.All.Select(t => (t.Id, t.DeviceProfile)).Should().Equal(
            ("cia301", null), ("cia401", 401), ("cia401-analogue", 401), ("cia402", 402), ("cia402-velocity", 402), ("cia402-torque", 402),
            ("cia404", 404), ("cia406", 406), ("cia408", 408), ("cia408-pressure", 408));

    // What makes a variant one: the capability it declares and the object that belongs to it.
    [Theory]
    [InlineData("cia401-analogue", 0x1000, "0x000F0191", 0x6401)]
    [InlineData("cia402-velocity", 0x6502, "4", 0x60FF)]
    [InlineData("cia402-torque", 0x6502, "8", 0x6071)]
    [InlineData("cia408-pressure", 0x6043, "3", 0x6380)]
    public void A_variant_declares_what_it_is_for(string id, int index, string value, int setpoint)
    {
        ObjectDictionary dictionary = Create(id).ObjectDictionary;

        dictionary.Objects[(ushort)index].DefaultValue.Should().Be(value);
        dictionary.Objects.Should().ContainKey((ushort)setpoint);
    }

    [Theory]
    [InlineData("cia408", 0x6300)]
    [InlineData("cia408-pressure", 0x6380)]
    public void A_valve_gets_its_setpoint_and_gives_its_status_by_PDO(string id, int setpoint)
    {
        IReadOnlyList<Pdo> pdos = PdoReader.Read(Create(id));

        pdos.Select(p => (p.Direction, p.State)).Should().Equal(
            (PdoDirection.Receive, PdoMappingState.Mapped), (PdoDirection.Transmit, PdoMappingState.Mapped));
        pdos[0].Entries.Select(e => e.Raw).Should().Equal("0x60400010", $"0x{setpoint:X4}0110");
        pdos[1].Entries.Select(e => e.Raw).Should().Equal("0x60410010");
    }

    [Theory]
    [InlineData("cia402")]
    [InlineData("cia402-velocity")]
    [InlineData("cia402-torque")]
    public void A_drive_has_the_access_types_of_the_profile(string id)
    {
        ObjectDictionary dictionary = Create(id).ObjectDictionary;

        dictionary.Objects[0x6040].AccessType.Should().Be(AccessType.ReadWrite);
        dictionary.Objects[0x6502].AccessType.Should().Be(AccessType.ReadOnly);
        dictionary.Objects[0x1400].SubObjects[0].AccessType.Should().Be(AccessType.Constant);
        dictionary.Objects[0x1800].SubObjects[0].AccessType.Should().Be(AccessType.Constant);
    }

    [Theory]
    [InlineData("cia401", 0x6000, 0x6002)]
    [InlineData("cia401-analogue", 0x6000, 0x6200, 0x6401, 0x6411)]
    public void The_number_of_channel_groups_is_a_constant(string id, params int[] arrays)
    {
        ObjectDictionary dictionary = Create(id).ObjectDictionary;

        arrays.Select(i => dictionary.Objects[(ushort)i].SubObjects[0].AccessType).Should().OnlyContain(a => a == AccessType.Constant);
    }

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

    // The mandatory application objects of the device each template claims to be, as the profiles
    // list them: CiA 404 for one analogue input channel with its default TPDO, CiA 406 (annex A)
    // for a class C2 rotary encoder, with the alarms and warnings it says it supports.
    [Theory]
    [InlineData("cia404", new[] { 0x1800, 0x1A00, 0x6131, 0x6132, 0x6150, 0x9130 })]
    [InlineData("cia406", new[]
    {
        0x1010, 0x1800, 0x1801, 0x1A00, 0x1A01,
        0x6000, 0x6001, 0x6002, 0x6003, 0x6004, 0x6200,
        0x6500, 0x6501, 0x6502, 0x6503, 0x6504, 0x6505, 0x6506, 0x6507, 0x6508, 0x6509, 0x650A, 0x650B,
    })]
    public void A_profile_template_has_the_mandatory_objects_of_the_device_it_claims_to_be(string id, int[] mandatory)
        => Create(id).ObjectDictionary.Objects.Keys.Should().Contain(mandatory.Select(i => (ushort)i));

    [Fact]
    public void The_encoder_supports_an_alarm_and_a_warning_and_ties_the_cyclic_timer_to_the_event_timer()
    {
        var objects = Create("cia406").ObjectDictionary.Objects;

        Convert.ToUInt32(objects[0x6504].DefaultValue, 16).Should().NotBe(0u);
        Convert.ToUInt32(objects[0x6506].DefaultValue, 16).Should().NotBe(0u);
        objects[0x6200].DefaultValue.Should().Be(objects[0x1800].SubObjects[5].DefaultValue);
        objects[0x1018].SubObjects.Should().ContainKey(4, "object 650Bh is hard-wired to the serial number of the identity");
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

    [Theory]
    [MemberData(nameof(TemplateIds))]
    public async Task Identity_bit_rates_and_PDOs_reach_every_place_of_the_file(string id)
    {
        DeviceTemplate template = DeviceTemplates.All.Single(t => t.Id == id);
        DeviceDocument created = _service.CreateFromTemplate(template, new NewDeviceOptions("Test Vendor", "Test Device", "TD-1")
        {
            VendorNumber = 0x000002E1,
            ProductNumber = 4711,
            RevisionNumber = 0x00010002,
            BitRates = [125, 1000],
            RxPdos = 6,
            TxPdos = 5,
        });

        DeviceDocument saved = await _service.SaveAsync(created, Path.Join(_directory, "device.eds"), TestContext.Current.CancellationToken);
        DeviceDocument reopened = await _service.OpenAsync(saved.FilePath!, TestContext.Current.CancellationToken);

        reopened.DeviceInfo.VendorNumber.Should().Be(0x2E1);
        reopened.DeviceInfo.ProductNumber.Should().Be(4711);
        reopened.DeviceInfo.RevisionNumber.Should().Be(0x10002);
        CanOpenObject identity = reopened.ObjectDictionary.Objects[0x1018];
        new byte[] { 1, 2, 3 }.Select(s => identity.SubObjects[s].DefaultValue).Should().Equal("0x000002E1", "0x00001267", "0x00010002");
        DcfFromEds.SupportedBitRates(reopened.DeviceInfo.SupportedBaudRates).Should().Equal(125, 1000);
        reopened.DeviceInfo.NrOfRxPdo.Should().Be(6);
        reopened.DeviceInfo.NrOfTxPdo.Should().Be(5);
        IReadOnlyList<Pdo> pdos = PdoReader.Read(reopened);
        pdos.Where(p => p.Direction == PdoDirection.Receive).Select(p => p.Number).Should().Equal(1, 2, 3, 4, 5, 6);
        pdos.Where(p => p.Direction == PdoDirection.Transmit).Select(p => p.Number).Should().Equal(1, 2, 3, 4, 5);
        reopened.ObjectDictionary.OptionalObjects.Should().BeInAscendingOrder();
        _service.Validate(reopened).Should().BeEmpty();
        _service.ValidateSource(reopened, reopened.SourceText!, SourceValidationOptions.All)
            .Where(i => i.Severity == IniValidationSeverity.Error).Should().BeEmpty();
    }

    [Fact]
    public async Task An_existing_device_as_it_is_now_becomes_the_starting_point_of_a_new_one()
    {
        DeviceDocument source = await _service.OpenAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken);
        source.ObjectDictionary.Objects[0x1001].ParameterName = "Changed, not saved";
        DeviceTemplate template = DeviceTemplate.FromDataSheet(source, _service.GetPendingText(source).Text!);
        source.ObjectDictionary.Objects[0x1001].ParameterName = "Changed later";
        uint revision = source.DeviceInfo.RevisionNumber;

        DeviceDocument created = _service.CreateFromTemplate(
            template, new NewDeviceOptions("Test Vendor", "Successor") { RevisionNumber = revision + 1, RxPdos = source.DeviceInfo.NrOfRxPdo + 1 });

        created.IsNew.Should().BeTrue();
        created.FileName.Should().Be("successor.eds");
        created.FileInfo.CreationDate.Should().Be("12-20-2026");
        created.DeviceInfo.RevisionNumber.Should().Be(revision + 1);
        created.ObjectDictionary.Objects[0x1001].ParameterName.Should().Be("Changed, not saved");
        created.ObjectDictionary.Objects.Keys.Except(source.ObjectDictionary.Objects.Keys).Should().HaveCount(2, "one PDO was added");
        source.ObjectDictionary.Objects.Keys.Except(created.ObjectDictionary.Objects.Keys).Should().BeEmpty();
        source.DeviceInfo.RevisionNumber.Should().Be(revision, "the source stays as it is");
    }

    [Fact]
    public async Task Only_an_EDS_can_be_the_starting_point()
    {
        DeviceDocument node = await _service.OpenAsync(Path.Join(AppContext.BaseDirectory, "TestData", "sample-node.dcf"), TestContext.Current.CancellationToken);

        Action use = () => DeviceTemplate.FromDataSheet(node, node.SourceText!);

        use.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Added_PDOs_have_the_identifiers_of_the_predefined_connection_set_and_map_nothing()
    {
        DeviceDocument document = _service.CreateFromTemplate(
            DeviceTemplates.Generic, new NewDeviceOptions("Test Vendor", string.Empty) { RxPdos = 5, TxPdos = 5 });

        IReadOnlyList<Pdo> pdos = PdoReader.Read(document);

        pdos.Select(p => p.CobId!.Raw).Should().Equal(
            "$NODEID+0x200", "$NODEID+0x300", "$NODEID+0x400", "$NODEID+0x500", "0x80000000",
            "$NODEID+0x180", "$NODEID+0x280", "$NODEID+0x380", "$NODEID+0x480", "0x80000000");
        pdos.Where(p => p.CobId!.IsSwitchedOff).Select(p => p.Number).Should().Equal(5, 5);
        pdos.Should().OnlyContain(p => p.State == PdoMappingState.Off && p.Entries.Count == 8);
        pdos.Should().OnlyContain(p => PdoMapping.WhyFixed(document, p) == PdoMappingRefusal.None, "objects can be mapped into them");
    }

    [Theory]
    [MemberData(nameof(TemplateIds))]
    public void A_device_keeps_the_PDOs_and_bit_rates_of_its_template_unless_told_otherwise(string id)
    {
        DeviceTemplate template = DeviceTemplates.All.Single(t => t.Id == id);
        DeviceTemplateDefaults defaults = template.ReadDefaults();

        DeviceDocument document = _service.CreateFromTemplate(template, new NewDeviceOptions("Test Vendor", string.Empty) { RxPdos = 0, TxPdos = 0 });

        document.DeviceInfo.NrOfRxPdo.Should().Be((ushort)defaults.RxPdos);
        document.DeviceInfo.NrOfTxPdo.Should().Be((ushort)defaults.TxPdos);
        PdoReader.Read(document).Should().HaveCount(defaults.RxPdos + defaults.TxPdos);
        DcfFromEds.SupportedBitRates(document.DeviceInfo.SupportedBaudRates).Should().Equal(defaults.BitRates).And.NotBeEmpty();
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

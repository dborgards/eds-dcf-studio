using System.Text;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Documents;

public sealed class DcfFromEdsTests : IDisposable
{
    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    private readonly DeviceDocumentService _service = new(new FixedTime(new DateTimeOffset(2026, 12, 20, 15, 4, 0, TimeSpan.Zero)));

    public DcfFromEdsTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DcfOptions Node(byte nodeId = 5, ushort bitRate = 250, string name = "") => new(nodeId, bitRate, name);

    private DeviceDocument Template(string id)
        => _service.CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == id), new NewDeviceOptions("Test Vendor", "Test Device"));

    // Expressions a template has no example of: in sub-objects, in a compact array, with a signed
    // type, a configured expression, a fixed configured value and one that does not fit its type.
    private static DeviceDocument Expressions()
    {
        static string Var(string index, string type, string value, string extra = "")
            => $"[{index}]\nParameterName=P{index}\nObjectType=0x7\nDataType={type}\nAccessType=rw\nDefaultValue={value}\nPDOMapping=0\n{extra}\n";

        string text = File.ReadAllText(TestFiles.SampleEds).ReplaceLineEndings("\n")
            .Replace("[ManufacturerObjects]\nSupportedObjects=1\n1=0x2000", "[ManufacturerObjects]\nSupportedObjects=6\n1=0x2000\n2=0x2001\n3=0x2002\n4=0x2003\n5=0x2004\n6=0x2005", StringComparison.Ordinal)
            + "\n" + Var("2001", "0x0007", "$NODEID+0x600")
            + Var("2002", "0x0003", "$NODEID+10")
            + Var("2003", "0x0005", "$NODEID+0xFF")
            + Var("2004", "0x0007", "$NODEID+0x100", "ParameterValue=$NODEID+0x200")
            + "[2005]\nParameterName=Compact\nObjectType=0x8\nDataType=0x0007\nAccessType=rw\nDefaultValue=$NODEID+0x10\nPDOMapping=0\nCompactSubObj=2\n";
        ElectronicDataSheet dataSheet = CanOpenFile.Eds.ReadString(text);
        return DeviceDocument.ForDataSheet(TestFiles.SampleEds, DeviceDescriptionFormat.Eds, dataSheet, text);
    }

    [Theory]
    [InlineData(1, "0x601", "11", "0x201", "0x11")]
    [InlineData(5, "0x605", "15", "0x205", "0x15")]
    [InlineData(127, "0x67F", "137", "0x27F", "0x8F")]
    public void Node_id_expressions_are_evaluated_into_the_configured_value(byte nodeId, string unsigned, string signed, string configured, string compact)
    {
        ObjectDictionary source = Expressions().ObjectDictionary;

        ObjectDictionary dictionary = _service.CreateConfiguration(Expressions(), Node(nodeId)).ObjectDictionary;

        dictionary.Objects[0x2001].ParameterValue.Should().Be(unsigned);
        dictionary.Objects[0x2001].DefaultValue.Should().Be("$NODEID+0x600", "the default keeps its spelling");
        dictionary.Objects[0x2002].ParameterValue.Should().Be(signed);
        dictionary.Objects[0x2004].ParameterValue.Should().Be(configured, "a configured expression of the EDS wins over the default");
        dictionary.Objects[0x2005].SubObjects[1].ParameterValue.Should().Be(compact);
        dictionary.Objects[0x2005].SubObjects[2].ParameterValue.Should().Be(compact);
        source.Objects[0x2001].ParameterValue.Should().BeNullOrEmpty();
    }

    [Fact]
    public void An_expression_that_does_not_fit_its_data_type_is_left_without_a_value()
        => _service.CreateConfiguration(Expressions(), Node()).ObjectDictionary.Objects[0x2003].ParameterValue.Should().BeNullOrEmpty();

    [Fact]
    public void Nothing_is_configured_where_no_expression_is()
    {
        ObjectDictionary dictionary = _service.CreateConfiguration(Expressions(), Node()).ObjectDictionary;

        dictionary.Objects[0x1017].ParameterValue.Should().BeNullOrEmpty();
        dictionary.Objects[0x2000].ParameterValue.Should().BeNullOrEmpty();
        dictionary.Objects[0x1018].SubObjects.Values.Should().OnlyContain(s => string.IsNullOrEmpty(s.ParameterValue));
    }

    [Fact]
    public void Configured_values_that_were_filled_in_follow_the_node_id_in_their_notation()
    {
        DeviceConfigurationFile dcf = _service.CreateConfiguration(Expressions(), Node()).Configuration!;

        IReadOnlyList<FollowedValue> followed = DcfFromEds.FollowNodeId(dcf, 5, 9);

        followed.Should().BeEquivalentTo(new FollowedValue[]
        {
            new(0x2001, null, "0x605", "0x609"),
            new(0x2002, null, "15", "19"),
            new(0x2005, 1, "0x15", "0x19"),
            new(0x2005, 2, "0x15", "0x19"),
        });
        dcf.ObjectDictionary.Objects[0x2001].ParameterValue.Should().Be("0x605", "the configuration is not changed");
    }

    [Theory]
    [InlineData("1541", "1545")]
    [InlineData("0x00000605", "0x00000609")]
    [InlineData("0X605", "0X609")]
    [InlineData("03005", "03011")]
    public void A_value_follows_in_the_notation_the_user_left_it_in(string configured, string expected)
    {
        DeviceConfigurationFile dcf = _service.CreateConfiguration(Expressions(), Node()).Configuration!;
        dcf.ObjectDictionary.Objects[0x2001].ParameterValue = configured;

        DcfFromEds.FollowNodeId(dcf, 5, 9).Single(f => f.Index == 0x2001).Value.Should().Be(expected);
    }

    [Theory]
    [InlineData("0x606")]
    [InlineData("$NODEID+0x600")]
    [InlineData("")]
    [InlineData("unknown")]
    public void A_value_that_is_not_the_evaluated_default_is_left_alone(string configured)
    {
        DeviceConfigurationFile dcf = _service.CreateConfiguration(Expressions(), Node()).Configuration!;
        dcf.ObjectDictionary.Objects[0x2001].ParameterValue = configured;

        DcfFromEds.FollowNodeId(dcf, 5, 9).Should().NotContain(f => f.Index == 0x2001);
    }

    [Fact]
    public void A_hexadecimal_value_of_a_signed_type_is_compared_and_written_as_its_bit_pattern()
    {
        DeviceConfigurationFile dcf = _service.CreateConfiguration(Expressions(), Node()).Configuration!;
        CanOpenObject signed = dcf.ObjectDictionary.Objects[0x2002];
        signed.DefaultValue = "$NODEID-10";
        signed.ParameterValue = "0xfffb";

        DcfFromEds.FollowNodeId(dcf, 5, 3).Single(f => f.Index == 0x2002).Value.Should().Be("0xfff9");
    }

    [Fact]
    public void Without_a_node_id_before_or_a_change_nothing_follows()
    {
        DeviceConfigurationFile dcf = _service.CreateConfiguration(Expressions(), Node()).Configuration!;

        DcfFromEds.FollowNodeId(dcf, 0, 9).Should().BeEmpty();
        DcfFromEds.FollowNodeId(dcf, 5, 5).Should().BeEmpty();
    }

    [Fact]
    public async Task The_commissioning_holds_only_what_was_stated()
    {
        DeviceDocument eds = await _service.OpenAsync(TestFiles.SampleEds, Token);

        DeviceDocument dcf = _service.CreateConfiguration(eds, Node(17, 500, "  Valve 17 "));

        dcf.Commissioning.Should().BeEquivalentTo(new { NodeId = (byte)17, Baudrate = (ushort)500, NodeName = "Valve 17", NetNumber = 0u, NetworkName = string.Empty, CANopenManager = false });
        _service.CreateConfiguration(eds, new DcfOptions(3, 125, "", 7, "Plant"))
            .Commissioning.Should().BeEquivalentTo(new { NetNumber = 7u, NetworkName = "Plant" });
    }

    [Fact]
    public async Task The_file_information_names_the_eds_and_is_stamped_as_new()
    {
        DeviceDocument eds = await _service.OpenAsync(TestFiles.SampleEds, Token);

        DeviceDocument dcf = _service.CreateConfiguration(eds, Node());

        dcf.IsNew.Should().BeTrue();
        dcf.Format.Should().Be(DeviceDescriptionFormat.Dcf);
        dcf.FileName.Should().Be("sample-device.dcf");
        dcf.FileInfo.Should().BeEquivalentTo(new
        {
            FileName = "sample-device.dcf",
            LastEds = "sample-device.eds",
            Description = "Sample device for the EdsDcf Studio tests",
            FileVersion = (byte)1,
            FileRevision = (byte)0,
            CreatedBy = "EdsDcf Studio",
            CreationDate = "12-20-2026",
            CreationTime = "03:04PM",
            ModifiedBy = "EdsDcf Studio",
            ModificationDate = "12-20-2026",
            ModificationTime = "03:04PM",
        });
    }

    [Fact]
    public void An_eds_that_was_never_saved_has_no_last_eds()
        => _service.CreateConfiguration(Template("cia301"), Node()).FileInfo.LastEds.Should().BeEmpty();

    [Fact]
    public async Task The_eds_is_not_changed()
    {
        DeviceDocument eds = await _service.OpenAsync(TestFiles.SampleEds, Token);
        string before = CanOpenFile.Eds.WriteToString(eds.DataSheet!);

        DeviceDocument dcf = _service.CreateConfiguration(eds, Node());
        dcf.ObjectDictionary.Objects[0x1017].DefaultValue = "5";
        dcf.DeviceInfo.VendorName = "Other";

        CanOpenFile.Eds.WriteToString(eds.DataSheet!).Should().Be(before);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(128)]
    public void A_node_id_outside_1_to_127_is_refused(byte nodeId)
    {
        Action create = () => _service.CreateConfiguration(Template("cia301"), Node(nodeId));

        create.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void A_bit_rate_without_a_key_is_refused()
    {
        Action create = () => _service.CreateConfiguration(Template("cia301"), Node(bitRate: 100));

        create.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Only_an_eds_can_be_configured()
    {
        DeviceDocument dcf = await _service.OpenAsync(TestFiles.SampleDcf, Token);

        Action create = () => _service.CreateConfiguration(dcf, Node());

        create.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void The_offered_bit_rates_are_the_supported_ones_and_250_is_preferred()
    {
        var supported = new BaudRates { BaudRate20 = true, BaudRate250 = true, BaudRate1000 = true };

        DcfFromEds.SupportedBitRates(supported).Should().Equal(20, 250, 1000);
        DcfFromEds.DefaultBitRate([20, 250, 1000]).Should().Be(250);
        DcfFromEds.DefaultBitRate([20, 125]).Should().Be(125);
        DcfFromEds.DefaultBitRate([]).Should().Be(250);
    }

    // A profile finding is a warning, so the error checks would not see one.
    [Theory]
    [InlineData("cia404")]
    [InlineData("cia406")]
    public void A_configuration_of_the_measuring_device_and_the_encoder_has_no_profile_finding(string id)
    {
        DeviceDocument dcf = _service.CreateConfiguration(Template(id), Node());

        _service.ValidateSource(dcf, _service.GetSourceText(dcf)!, SourceValidationOptions.All)
            .Should().NotContain(i => FindingOrigins.OfRaw(i.Code) == FindingOrigin.Profile);
    }

    public static TheoryData<string> Sources => ["sample", .. DeviceTemplates.All.Select(t => t.Id)];

    private async Task<DeviceDocument> Source(string id)
        => id == "sample" ? await _service.OpenAsync(TestFiles.SampleEds, Token) : Template(id);

    private IEnumerable<string> Errors(DeviceDocument document)
        => _service.Validate(document).Where(i => i.Severity == ValidationSeverity.Error).Select(i => $"{i.Path}: {i.Message}")
            .Concat(_service.ValidateSource(document, _service.GetSourceText(document)!, SourceValidationOptions.All)
                .Where(i => i.Severity == IniValidationSeverity.Error).Select(i => $"{i.Code}: {i.Message}"));

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task Exactly_the_entries_with_a_node_id_expression_get_a_configured_value(string id)
    {
        DeviceDocument eds = await Source(id);

        DeviceDocument dcf = _service.CreateConfiguration(eds, Node());

        foreach (CanOpenObject entry in dcf.ObjectDictionary.Objects.Values)
        {
            foreach ((string? defaultValue, string? configured) in entry.SubObjects.Count == 0
                ? [(entry.DefaultValue, entry.ParameterValue)]
                : entry.SubObjects.Values.Select(s => (s.DefaultValue, s.ParameterValue)).ToArray())
            {
                string.IsNullOrEmpty(configured).Should().Be(defaultValue?.Contains("$NODEID", StringComparison.Ordinal) != true, $"0x{entry.Index:X4} has the default {defaultValue}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task The_configuration_has_no_error_the_eds_did_not_have(string id)
    {
        DeviceDocument eds = await Source(id);
        string[] before = [.. Errors(eds)];

        foreach (byte nodeId in new byte[] { 1, 64, 127 })
        {
            Errors(_service.CreateConfiguration(eds, Node(nodeId))).Except(before).Should().BeEmpty();
        }
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task Only_names_that_were_not_given_add_warnings(string id)
    {
        DeviceDocument eds = await Source(id);
        string[] before = [.. Warnings(eds)];

        Warnings(_service.CreateConfiguration(eds, Node())).Except(before)
            .Should().BeEquivalentTo("MND002: Mandatory entry NodeName is empty.", "MND002: Mandatory entry NetworkName is empty.");
        Warnings(_service.CreateConfiguration(eds, new DcfOptions(5, 250, "Node", 1, "Plant"))).Except(before)
            .Should().BeEmpty();
    }

    private IEnumerable<string> Warnings(DeviceDocument document)
        => _service.Validate(document).Where(i => i.Severity == ValidationSeverity.Warning).Select(i => $"{i.Path}: {i.Message}")
            .Concat(_service.ValidateSource(document, _service.GetSourceText(document)!, SourceValidationOptions.All)
                .Where(i => i.Severity == IniValidationSeverity.Warning).Select(i => $"{i.Code}: {i.Message}"));

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task A_saved_configuration_opens_again_with_what_was_stated(string id)
    {
        DeviceDocument created = _service.CreateConfiguration(await Source(id), new DcfOptions(9, 125, "Büro 漢; a=b", 3, "Line 1"));
        string path = Path.Join(_directory, "node.dcf");

        DeviceDocument saved = await _service.SaveAsync(created, path, Token);
        DeviceDocument reopened = await _service.OpenAsync(path, Token);

        saved.IsNew.Should().BeFalse();
        saved.Format.Should().Be(DeviceDescriptionFormat.Dcf);
        reopened.FileInfo.FileName.Should().Be("node.dcf");
        reopened.Commissioning.Should().BeEquivalentTo(new { NodeId = (byte)9, Baudrate = (ushort)125, NodeName = "Büro 漢; a=b", NetNumber = 3u, NetworkName = "Line 1" });
        Values(reopened).Should().Equal(Values(created));
    }

    private static IEnumerable<string> Values(DeviceDocument document)
        => document.ObjectDictionary.Objects.Values.OrderBy(o => o.Index).SelectMany(o =>
            o.SubObjects.OrderBy(s => s.Key).Select(s => $"{o.Index:X4}:{s.Key} {s.Value.DefaultValue} {s.Value.ParameterValue}")
                .Prepend($"{o.Index:X4} {o.DefaultValue} {o.ParameterValue}"));

    [Fact]
    public async Task A_new_configuration_is_written_with_cr_lf_and_without_a_byte_order_mark()
    {
        string path = Path.Join(_directory, "node.dcf");
        await _service.SaveAsync(_service.CreateConfiguration(Template("cia401"), Node()), path, Token);

        byte[] bytes = await File.ReadAllBytesAsync(path, Token);

        bytes.Take(3).Should().NotEqual(Encoding.UTF8.GetPreamble());
        string text = Encoding.UTF8.GetString(bytes);
        text.Should().Contain("\r\n[DeviceComissioning]\r\nNodeID=5\r\n");
        text.Split("\r\n").Should().OnlyContain(line => !line.Contains('\n') && !line.Contains('\r'));
    }

    [Theory]
    [InlineData("node.eds")]
    [InlineData("node.xdc")]
    public async Task A_new_configuration_can_only_be_saved_as_dcf(string fileName)
    {
        Func<Task> save = () => _service.SaveAsync(_service.CreateConfiguration(Template("cia301"), Node()), Path.Join(_directory, fileName), Token);

        (await save.Should().ThrowAsync<DeviceDocumentException>()).Which.Error.Should().Be(DeviceDocumentError.UnsupportedFormat);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}

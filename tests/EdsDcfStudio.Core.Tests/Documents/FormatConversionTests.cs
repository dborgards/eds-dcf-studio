using System.Text;
using System.Text.RegularExpressions;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Templates;

namespace EdsDcfStudio.Core.Tests.Documents;

public sealed partial class FormatConversionTests : IDisposable
{
    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
    private readonly DeviceDocumentService _service = new(new FrozenClock());

    public FormatConversionTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private sealed class FrozenClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2027, 3, 4, 15, 6, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    public static TheoryData<string> Files =>
    [
        "sample-device.eds", "sample-nodeid.eds", "sample-sections.eds", "sample-node.dcf", "sample-nodeid.dcf",
        "convert-device.eds", "convert-node.dcf", "convert-device.xdd",
        "roundtrip/unknown-section.eds", "roundtrip/comments.eds", "roundtrip/comments.dcf", "roundtrip/latin1.eds",
        "roundtrip/crlf.xdd", "roundtrip/comments.xdd", "roundtrip/latin1.xdd", "roundtrip/crlf.xdc",
    ];

    private Task<DeviceDocument> Open(string file) => _service.OpenAsync(TestFiles.PathOf(file), TestContext.Current.CancellationToken);

    private static IEnumerable<string> Errors(DeviceDocumentService service, DeviceDocument document)
        => service.Validate(document).Where(i => i.Severity == ValidationSeverity.Error).Select(i => $"{i.Code} {i.Path}");

    [Theory]
    [MemberData(nameof(Files))]
    public async Task A_converted_document_is_new_of_the_counterpart_format_and_adds_no_errors(string file)
    {
        DeviceDocument source = await Open(file);

        ConversionResult result = _service.Convert(source);

        result.Document.IsNew.Should().BeTrue();
        result.Document.Format.Should().Be(FormatConversion.CounterpartOf(source.Format));
        result.Document.FileName.Should().Be(Path.GetFileNameWithoutExtension(source.FileName) + "." + result.Document.Format.ToString().ToLowerInvariant());
        result.Document.FileInfo.FileName.Should().Be(result.Document.FileName);
        Errors(_service, result.Document).Except(Errors(_service, source)).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Files))]
    public async Task There_and_back_differs_only_where_the_reports_say_so(string file)
    {
        DeviceDocument source = await Open(file);
        ConvertedModel there = FormatConversion.Convert(source, FormatConversion.CounterpartOf(source.Format));
        DeviceDocument converted = there.DataSheet is { } sheet
            ? DeviceDocument.ForNewDataSheet("there", sheet, FormatConversion.CounterpartOf(source.Format))
            : DeviceDocument.ForNewConfiguration("there", there.Configuration!, FormatConversion.CounterpartOf(source.Format));

        ConvertedModel back = FormatConversion.Convert(converted, source.Format);

        // Nothing more is lost on the way back than what the converted document never had; but for
        // what an XDD states about the array itself that was expanded from CompactSubObj, which the
        // EDS writer leaves out once the elements are listed.
        back.Losses.Where(l => !(l.Index == 0x1003 && l.SubIndex is null)).Select(l => l.ToString()).Should().BeEmpty();
        object original = (object?)source.DataSheet ?? source.Configuration!;
        object returned = (object?)back.DataSheet ?? back.Configuration!;
        IEnumerable<ModelDifference> unexplained = ModelDifferences.Between(original, returned)
            .Where(d => !(source.Format.IsIni() ? ExplainedForIni(d, there.Losses) : ExplainedForXml(d, there.Losses)));
        unexplained.Select(d => d.Path).Should().BeEmpty();
    }

    [GeneratedRegex("^\\[M[0-9]", RegexOptions.None)]
    private static partial Regex ModuleSection();

    private static bool Same(string key, string property)
        => key.Replace("_", "", StringComparison.Ordinal).TrimStart('@').Equals(property.Replace("_", "", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);

    private static bool ExplainedForIni(ModelDifference difference, IReadOnlyList<ConversionLoss> losses)
    {
        bool Entry(string section) => losses.Any(l => l.Place == section && (l.Item.Length == 0 || Same(l.Item, difference.Property)));

        return difference.Area switch
        {
            "ObjectDictionary" when difference.Index is { } index
                => losses.Any(l => l.Index == index && (l.Item.Length == 0 || Same(l.Item, difference.Property))),
            "ObjectDictionary" => losses.Any(l => l.Place == $"[{difference.Property}]"),
            "FileInfo" => Entry("[FileInfo]"),
            "DeviceInfo" => Entry("[DeviceInfo]"),
            "DeviceCommissioning" => Entry("[DeviceComissioning]"),
            "Comments" => losses.Any(l => l.Place == "[Comments]"),
            "DynamicChannels" => losses.Any(l => l.Place == "[DynamicChannels]"),
            "AdditionalSections" => Entry($"[{difference.Section}]"),
            "ConnectedModules" => losses.Any(l => l.Place == "[ConnectedModules]"),
            "SupportedModules" => losses.Any(l => l.Place == "[SupportedModules]" || ModuleSection().IsMatch(l.Place)),
            "Tools" => losses.Any(l => l.Place.StartsWith("[Tool", StringComparison.Ordinal)),
            _ => false,
        };
    }

    private static bool ExplainedForXml(ModelDifference difference, IReadOnlyList<ConversionLoss> losses)
    {
        bool Item(string item) => losses.Any(l => l.Item.StartsWith(item, StringComparison.Ordinal));
        bool Named() => losses.Any(l => Same(l.Item, difference.Property));

        return difference.Area switch
        {
            "ObjectDictionary" when difference.Index is { } index => losses.Any(l => l.Index == index),
            "ApplicationProcess" => Item("ApplicationProcess"),
            "DeviceManager" => losses.Any(l => l.Place.Contains("DeviceManager", StringComparison.Ordinal) || l.Item == "DeviceManager"),
            "DeviceFunctions" => losses.Any(l => l.Place.Contains("DeviceFunction", StringComparison.Ordinal)),
            "FileInfo" when difference.Property == "FileVersionText" => Item("@fileVersion"),
            "FileInfo" => Named(),
            "DeviceInfo" when difference.Property == "Versions" => Item("version"),
            "DeviceInfo" when difference.Property == "OrderNumbers" => Item("orderNumber"),
            "DeviceInfo" when difference.Property == "BaudRate100" => losses.Any(l => l.Before == "100 Kbps"),
            "DeviceInfo" when difference.Property == "AutoBaudRate" => losses.Any(l => l.Before == "auto-baudRate"),
            "DeviceInfo" => Named(),
            _ => false,
        };
    }

    [Fact]
    public async Task The_report_of_an_EDS_names_what_an_XDD_does_not_carry()
    {
        IReadOnlyList<ConversionLoss> losses = _service.Convert(await Open("convert-device.eds")).Losses;

        losses.Should().Contain(
        [
            new ConversionLoss(ConversionLossKind.Dropped, ConversionLoss.CommentsPlace, Before: "2"),
            new ConversionLoss(ConversionLossKind.Dropped, "[FileInfo]", "Description", "Everything in one"),
            new ConversionLoss(ConversionLossKind.Altered, "[FileInfo]", "FileRevision", "3", "0"),
            new ConversionLoss(ConversionLossKind.Dropped, "[DeviceInfo]", "CompactPDO", "0x5"),
            new ConversionLoss(ConversionLossKind.Dropped, "[Tool1]"),
            new ConversionLoss(ConversionLossKind.Dropped, "[M1ModuleInfo]"),
            new ConversionLoss(ConversionLossKind.Dropped, "[VendorExtras]"),
            new ConversionLoss(ConversionLossKind.Altered, "[2000]", "AccessType", "rww", "rw", 0x2000),
            new ConversionLoss(ConversionLossKind.Dropped, "[1003]", "CompactSubObj", "3", "", 0x1003),
            new ConversionLoss(ConversionLossKind.Added, "[1003sub1]", Index: 0x1003, SubIndex: 1),
            new ConversionLoss(ConversionLossKind.Dropped, "[1016ObjectLinks]", Index: 0x1016),
            new ConversionLoss(ConversionLossKind.Dropped, "[1F50]", "UploadFile", "up.bin", "", 0x1F50),
        ]);
    }

    [Fact]
    public async Task The_report_of_an_XDD_names_what_an_EDS_does_not_carry()
    {
        IReadOnlyList<ConversionLoss> losses = _service.Convert(await Open("convert-device.xdd")).Losses;

        losses.Select(l => (l.Kind, l.Place, l.Item)).Should().Contain(
        [
            (ConversionLossKind.Dropped, "DeviceIdentity", "vendorText"),
            (ConversionLossKind.Dropped, "DeviceIdentity", "version HW"),
            (ConversionLossKind.Dropped, "DeviceIdentity", "orderNumber"),
            (ConversionLossKind.Dropped, "ProfileBody", "ApplicationProcess"),
            (ConversionLossKind.Altered, "ProfileBody", "@fileVersion"),
            (ConversionLossKind.Dropped, "TransportLayers/PhysicalLayer/baudRate", "supportedBaudRate"),
            (ConversionLossKind.Dropped, "NetworkManagement/CANopenGeneralFeatures", "@selfStartingDevice"),
            (ConversionLossKind.Altered, "CANopenObject", "@PDOmapping"),
            (ConversionLossKind.Added, "CANopenObject", "@dataType"),
            (ConversionLossKind.Dropped, "CANopenObject", "@uniqueIDRef"),
        ]);
        losses.Should().Contain(l => l.Index == 0x2000 && l.Item == "@customAttr");
    }

    [Fact]
    public async Task Nothing_is_reported_for_what_both_formats_say_alike()
    {
        _service.Convert(await Open("roundtrip/crlf.xdd")).Losses.Should().BeEmpty();
        _service.Convert(await Open("roundtrip/crlf.xdc")).Losses.Should().BeEmpty();
    }

    [Fact]
    public async Task Comments_of_the_source_file_are_reported_and_are_not_in_the_result()
    {
        DeviceDocument eds = await Open("convert-device.eds");
        ConversionResult toXdd = _service.Convert(eds);
        CanOpenFile.Xdd.WriteToString(toXdd.Document.DataSheet!).Should().NotContain("Synthetic fixture");

        DeviceDocument xdd = await Open("roundtrip/comments.xdd");
        ConversionResult toEds = _service.Convert(xdd);
        toEds.Losses.Should().ContainSingle(l => l.Place == ConversionLoss.CommentsPlace);
        CanOpenFile.Eds.WriteToString(toEds.Document.DataSheet!).Should().NotContain("header of the profile");
    }

    [Fact]
    public async Task The_source_is_not_changed_and_unsaved_changes_are_converted()
    {
        DeviceDocument source = await Open("convert-device.eds");
        source.DataSheet!.ObjectDictionary.Objects[0x2000].ParameterName = "Renamed, not saved";
        string before = CanOpenFile.Eds.WriteToString(source.DataSheet);

        ConversionResult result = _service.Convert(source);

        result.Document.ObjectDictionary.Objects[0x2000].ParameterName.Should().Be("Renamed, not saved");
        result.Document.DataSheet.Should().NotBeSameAs(source.DataSheet);
        CanOpenFile.Eds.WriteToString(source.DataSheet).Should().Be(before);
    }

    [Fact]
    public async Task A_converted_file_is_stamped_as_a_new_one_and_keeps_version()
    {
        ConversionResult result = _service.Convert(await Open("convert-device.eds"));

        EdsFileInfo info = result.Document.FileInfo;
        info.CreatedBy.Should().Be(DeviceDocumentService.ToolName);
        info.ModifiedBy.Should().Be(DeviceDocumentService.ToolName);
        info.CreationDate.Should().Be("03-04-2027");
        info.ModificationTime.Should().Be("03:06PM");
        info.FileVersion.Should().Be(2);
    }

    [Theory]
    [InlineData("convert-node.dcf")]
    [InlineData("sample-nodeid.dcf")]
    public async Task A_configuration_keeps_its_node_and_values_there_and_back(string file)
    {
        DeviceDocument dcf = await Open(file);

        DeviceDocument xdc = _service.Convert(dcf).Document;
        DeviceDocument again = _service.Convert(xdc).Document;

        foreach (DeviceDocument document in new[] { xdc, again })
        {
            document.Commissioning.Should().BeEquivalentTo(
                new { dcf.Commissioning!.NodeId, dcf.Commissioning.Baudrate, dcf.Commissioning.NodeName, dcf.Commissioning.NetNumber, dcf.Commissioning.NetworkName, dcf.Commissioning.CANopenManager });
            Values(document).Should().Equal(Values(dcf));
        }
    }

    private static IEnumerable<string> Values(DeviceDocument document)
        => document.ObjectDictionary.Objects.Values.OrderBy(o => o.Index).SelectMany(o => o.SubObjects.Count == 0
            ? [$"{o.Index}={o.ParameterValue}"]
            : o.SubObjects.OrderBy(s => s.Key).Select(s => $"{o.Index}.{s.Key}={s.Value.ParameterValue}"))
            .Where(v => !v.EndsWith('=') && !v.StartsWith("4099.", StringComparison.Ordinal));

    [Theory]
    [InlineData("convert-device.eds")]
    [InlineData("convert-node.dcf")]
    public async Task Sub_objects_expanded_from_CompactSubObj_are_counted_in_the_subNumber_of_the_XML(string name)
    {
        DeviceDocument source = await Open(name);
        source.ObjectDictionary.Objects[0x1003].CompactSubObj.Should().BeGreaterThan(0);
        source.ObjectDictionary.Objects[0x1003].SubNumber.Should().BeNull("the compact form states no SubNumber");

        CanOpenObject converted = _service.Convert(source).Document.ObjectDictionary.Objects[0x1003];

        converted.SubObjects.Should().HaveCount(4);
        converted.SubNumber.Should().Be(4);
    }

    [Fact]
    public async Task What_the_EDS_writer_leaves_out_of_an_expanded_object_is_not_reported_as_lost()
    {
        ConversionResult result = _service.Convert(await Open("convert-device.eds"));

        result.Losses.Where(l => l.Place == "[1003]").Select(l => l.Item).Should().BeEquivalentTo("CompactSubObj", "SubNumber");
        CanOpenFile.Xdd.WriteToString(result.Document.DataSheet!).Should().Contain("index=\"1003\" name=\"Errors\" objectType=\"8\" dataType=\"0007\" accessType=\"ro\"");
    }

    [Theory]
    [MemberData(nameof(Templates))]
    public void Every_template_converts_there_and_back_without_new_errors(string id)
    {
        DeviceDocument eds = _service.CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == id), new NewDeviceOptions("Test Vendor", "Test Device"));

        ConversionResult xdd = _service.Convert(eds);
        ConversionResult back = _service.Convert(xdd.Document);

        Errors(_service, xdd.Document).Except(Errors(_service, eds)).Should().BeEmpty();
        Errors(_service, back.Document).Except(Errors(_service, eds)).Should().BeEmpty();
        back.Losses.Should().BeEmpty();
    }

    public static TheoryData<string> Templates => [.. DeviceTemplates.All.Select(t => t.Id)];

    [Theory]
    [InlineData("convert-device.eds", "out.xdd", false)]
    [InlineData("convert-node.dcf", "out.xdc", false)]
    [InlineData("convert-device.xdd", "out.eds", true)]
    [InlineData("roundtrip/crlf.xdc", "out.dcf", true)]
    public async Task A_converted_document_is_saved_with_CR_LF_and_UTF_8_without_byte_order_mark(string file, string name, bool isIni)
    {
        DeviceDocument converted = _service.Convert(await Open(file)).Document;
        string path = Path.Join(_directory, name);

        DeviceDocument saved = await _service.SaveAsync(converted, path, TestContext.Current.CancellationToken);

        byte[] bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        bytes.Take(3).Should().NotEqual([0xEF, 0xBB, 0xBF]);
        string text = new UTF8Encoding(false, true).GetString(bytes);
        text.Should().Contain("\r\n");
        text.Replace("\r\n", "", StringComparison.Ordinal).Should().NotContainAny("\r", "\n");
        text.TrimStart().Should().StartWith(isIni ? "[FileInfo]" : "<?xml");
        saved.Format.Should().Be(converted.Format);
        saved.SourceText.Should().Be(text);
        (await _service.OpenAsync(path, TestContext.Current.CancellationToken)).FileInfo.FileName.Should().Be(name);
    }

    [Theory]
    [InlineData("convert-device.eds", "out.eds")]
    [InlineData("convert-node.dcf", "out.dcf")]
    [InlineData("convert-node.dcf", "out.xdd")]
    [InlineData("roundtrip/crlf.xdc", "out.xdc")]
    public async Task A_converted_document_is_not_saved_in_another_format(string file, string name)
    {
        DeviceDocument converted = _service.Convert(await Open(file)).Document;

        Func<Task> save = () => _service.SaveAsync(converted, Path.Join(_directory, name), TestContext.Current.CancellationToken);

        (await save.Should().ThrowAsync<DeviceDocumentException>()).Which.Error.Should().Be(DeviceDocumentError.UnsupportedFormat);
    }

    [Fact]
    public async Task Only_the_counterpart_format_is_offered()
    {
        DeviceDocument eds = await Open("sample-device.eds");

        Action convert = () => FormatConversion.Convert(eds, DeviceDescriptionFormat.Xdc);

        convert.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task A_loss_at_a_data_type_of_the_file_names_its_index()
    {
        DeviceDocument source = await Open("convert-device.eds");
        CanOpenObject type = ObjectStructure.CreateObject(0x40, "Own type", CanOpenObjectType.DefType, CanOpenDataType.Unsigned32);
        ObjectStructure.AddObject(source, type).Apply();
        type.RemainingEntries["VendorObjKey"] = "v";

        _service.Convert(source).Losses.Should().Contain(l => l.Index == 0x40);
    }
}

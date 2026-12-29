using EdsDcfNet.Models;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Validation;

public sealed class DataSheetCheckTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 20, 0, 0, TimeSpan.Zero);

    private readonly string _root = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
    private readonly DeviceDocumentService _service = new();

    public DataSheetCheckTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Copies a test file with some of its text replaced; what is replaced has to be there.
    private string Copy(string testFile, params (string Old, string New)[] changes)
    {
        string text = File.ReadAllText(TestFiles.PathOf(testFile)).ReplaceLineEndings("\n");
        foreach ((string old, string changed) in changes)
        {
            text.Should().Contain(old);
            text = text.Replace(old, changed, StringComparison.Ordinal);
        }

        string path = Path.Join(_root, testFile);
        File.WriteAllText(path, text);
        return path;
    }

    private async Task<DocumentCheck> CheckAsync(string dcf, bool isOn = true)
        => DocumentChecker.Check(await _service.OpenAsync(dcf, Token), _service, new SourceValidationOptions(CheckDataSheet: isOn));

    private async Task<DocumentFinding[]> FindAsync((string Old, string New)[] eds, (string Old, string New)[] dcf, string device = "sample-device.eds", string node = "sample-node.dcf")
    {
        Copy(device, eds);
        DocumentCheck check = await CheckAsync(Copy(node, dcf));
        check.DataSheet.Status.Should().Be(DataSheetStatus.Applied);
        return [.. check.Findings.Where(f => f.Origin == FindingOrigin.DataSheet)];
    }

    // The configuration as it is now, against a data sheet that was changed in memory.
    private DocumentFinding[] Find(DeviceDocument dcf, DeviceDocument eds, string? text = null)
        => [.. DocumentChecker.CheckText(
                dcf, _service, text ?? _service.GetPendingText(dcf).Text, new SourceValidationOptions(CheckDataSheet: true), ProjectRules.None,
                dataSheet: new DataSheetReference(DataSheetStatus.Applied, eds.FileName, DataSheet: eds))
            .Findings.Where(f => f.Origin == FindingOrigin.DataSheet)];

    [Theory]
    [InlineData("sample-device.eds", "sample-node.dcf")]
    [InlineData("sample-nodeid.eds", "sample-nodeid.dcf")]
    [InlineData("convert-device.eds", "convert-node.dcf")]
    public async Task A_configuration_that_fits_its_data_sheet_has_no_findings(string device, string node)
    {
        // Some of these name another file of the same device.
        Copy(device);
        DeviceDocument dcf = await _service.OpenAsync(Copy(node), Token);
        dcf.FileInfo.LastEds = device;

        DocumentCheck check = DocumentChecker.Check(dcf, _service, SourceValidationOptions.All);

        check.DataSheet.Status.Should().Be(DataSheetStatus.Applied);
        check.Findings.Where(f => f.Origin == FindingOrigin.DataSheet).Should().BeEmpty();
    }

    public static TheoryData<string> Templates => [.. DeviceTemplates.All.Select(t => t.Id)];

    [Theory]
    [MemberData(nameof(Templates))]
    public async Task A_configuration_derived_from_a_template_fits_it(string template)
    {
        DeviceDocument created = _service.CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == template), new NewDeviceOptions("Vendor", "Product"));
        DeviceDocument eds = await _service.SaveAsync(created, Path.Join(_root, "device.eds"), Token);
        DeviceDocument derived = _service.CreateConfiguration(eds, new DcfOptions(5, 250));
        DeviceDocument dcf = await _service.SaveAsync(derived, Path.Join(_root, "node.dcf"), Token);

        DocumentCheck check = await CheckAsync(dcf.FilePath!);

        check.DataSheet.Status.Should().Be(DataSheetStatus.Applied);
        check.Findings.Where(f => f.Origin == FindingOrigin.DataSheet).Should().BeEmpty();
    }

    [Fact]
    public async Task An_object_the_data_sheet_lacks_is_an_error_at_that_object()
    {
        DocumentFinding finding = (await FindAsync([("[6000]\n", "[6001]\n"), ("2=0x6000", "2=0x6001")], [])).Single(f => f.Code == "REF001");

        finding.IsError.Should().BeTrue();
        finding.ObjectIndex.Should().Be(0x6000);
        finding.Location.Should().Be("0x6000");
        finding.Line.Should().Be(File.ReadAllLines(Path.Join(_root, "sample-node.dcf")).IndexOf("[6000]") + 1);
        finding.Message.Should().Be("The object is not in sample-device.eds.");
    }

    [Fact]
    public async Task Objects_the_configuration_lacks_are_one_warning()
    {
        DocumentFinding finding = (await FindAsync([], [("[6000]\n", "[6001]\n"), ("2=0x6000", "2=0x6001")])).Single(f => f.Code == "REF002");

        finding.IsError.Should().BeFalse();
        finding.ObjectIndex.Should().BeNull();
        (finding.Path, finding.Location, finding.Line).Should().Be(("ObjectDictionary", "ObjectDictionary", null));
        finding.Message.Should().Be("Objects of sample-device.eds are missing in the DCF: 6000.");
    }

    [Fact]
    public async Task Missing_sub_objects_are_reported_at_their_object()
    {
        DocumentFinding finding = (await FindAsync([], [("[1018sub2]\n", "[1018sub3]\n")])).Single(f => f.Code == "REF002");

        finding.ObjectIndex.Should().Be(0x1018);
        finding.Message.Should().Be("Sub-indices of sample-device.eds are missing in the DCF: 02.");
    }

    [Fact]
    public async Task Another_data_type_is_an_error()
    {
        DocumentFinding finding = (await FindAsync([("ParameterName=Status Word\nObjectType=0x7\nDataType=0x0006", "ParameterName=Status Word\nObjectType=0x7\nDataType=0x0007")], []))
            .Should().ContainSingle().Subject;

        (finding.Code, finding.IsError, finding.Location).Should().Be(("REF003", true, "0x6000"));
        finding.Message.Should().Be("DataType is UNSIGNED32 in sample-device.eds.");
    }

    [Fact]
    public async Task Another_access_type_is_a_warning()
    {
        DocumentFinding finding = (await FindAsync([("AccessType=rw\n", "AccessType=ro\n")], [])).Should().ContainSingle().Subject;

        (finding.Code, finding.IsError, finding.Location).Should().Be(("REF004", false, "0x1017"));
    }

    [Fact]
    public async Task Another_default_and_another_limit_are_warnings_at_their_lines()
    {
        DocumentFinding[] findings = await FindAsync([("DefaultValue=0\nLowLimit=-1000\nHighLimit=1000", "DefaultValue=5\nLowLimit=-1000\nHighLimit=500")], []);

        findings.Select(f => (f.Code, f.IsError, f.Location, f.Key, f.Value)).Should().BeEquivalentTo(
            [("REF005", false, "0x2000", "DefaultValue", "0"), ("REF005", false, "0x2000", "HighLimit", "1000")]);
        findings.Select(f => f.Line).Should().OnlyHaveUniqueItems().And.NotContainNulls();
    }

    [Fact]
    public async Task The_spelling_of_a_number_and_what_the_configuration_leaves_out_are_no_findings()
        => (await FindAsync([("LowLimit=-1000\nHighLimit=1000", "LowLimit=0xFC18\nHighLimit=0x3E8")], [("LowLimit=-1000\n", "")])).Should().BeEmpty();

    [Fact]
    public async Task A_default_evaluated_for_the_node_is_no_finding_and_one_for_another_node_is()
    {
        const string Written = "AccessType=rw\nDefaultValue=$NODEID+0x200";
        DeviceDocument original = await _service.OpenAsync(TestFiles.PathOf("sample-nodeid.dcf"), Token);
        byte node = original.Commissioning!.NodeId;
        (string, string)[] name = original.FileInfo.LastEds == "sample-nodeid.eds" ? [] : [($"LastEDS={original.FileInfo.LastEds}", "LastEDS=sample-nodeid.eds")];

        (await FindAsync([], [.. name, (Written, $"AccessType=rw\nDefaultValue={0x200 + node}")], "sample-nodeid.eds", "sample-nodeid.dcf")).Should().BeEmpty();
        (await FindAsync([], [.. name, (Written, $"AccessType=rw\nDefaultValue={0x201 + node}")], "sample-nodeid.eds", "sample-nodeid.dcf"))
            .Should().ContainSingle().Which.Code.Should().Be("REF005");
    }

    [Fact]
    public async Task A_configured_value_outside_the_limits_of_the_data_sheet_is_an_error()
    {
        // The DCF states no limits, so nothing in it shows that 500 is too much.
        DocumentFinding finding = (await FindAsync(
            [("AccessType=rw\nDefaultValue=0\n", "AccessType=rw\nDefaultValue=0\nLowLimit=0\nHighLimit=100\n")], [])).Should().ContainSingle().Subject;

        (finding.Code, finding.IsError, finding.Location).Should().Be(("REF006", true, "0x1017"));
        finding.Message.Should().Be("ParameterValue 500 is above HighLimit 100 in sample-device.eds.");
    }

    [Theory]
    [InlineData("{}", "VAL004")]
    [InlineData("""{ "severity": { "VAL004": "warning" } }""", "VAL004")]
    [InlineData("""{ "severity": { "VAL004": "none" } }""", "REF006")]
    public async Task A_value_outside_the_limits_of_both_files_is_reported_once(string projectJson, string expected)
    {
        const string Before = "AccessType=rw\nDefaultValue=0\n";
        const string Limited = Before + "LowLimit=0\nHighLimit=100\n";
        Copy("sample-device.eds", (Before, Limited));
        DeviceDocument dcf = await _service.OpenAsync(Copy("sample-node.dcf", (Before, Limited)), Token);
        ProjectRules rules = new ProjectRulesResolver(new FixedLoader(Path.Join(_root, "edsdcf-check.json"), projectJson)).Resolve(dcf.FilePath);

        DocumentCheck check = DocumentChecker.Check(dcf, _service, new SourceValidationOptions(CheckDataSheet: true), rules);

        check.Findings.Where(f => f.ObjectIndex == 0x1017).Select(f => f.Code).Should().Equal(expected);
    }

    [Fact]
    public async Task A_list_value_outside_the_limits_of_both_files_is_reported_once()
    {
        const string List = "SupportedObjects=1\n1=0x2000\n";
        const string Longer = """
            SupportedObjects=2
            1=0x2000
            2=0x2001

            [2001]
            ParameterName=List
            ObjectType=0x8
            DataType=0x0005
            AccessType=rw
            DefaultValue=1
            LowLimit=0
            HighLimit=50
            PDOMapping=0
            CompactSubObj=3

            """;
        string longer = Longer.ReplaceLineEndings("\n");
        Copy("sample-device.eds", (List, longer));
        string dcf = Copy("sample-node.dcf", (List, longer + "\n[2001Value]\nNrOfEntries=1\n2=60\n"));

        DocumentCheck check = await CheckAsync(dcf);

        check.Findings.Where(f => f.Code is "VAL004" or "REF006").Select(f => f.Code).Should().Equal("VAL004");
    }

    [Fact]
    public async Task A_value_outside_the_limits_of_the_configuration_itself_is_reported_once()
    {
        (string, string) limits = ("AccessType=rw\nDefaultValue=0\n", "AccessType=rw\nDefaultValue=0\nLowLimit=0\nHighLimit=100\n");
        Copy("sample-device.eds", limits);

        DocumentCheck check = await CheckAsync(Copy("sample-node.dcf", limits));

        check.Findings.Where(f => f.ObjectIndex == 0x1017).Select(f => f.Code).Should().Equal("VAL004");
    }

    [Fact]
    public async Task The_data_sheet_of_another_device_is_the_only_finding()
    {
        DocumentFinding finding = (await FindAsync([("ProductNumber=0x00000002", "ProductNumber=0x00000003"), ("AccessType=rw\n", "AccessType=ro\n")], []))
            .Should().ContainSingle().Subject;

        (finding.Code, finding.IsError, finding.Location).Should().Be(("REF007", true, "[DeviceInfo] ProductNumber"));
        finding.Line.Should().Be(File.ReadAllLines(Path.Join(_root, "sample-node.dcf")).IndexOf("ProductNumber=0x00000002") + 1);
    }

    [Fact]
    public async Task Another_revision_is_a_warning_and_a_bit_rate_the_device_lacks_an_error()
    {
        DocumentFinding[] findings = await FindAsync([("RevisionNumber=0x00010002", "RevisionNumber=0x00020000"), ("BaudRate_250=1", "BaudRate_250=0")], []);

        findings.Select(f => (f.Code, f.IsError, f.Location)).Should().BeEquivalentTo(
        [
            ("REF008", false, "[DeviceInfo] RevisionNumber"),
            ("REF009", true, "[DeviceComissioning] Baudrate"),
        ]);
        findings.Should().OnlyContain(f => f.Line != null);
    }

    [Fact]
    public async Task Objects_of_a_modular_device_may_come_from_its_modules()
    {
        DeviceDocument eds = await _service.OpenAsync(Copy("sample-device.eds", ("[6000]\n", "[6001]\n"), ("2=0x6000", "2=0x6001")), Token);
        DeviceDocument dcf = await _service.OpenAsync(Copy("sample-node.dcf"), Token);
        eds.DataSheet!.SupportedModules.Add(new EdsDcfNet.Models.ModuleInfo { ModuleNumber = 1 });

        Find(dcf, eds).Select(f => f.Code).Should().NotContain("REF001");
    }

    [Fact]
    public async Task Objects_with_an_index_for_dynamic_channels_may_be_missing_in_the_data_sheet()
    {
        DeviceDocument eds = await _service.OpenAsync(Copy("sample-device.eds"), Token);
        DeviceDocument dcf = await _service.OpenAsync(Copy("sample-node.dcf"), Token);
        foreach (ushort index in new ushort[] { 0x5FF0, 0xA000, 0xB000 })
        {
            ObjectStructure.AddObject(dcf, ObjectStructure.CreateObject(index, "Added", 7, 5)).Apply();
        }

        Unknown().Should().Equal(0x5FF0, 0xA000, 0xB000);

        eds.DataSheet!.DynamicChannels = new DynamicChannels();
        Unknown().Should().Equal([0x5FF0, 0xA000, 0xB000], "no segment is described");

        eds.DataSheet.DynamicChannels.Segments.Add(new DynamicChannelSegment());
        Unknown().Should().Equal(0x5FF0, 0xB000);

        IEnumerable<ushort?> Unknown() => Find(dcf, eds).Where(f => f.Code == "REF001").Select(f => f.ObjectIndex).Order();
    }

    [Fact]
    public async Task Many_missing_objects_are_counted_after_the_first_ones()
    {
        (string xdc, _) = await WriteXmlPairAsync(xdd: d =>
        {
            for (ushort index = 0x3000; index < 0x3020; index++)
            {
                d.ObjectDictionary.Objects[index] = new CanOpenObject { Index = index, ParameterName = "Added", ObjectType = 7, DataType = 5, AccessType = AccessType.ReadWrite };
            }
        });

        DocumentFinding finding = (await CheckAsync(xdc)).Findings.Should().ContainSingle(f => f.Origin == FindingOrigin.DataSheet).Subject;

        finding.Message.Should().StartWith("Objects of node.xdd are missing in the XDC: 3000, ").And.MatchRegex(@" and \d+ more\.$");
    }

    [Fact]
    public async Task What_the_configuration_does_not_state_about_the_node_is_not_compared()
    {
        const string Limits = "AccessType=rw\nDefaultValue=0\n";
        (string, string)[] eds = [("BaudRate_250=1", "BaudRate_250=0"), (Limits, Limits + "LowLimit=0\nHighLimit=100\n")];
        string text = File.ReadAllText(TestFiles.PathOf("sample-node.dcf")).ReplaceLineEndings("\n");
        string rate = text.Split('\n').Single(l => l.StartsWith("Baudrate=", StringComparison.OrdinalIgnoreCase));
        string node = text.Split('\n').Single(l => l.StartsWith("NodeID=", StringComparison.OrdinalIgnoreCase));

        (await FindAsync(eds, [("ParameterValue=500", "ParameterValue=$NODEID+500")])).Select(f => f.Code)
            .Should().BeEquivalentTo("REF009", "REF006");

        // The reader puts 250 kbit/s and node 1 in the place of what is missing here.
        (await FindAsync(eds, [("ParameterValue=500", "ParameterValue=$NODEID+500"), (rate + "\n", ""), (node + "\n", "")])).Should().BeEmpty();
        (await FindAsync(eds, [("ParameterValue=500", "ParameterValue=$NODEID+500"), (rate, "Baudrate="), (node, "NodeID=")])).Should().BeEmpty();
    }

    [Theory]
    [InlineData("0xFF", "0xFFFFF")]
    [InlineData("256", "70000")]
    [InlineData("bogus", "fast")]
    [InlineData("-5", "-250")]
    [InlineData("5 ; valve", "250 ; kbit/s")]
    [InlineData("0x-1", "0x-1")]
    [InlineData("$NODEID", "$NODEID")]
    public async Task A_node_id_or_bit_rate_the_reader_cannot_take_is_not_compared(string nodeId, string bitRate)
    {
        const string Limits = "AccessType=rw\nDefaultValue=0\n";
        DeviceDocument eds = await _service.OpenAsync(Copy("sample-device.eds", ("BaudRate_250=1", "BaudRate_250=0"), (Limits, Limits + "LowLimit=0\nHighLimit=100\n")), Token);
        DeviceDocument dcf = await _service.OpenAsync(Copy("sample-node.dcf", ("ParameterValue=500", "ParameterValue=$NODEID+500")), Token);
        string text = string.Join('\n', _service.GetSourceText(dcf)!.Split('\n').Select(line => line.Split('=')[0].ToUpperInvariant() switch
        {
            "NODEID" => "NodeID=" + nodeId,
            "BAUDRATE" => "Baudrate=" + bitRate,
            _ => line,
        }));

        Find(dcf, eds, text).Should().BeEmpty();
        Find(dcf, eds).Should().HaveCount(2, "the file itself states both");
    }

    [Fact]
    public async Task Numbers_and_bit_rates_nobody_stated_contradict_nothing()
    {
        DeviceDocument eds = await _service.OpenAsync(Copy("sample-device.eds"), Token);
        DeviceDocument dcf = await _service.OpenAsync(Copy("sample-node.dcf"), Token);
        eds.DeviceInfo.SupportedBaudRates = new BaudRates();
        (eds.DeviceInfo.VendorNumber, eds.DeviceInfo.RevisionNumber) = (0, 0);
        Find(dcf, eds).Should().BeEmpty();

        eds.DeviceInfo.SupportedBaudRates.BaudRate10 = true;
        (eds.DeviceInfo.VendorNumber, eds.DeviceInfo.RevisionNumber) = (9, 9);
        (dcf.DeviceInfo.VendorNumber, dcf.DeviceInfo.RevisionNumber) = (0, 0);
        dcf.Commissioning!.Baudrate = 0;
        dcf.Commissioning.NodeId = 0;
        Find(dcf, eds).Should().BeEmpty();
    }

    [Fact]
    public async Task The_right_spelling_of_the_commissioning_section_is_found_too()
    {
        DocumentFinding finding = (await FindAsync([("BaudRate_250=1", "BaudRate_250=0")], [("[DeviceComissioning]", "[DeviceCommissioning]")])).Should().ContainSingle().Subject;

        (finding.Location, finding.Line is not null).Should().Be(("[DeviceCommissioning] Baudrate", true));
    }

    [Fact]
    public async Task Every_way_an_object_can_differ_is_reported_under_its_rule()
    {
        DeviceDocument eds = await _service.OpenAsync(Copy("sample-device.eds"), Token);
        DeviceDocument dcf = await _service.OpenAsync(Copy("sample-node.dcf"), Token);
        CanOpenObject described = eds.ObjectDictionary.Objects[0x2000];
        described.ObjectType = 2;
        described.PdoMapping = !described.PdoMapping;
        described.LowLimit = "-5";
        described.ParameterName = "Another name";

        IReadOnlyList<DocumentFinding> findings = Find(dcf, eds);

        findings.Select(f => f.Code).Should().BeEquivalentTo("REF003", "REF004", "REF005");
        findings.Should().OnlyContain(f => f.ObjectIndex == 0x2000 && !f.Message.Contains("name", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(6, 6, true)]
    [InlineData(6, 7, false)]
    [InlineData(6, null, false)]
    [InlineData(null, 6, false)]
    [InlineData(null, null, false)]
    public async Task A_value_is_held_against_the_limits_only_when_both_state_the_same_type(int? type, int? typeInEds, bool isReported)
    {
        DeviceDocument eds = await _service.OpenAsync(Copy("sample-device.eds"), Token);
        DeviceDocument dcf = await _service.OpenAsync(Copy("sample-node.dcf"), Token);
        dcf.ObjectDictionary.Objects[0x1017].DataType = (ushort?)type;
        CanOpenObject described = eds.ObjectDictionary.Objects[0x1017];
        (described.DataType, described.LowLimit, described.HighLimit) = ((ushort?)typeInEds, "0", "100");

        Find(dcf, eds).Any(f => f.Code == "REF006").Should().Be(isReported);
    }

    [Fact]
    public async Task A_report_of_a_single_document_needs_no_rules_and_no_resolver()
    {
        string eds = Copy("sample-device.eds");
        DeviceDocument dcf = await _service.OpenAsync(Copy("sample-node.dcf"), Token);

        DocumentChecker.CreateReport(dcf, _service, SourceValidationOptions.All, "1.0", Now).DataSheetPath.Should().Be(eds);
    }

    [Fact]
    public async Task A_document_without_a_file_has_nothing_to_look_for()
    {
        DeviceDocument eds = await _service.OpenAsync(Copy("sample-device.eds"), Token);

        new DataSheetResolver().Resolve(_service.CreateConfiguration(eds, new DcfOptions(5, 250))).Should().Be(DataSheetReference.NotApplicable);
    }

    [Fact]
    public async Task A_file_that_cannot_be_the_data_sheet_is_not_found()
    {
        DeviceDocument dcf = await _service.OpenAsync(Copy("sample-node.dcf"), Token);
        File.WriteAllText(Path.Join(_root, "notes.txt"), "text");
        dcf.FileInfo.LastEds = "notes.txt";
        new DataSheetResolver().Resolve(dcf).Status.Should().Be(DataSheetStatus.NotFound);

        dcf.FileInfo.LastEds = null!;
        new DataSheetResolver().Resolve(dcf).Status.Should().Be(DataSheetStatus.NotNamed);

        new DataSheetResolver().Resolve(dcf, chosenPath: Path.Join(_root, "gone.eds"))
            .Should().Be(new DataSheetReference(DataSheetStatus.NotFound, "gone.eds", IsChosen: true));
    }

    [Fact]
    public async Task A_folder_that_is_gone_is_said_and_does_not_throw()
    {
        string folder = Path.Join(_root, "removed");
        Directory.CreateDirectory(folder);
        File.Move(Copy("sample-node.dcf"), Path.Join(folder, "sample-node.dcf"));
        DeviceDocument dcf = await _service.OpenAsync(Path.Join(folder, "sample-node.dcf"), Token);
        Directory.Delete(folder, recursive: true);

        DataSheetReference reference = new DataSheetResolver().Resolve(dcf);

        (reference.Status, reference.FileName).Should().Be((DataSheetStatus.Unreadable, "sample-device.eds"));
        reference.Error.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Without_the_data_sheet_the_check_says_why_and_finds_nothing()
    {
        string dcf = Copy("sample-node.dcf");
        DocumentCheck missing = await CheckAsync(dcf);
        missing.DataSheet.Should().Be(new DataSheetReference(DataSheetStatus.NotFound, "sample-device.eds"));
        missing.Findings.Should().NotContain(f => f.Origin == FindingOrigin.DataSheet);

        File.WriteAllText(Path.Join(_root, "sample-device.eds"), "this is no EDS");
        DocumentCheck broken = await CheckAsync(dcf);
        broken.DataSheet.Status.Should().Be(DataSheetStatus.Unreadable);
        broken.DataSheet.Error.Should().NotBeNullOrEmpty();

        (await CheckAsync(dcf, isOn: false)).DataSheet.Status.Should().Be(DataSheetStatus.SwitchedOff);
        (await CheckAsync(Copy("sample-node.dcf", ("LastEDS=sample-device.eds", "LastEDS=")))).DataSheet.Status.Should().Be(DataSheetStatus.NotNamed);
        (await CheckAsync(Copy("sample-device.eds"))).DataSheet.Status.Should().Be(DataSheetStatus.NotApplicable);
    }

    [Theory]
    [InlineData(@"C:\devices\sample-device.eds")]
    [InlineData("../elsewhere/sample-device.eds")]
    [InlineData("SAMPLE-DEVICE.EDS")]
    public async Task Only_the_file_name_of_LastEDS_counts_in_any_case(string lastEds)
    {
        string eds = Copy("sample-device.eds");

        DocumentCheck check = await CheckAsync(Copy("sample-node.dcf", ("LastEDS=sample-device.eds", "LastEDS=" + lastEds)));

        check.DataSheet.Status.Should().Be(DataSheetStatus.Applied);
        File.Exists(check.DataSheet.Path).Should().BeTrue();
        Path.GetDirectoryName(check.DataSheet.Path).Should().Be(Path.GetDirectoryName(eds));
    }

    [Fact]
    public async Task A_path_in_LastEDS_is_not_followed()
    {
        Directory.CreateDirectory(Path.Join(_root, "elsewhere"));
        File.Move(Copy("sample-device.eds"), Path.Join(_root, "elsewhere", "sample-device.eds"));

        DocumentCheck check = await CheckAsync(Copy("sample-node.dcf", ("LastEDS=sample-device.eds", "LastEDS=elsewhere/sample-device.eds")));

        check.DataSheet.Status.Should().Be(DataSheetStatus.NotFound);
    }

    [Fact]
    public async Task The_data_sheet_is_read_again_only_when_it_changed()
    {
        string eds = Copy("sample-device.eds");
        DeviceDocument dcf = await _service.OpenAsync(Copy("sample-node.dcf"), Token);
        var resolver = new DataSheetResolver();

        DeviceDocument? first = resolver.Resolve(dcf).DataSheet;
        resolver.Resolve(dcf).DataSheet.Should().BeSameAs(first);

        File.AppendAllText(eds, "\n; changed\n");
        resolver.Resolve(dcf).DataSheet.Should().NotBeNull().And.NotBeSameAs(first);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_data_sheet_that_changed_without_another_time_or_length_is_read_again(bool isXml)
    {
        (string configuration, string sheet) = isXml ? await WriteXmlPairAsync() : (Copy("sample-node.dcf"), Copy("sample-device.eds"));
        DeviceDocument document = await _service.OpenAsync(configuration, Token);
        var resolver = new DataSheetResolver();
        DeviceDocument first = resolver.Resolve(document).DataSheet!;
        DateTime written = File.GetLastWriteTimeUtc(sheet);
        string text = await File.ReadAllTextAsync(sheet, Token), name = first.DeviceInfo.ProductName;

        await File.WriteAllTextAsync(sheet, text.Replace(name, new string('X', name.Length), StringComparison.Ordinal), Token);
        File.SetLastWriteTimeUtc(sheet, written);

        resolver.Resolve(document).DataSheet!.DeviceInfo.ProductName.Should().Be(new string('X', name.Length));
    }

    [Fact]
    public async Task A_data_sheet_that_was_locked_is_read_at_the_next_check()
    {
        string eds = Copy("sample-device.eds");
        DeviceDocument dcf = await _service.OpenAsync(Copy("sample-node.dcf"), Token);
        var resolver = new DataSheetResolver();

        using (new FileStream(eds, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            resolver.Resolve(dcf).Status.Should().Be(DataSheetStatus.Unreadable);
        }

        resolver.Resolve(dcf).Status.Should().Be(DataSheetStatus.Applied, "the file is the same, but it can be read now");
    }

    // The XDC and XDD of the sample pair, with changes to their models before they are written.
    private async Task<(string Xdc, string Xdd)> WriteXmlPairAsync(Action<DeviceDocument>? xdc = null, Action<DeviceDocument>? xdd = null, string xddName = "node.xdd")
    {
        DeviceDocument configuration = _service.Convert(await _service.OpenAsync(TestFiles.PathOf("sample-node.dcf"), Token)).Document;
        DeviceDocument description = _service.Convert(await _service.OpenAsync(TestFiles.PathOf("sample-device.eds"), Token)).Document;
        xdc?.Invoke(configuration);
        xdd?.Invoke(description);
        return (
            (await _service.SaveAsync(configuration, Path.Join(_root, "node.xdc"), Token)).FilePath!,
            (await _service.SaveAsync(description, Path.Join(_root, xddName), Token)).FilePath!);
    }

    [Fact]
    public async Task An_xdc_that_fits_the_xdd_of_its_name_has_no_findings()
    {
        (string xdc, string xdd) = await WriteXmlPairAsync(xddName: "NODE.xdd");

        DocumentCheck check = await CheckAsync(xdc);

        (check.DataSheet.Status, check.DataSheet.IsXml).Should().Be((DataSheetStatus.Applied, true));
        check.DataSheet.Path.Should().BeEquivalentTo(xdd, "Windows and macOS find the file under either spelling");
        check.Findings.Where(f => f.Origin == FindingOrigin.DataSheet).Should().BeEmpty();
    }

    [Theory]
    [InlineData("REF007", "DeviceInfo.VendorNumber", "<co:vendorID>")]
    [InlineData("REF009", "DeviceCommissioning.Baudrate", "actualBaudRate=")]
    public async Task A_finding_of_an_xdc_beside_its_objects_names_its_line_but_no_ini_section(string code, string location, string onLine)
    {
        (string xdc, _) = await WriteXmlPairAsync(xdd: d =>
        {
            if (code == "REF007")
            {
                d.DeviceInfo.VendorNumber++;
            }
            else
            {
                d.DeviceInfo.SupportedBaudRates = new BaudRates { BaudRate10 = true };
            }
        });

        DocumentFinding finding = (await CheckAsync(xdc)).Findings.Should().ContainSingle(f => f.Origin == FindingOrigin.DataSheet).Subject;

        (finding.Code, finding.Location, finding.Path).Should().Be((code, location, location));
        (finding.Section, finding.Key).Should().Be((null, null));
        (await File.ReadAllLinesAsync(xdc, Token))[finding.Line!.Value - 1].Should().Contain(onLine);
    }

    [Fact]
    public async Task An_xdc_is_held_against_its_xdd_like_a_dcf_against_its_eds()
    {
        (string xdc, _) = await WriteXmlPairAsync(xdd: d =>
        {
            CanOpenObject heartbeat = d.ObjectDictionary.Objects[0x1017];
            (heartbeat.LowLimit, heartbeat.HighLimit) = ("0", "100");
            d.ObjectDictionary.Objects[0x6000].DataType = 0x0007;
        });

        DocumentCheck check = await CheckAsync(xdc);

        DocumentFinding[] findings = [.. check.Findings.Where(f => f.Origin == FindingOrigin.DataSheet)];
        findings.Select(f => (f.Code, f.Location, f.IsXml)).Should().BeEquivalentTo(
            [("REF006", "0x1017", true), ("REF003", "0x6000", true)]);
        findings.Should().OnlyContain(f => f.Message.Contains("node.xdd"));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "severity": { "VAL004": "warning" } }""")]
    [InlineData("""{ "severity": { "VAL004": "none" } }""")]
    public async Task An_xdc_value_outside_the_limits_of_both_files_is_an_error_whatever_the_project_says_of_VAL004(string projectJson)
    {
        static void Limit(DeviceDocument d) => (d.ObjectDictionary.Objects[0x1017].LowLimit, d.ObjectDictionary.Objects[0x1017].HighLimit) = ("0", "100");
        (string xdc, _) = await WriteXmlPairAsync(Limit, Limit);

        DeviceDocument document = await _service.OpenAsync(xdc, Token);
        ProjectRules rules = new ProjectRulesResolver(new FixedLoader(Path.Join(_root, "edsdcf-check.json"), projectJson)).Resolve(document.FilePath);

        DocumentCheck check = DocumentChecker.Check(document, _service, new SourceValidationOptions(CheckDataSheet: true), rules);

        DocumentFinding finding = check.Findings.Where(f => f.ObjectIndex == 0x1017).Should().ContainSingle().Subject;
        (finding.Code, finding.IsError).Should().Be(("REF006", true));
    }

    [Fact]
    public async Task An_xdc_without_an_xdd_of_its_name_is_not_checked_and_a_chosen_one_is_used()
    {
        (string xdc, string xdd) = await WriteXmlPairAsync(xddName: "device.xdd");
        DeviceDocument document = await _service.OpenAsync(xdc, Token);

        new DataSheetResolver().Resolve(document).Should().Be(new DataSheetReference(DataSheetStatus.NotFound, "node.xdd", IsXml: true));
        new DataSheetResolver().Resolve(document, chosenPath: xdd).Status.Should().Be(DataSheetStatus.Applied);

        File.WriteAllText(xdd, "<broken");
        new DataSheetResolver().Resolve(document, chosenPath: xdd).Status.Should().Be(DataSheetStatus.Unreadable);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_folder_run_never_uses_an_excluded_data_sheet_even_as_a_reference(bool xml)
    {
        (string node, string sheet) = xml
            ? await WriteXmlPairAsync()
            : (Copy("sample-node.dcf"), Copy("sample-device.eds", ("AccessType=rw\n", "AccessType=ro\n")));
        File.WriteAllText(Path.Join(_root, "edsdcf-check.json"), """{ "exclude": [ "sample-device.eds", "node.xdd" ] }""");

        var validator = new FolderValidator(_service);
        FolderListing listing = await validator.ListAsync(_root, Token);
        List<FolderFileResult> results = [];
        await foreach (FolderFileResult result in validator.ValidateAsync(listing, SourceValidationOptions.All, "1.0", Now, Token))
        {
            results.Add(result);
        }

        results.Single(r => r.Format == (xml ? DeviceDescriptionFormat.Xdd : DeviceDescriptionFormat.Eds)).IsExcluded.Should().BeTrue();
        ValidationReport report = results.Single(r => r.Format == (xml ? DeviceDescriptionFormat.Xdc : DeviceDescriptionFormat.Dcf)).Report!;
        report.DataSheetPath.Should().BeNull();
        report.Findings.Should().NotContain(f => f.Code.StartsWith("REF", StringComparison.Ordinal));
        (await CheckAsync(node)).DataSheet.CheckedPath.Should().Be(sheet);
    }

    [Fact]
    public async Task A_folder_run_and_the_reports_say_what_was_checked()
    {
        string eds = Copy("sample-device.eds", ("AccessType=rw\n", "AccessType=ro\n"));
        Copy("sample-node.dcf");
        var validator = new FolderValidator(_service);
        FolderListing listing = await validator.ListAsync(_root, Token);
        List<FolderFileResult> results = [];
        await foreach (FolderFileResult result in validator.ValidateAsync(listing, SourceValidationOptions.All, "1.0", Now, Token))
        {
            results.Add(result);
        }

        ValidationReport report = results.Single(r => r.Format == DeviceDescriptionFormat.Dcf).Report!;

        report.DataSheetPath.Should().Be(eds);
        report.ChecksRun.Should().Contain("EDS (sample-device.eds)");
        ReportFinding finding = report.Findings.Single(f => f.Code == "REF004");
        finding.RuleTitle.Should().NotBeNullOrEmpty();
        ReportFormats.Render(report, ReportFormat.Json).Should().Contain("\"origin\": \"datasheet\"").And.Contain("\"dataSheet\": true").And.Contain("\"dataSheetPath\"");
        ReportFormats.Render(report, ReportFormat.Sarif).Should().Contain("REF004").And.Contain("\"dataSheetPath\"");
        results.Single(r => r.Format == DeviceDescriptionFormat.Eds).Report!.DataSheetPath.Should().BeNull();
    }

    [Fact]
    public void The_severities_are_those_the_check_has_always_had()
        => CanOpenValidationRuleCatalog.All.Where(r => r.Id.StartsWith("REF", StringComparison.Ordinal))
            .Where(r => r.DefaultSeverity == IniValidationSeverity.Error).Select(r => r.Id)
            .Should().BeEquivalentTo("REF001", "REF003", "REF006", "REF007", "REF009");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_project_configuration_sets_the_severity_of_these_rules(bool xml)
    {
        string node = xml
            ? (await WriteXmlPairAsync(xdd: d => d.ObjectDictionary.Objects[0x6000].DataType = 0x0007)).Xdc
            : Copy("sample-node.dcf");
        Copy("sample-device.eds", ("ParameterName=Status Word\nObjectType=0x7\nDataType=0x0006", "ParameterName=Status Word\nObjectType=0x7\nDataType=0x0007"));
        DeviceDocument document = await _service.OpenAsync(node, Token);

        Check("""{ "severity": { "REF003": "warning" } }""").Should().ContainSingle().Which.IsError.Should().BeFalse();
        Check("""{ "severity": { "REF003": "none" } }""").Should().BeEmpty();

        DocumentFinding[] Check(string json) => [.. DocumentChecker.Check(
                document, _service, new SourceValidationOptions(CheckDataSheet: true),
                new ProjectRulesResolver(new FixedLoader(Path.Join(_root, "edsdcf-check.json"), json)).Resolve(document.FilePath))
            .Findings.Where(f => f.Origin == FindingOrigin.DataSheet)];
    }

    [Fact]
    public async Task An_xdc_the_rules_cannot_read_is_said_to_be_unchecked()
    {
        (string xdc, _) = await WriteXmlPairAsync();
        DeviceDocument document = await _service.OpenAsync(xdc, Token);
        document.ObjectDictionary.Objects[0x1017].ParameterName = "Two\nlines";

        DocumentCheck check = DocumentChecker.Check(document, _service, new SourceValidationOptions(CheckDataSheet: true));

        (check.DataSheet.Status, check.DataSheet.CheckedPath).Should().Be((DataSheetStatus.NotCheckable, null));
        check.Analysis.IsProfileReadable.Should().BeTrue("the profile check was not asked for");
    }

    [Fact]
    public async Task A_configuration_without_text_is_said_to_be_unchecked()
    {
        DeviceDocument eds = await _service.OpenAsync(Copy("sample-device.eds"), Token);
        DeviceDocument dcf = await _service.OpenAsync(Copy("sample-node.dcf"), Token);

        DocumentCheck check = DocumentChecker.CheckText(
            dcf, _service, null, new SourceValidationOptions(CheckDataSheet: true), ProjectRules.None,
            dataSheet: new DataSheetReference(DataSheetStatus.Applied, eds.FileName, eds.FilePath, DataSheet: eds));

        (check.DataSheet.Status, check.DataSheet.CheckedPath).Should().Be((DataSheetStatus.NotCheckable, null));
    }
}

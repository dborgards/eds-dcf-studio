using EdsDcfNet.Models;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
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
        DocumentFinding finding = (await FindAsync([("[6000]\n", "[6001]\n"), ("2=0x6000", "2=0x6001")], [])).Single(f => f.Code == DataSheetCheck.UnknownObject);

        finding.IsError.Should().BeTrue();
        finding.ObjectIndex.Should().Be(0x6000);
        finding.Location.Should().Be("0x6000");
        finding.Line.Should().Be(File.ReadAllLines(Path.Join(_root, "sample-node.dcf")).IndexOf("[6000]") + 1);
        finding.Message.Should().Be("0x6000 is not in sample-device.eds.");
    }

    [Fact]
    public async Task Objects_the_configuration_lacks_are_one_warning()
    {
        DocumentFinding finding = (await FindAsync([], [("[6000]\n", "[6001]\n"), ("2=0x6000", "2=0x6001")])).Single(f => f.Code == DataSheetCheck.MissingObject);

        finding.IsError.Should().BeFalse();
        finding.ObjectIndex.Should().BeNull();
        finding.Message.Should().Be("In sample-device.eds, but not in the DCF: 0x6000.");
    }

    [Fact]
    public async Task Missing_sub_objects_are_reported_at_their_object()
    {
        DocumentFinding finding = (await FindAsync([], [("[1018sub2]\n", "[1018sub3]\n")])).Single(f => f.Code == DataSheetCheck.MissingObject);

        finding.ObjectIndex.Should().Be(0x1018);
        finding.Message.Should().Contain("0x1018:02");
    }

    [Fact]
    public async Task Another_data_type_is_an_error()
    {
        DocumentFinding finding = (await FindAsync([("ParameterName=Status Word\nObjectType=0x7\nDataType=0x0006", "ParameterName=Status Word\nObjectType=0x7\nDataType=0x0007")], []))
            .Should().ContainSingle().Subject;

        (finding.Code, finding.IsError, finding.Location).Should().Be((DataSheetCheck.OtherType, true, "0x6000"));
        finding.Message.Should().Be("DataType is UNSIGNED16, but UNSIGNED32 in sample-device.eds.");
    }

    [Fact]
    public async Task Another_access_type_is_a_warning()
    {
        DocumentFinding finding = (await FindAsync([("AccessType=rw\n", "AccessType=ro\n")], [])).Should().ContainSingle().Subject;

        (finding.Code, finding.IsError, finding.Location).Should().Be((DataSheetCheck.OtherAccess, false, "0x1017"));
    }

    [Fact]
    public async Task Another_default_and_other_limits_are_one_warning()
    {
        DocumentFinding finding = (await FindAsync([("DefaultValue=0\nLowLimit=-1000\nHighLimit=1000", "DefaultValue=5\nLowLimit=-1000\nHighLimit=500")], []))
            .Should().ContainSingle().Subject;

        (finding.Code, finding.IsError, finding.Location).Should().Be((DataSheetCheck.OtherValues, false, "0x2000"));
        finding.Message.Should().Be("DefaultValue is 0, but 5; HighLimit is 1000, but 500 in sample-device.eds.");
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
            .Should().ContainSingle().Which.Code.Should().Be(DataSheetCheck.OtherValues);
    }

    [Fact]
    public async Task A_configured_value_outside_the_limits_of_the_data_sheet_is_an_error()
    {
        // The DCF states no limits, so nothing in it shows that 500 is too much.
        DocumentFinding finding = (await FindAsync(
            [("AccessType=rw\nDefaultValue=0\n", "AccessType=rw\nDefaultValue=0\nLowLimit=0\nHighLimit=100\n")], [])).Should().ContainSingle().Subject;

        (finding.Code, finding.IsError, finding.Location).Should().Be((DataSheetCheck.OutsideLimits, true, "0x1017"));
        finding.Message.Should().Be("ParameterValue 500 is outside 0 … 100, the range in sample-device.eds.");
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

        (finding.Code, finding.IsError, finding.Location).Should().Be((DataSheetCheck.OtherDevice, true, "[DeviceInfo] ProductNumber"));
        finding.Line.Should().Be(File.ReadAllLines(Path.Join(_root, "sample-node.dcf")).IndexOf("ProductNumber=0x00000002") + 1);
    }

    [Fact]
    public async Task Another_revision_is_a_warning_and_a_bit_rate_the_device_lacks_an_error()
    {
        DocumentFinding[] findings = await FindAsync([("RevisionNumber=0x00010002", "RevisionNumber=0x00020000"), ("BaudRate_250=1", "BaudRate_250=0")], []);

        findings.Select(f => (f.Code, f.IsError, f.Location)).Should().BeEquivalentTo(
        [
            (DataSheetCheck.OtherRevision, false, "[DeviceInfo] RevisionNumber"),
            (DataSheetCheck.UnsupportedBitRate, true, "[DeviceComissioning] Baudrate"),
        ]);
        findings.Should().OnlyContain(f => f.Line != null);
    }

    [Fact]
    public async Task Objects_of_a_modular_device_may_come_from_its_modules()
    {
        DeviceDocument eds = await _service.OpenAsync(Copy("sample-device.eds", ("[6000]\n", "[6001]\n"), ("2=0x6000", "2=0x6001")), Token);
        DeviceDocument dcf = await _service.OpenAsync(Copy("sample-node.dcf"), Token);
        eds.DataSheet!.SupportedModules.Add(new EdsDcfNet.Models.ModuleInfo { ModuleNumber = 1 });

        DataSheetCheck.Find(dcf, eds, DocumentAnalysis.Empty).Select(f => f.Code).Should().NotContain(DataSheetCheck.UnknownObject);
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
    [InlineData(DataSheetCheck.OtherDevice, "DeviceInfo.VendorNumber")]
    [InlineData(DataSheetCheck.UnsupportedBitRate, "DeviceCommissioning.Baudrate")]
    public async Task A_finding_of_an_xdc_beside_its_objects_names_no_ini_section(string code, string location)
    {
        (string xdc, _) = await WriteXmlPairAsync(xdd: d =>
        {
            if (code == DataSheetCheck.OtherDevice)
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
        (finding.Section, finding.Key, finding.Line).Should().Be((null, null, null));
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
            [(DataSheetCheck.OutsideLimits, "0x1017", true), (DataSheetCheck.OtherType, "0x6000", true)]);
        findings.Should().OnlyContain(f => f.Message.Contains("node.xdd"));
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
        ReportFinding finding = report.Findings.Single(f => f.Code == DataSheetCheck.OtherAccess);
        finding.RuleTitle.Should().NotBeNullOrEmpty();
        ReportFormats.Render(report, ReportFormat.Json).Should().Contain("\"origin\": \"datasheet\"").And.Contain("\"dataSheet\": true").And.Contain("\"dataSheetPath\"");
        ReportFormats.Render(report, ReportFormat.Sarif).Should().Contain(DataSheetCheck.OtherAccess).And.Contain("\"dataSheetPath\"");
        results.Single(r => r.Format == DeviceDescriptionFormat.Eds).Report!.DataSheetPath.Should().BeNull();
    }

    [Fact]
    public void The_codes_are_the_studios_own_and_are_found_in_the_catalogue()
    {
        CanOpenValidationRuleCatalog.All.Should().NotContain(r => r.Id.StartsWith("REF", StringComparison.OrdinalIgnoreCase), "the library would then mean something else by the same code");
        DataSheetCheck.Rules.Select(r => r.Id).Should().OnlyHaveUniqueItems();
        DataSheetCheck.Rules.Should().OnlyContain(r => RuleCatalog.Find(r.Id) == r);
    }
}

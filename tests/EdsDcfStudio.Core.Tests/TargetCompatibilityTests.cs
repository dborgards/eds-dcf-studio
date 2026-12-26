using System.Text.Json;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Core.Tests.Compatibility;

public sealed class TargetCompatibilityTests
{
    private static TargetMatrix Matrix(DeviceDocument doc, bool modified = false)
        => TargetMatrix.Create(doc, modified, "1.2.3", DateTimeOffset.UnixEpoch, f => "Review <tag> & " + f.Code);

    [Fact]
    public void Only_the_measured_feature_of_identical_saved_bytes_can_match()
    {
        string text = Sample.ReplaceLineEndings("\r\n") + "\r\n";
        var doc = DeviceDocument.ForDataSheet("renamed.eds", DeviceDescriptionFormat.Eds,
            CanOpenFile.Eds.ReadString(text), text, SourceEncoding.Utf8);
        var matrix = Matrix(doc);
        matrix.Sha256.Should().Be("f2c97d0730430bc376ccae32baee5c042ea72edebb8eb4f7387d4be0b7a23943");
        matrix.Rows.Should().HaveCount(14);
        matrix.Rows.SelectMany(r => r.Cells).Should().HaveCount(126);
        matrix.Rows.SelectMany(r => r.Cells).Where(c => c.Status == "match").Should().HaveCount(5)
            .And.OnlyContain(c => c.Feature == "Import");
        var stw = matrix.Rows.Single(r => r.Target.Key == "opensyde");
        stw.Target.Version.Should().HaveLength(40);
        stw.Cells[0].Status.Should().Be("risk");
        matrix.Rows.Single(r => r.Target.Key == "stw-opensyde").Cells[0].Status.Should().Be("unknown");
        var edited = Matrix(doc, true);
        edited.Sha256.Should().BeNull();
        edited.Rows.SelectMany(r => r.Cells).Should().NotContain(c => c.Status == "match");
    }

    [Fact]
    public void A_structural_problem_and_a_missing_vendor_verdict_remain_distinct()
    {
        var doc = DeviceDocument.ForNewConfiguration("plant.dcf", new DeviceConfigurationFile());
        var mapping = doc.ObjectDictionary.Objects[0x1382] = new CanOpenObject { Index = 0x1382 };
        mapping.SubObjects[0] = new CanOpenSubObject { SubIndex = 0, ParameterValue = "1" };
        mapping.SubObjects[1] = new CanOpenSubObject { SubIndex = 1, DefaultValue = "0x61200010" };
        var snapshot = Matrix(doc);
        var row = snapshot.Rows.Single(r => r.Target.Key == "siemens-et200sp");
        row.Cells.Single(c => c.Feature == "SRDO").Status.Should().Be("problem");
        var dcf = row.Cells.Single(c => c.Feature == "DCF");
        dcf.Status.Should().Be("unknown");
        dcf.Issues.Should().ContainSingle().Which.Finding.Code.Should().Be("TC203");
        snapshot.Rows.Single(r => r.Target.Key == "objdictgen").Cells.Last().Status.Should().Be("risk");
        mapping.SubObjects[0].ParameterValue = "0";
        row.Cells.Single(c => c.Feature == "SRDO").Issues.Should().ContainSingle();
        Matrix(doc).Rows.SelectMany(r => r.Cells).Should().NotContain(c => c.Status == "problem");
    }

    [Fact]
    public void Exports_keep_the_original_snapshot_and_escape_external_text()
    {
        var doc = DeviceDocument.ForNewDataSheet("pump.eds", new ElectronicDataSheet());
        doc.ObjectDictionary.Objects[0x3322] = new CanOpenObject { Index = 0x3322, ObjectType = CanOpenObjectType.Array, CompactSubObj = 2 };
        var snapshot = Matrix(doc);
        doc.ObjectDictionary.Objects.Clear();
        var html = TargetReportWriter.Html(snapshot);
        html.Should().Contain("Review &lt;tag&gt; &amp; TC104").And.NotContain("<tag>").And.Contain("0x3322")
            .And.Contain(TargetCompatibility.Source).And.Contain("TC-1");
        var markdown = TargetReportWriter.Markdown(snapshot);
        markdown.Should().StartWith("# Target compatibility\n\n- **File:** pump.eds (EDS) · unsaved\n").And.NotContain("\r").And.NotContain("<tag>")
            .And.Contain("\n\n| Target | Import | PDO | SRDO | Compact | Modules | Encoding | REAL32 | Types | DCF |\n| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |\n")
            .And.Contain("Review &lt;tag&gt; &amp; TC104").And.Contain("0x3322").And.Contain(TargetReportWriter.Legend);
        foreach (var row in snapshot.Rows)
        {
            string name = MarkdownReportWriter.Escape(row.Target.Name);
            markdown.Should().Contain($"| {name} | {string.Join(" | ", row.Cells.Select(c => c.Status))} |\n").And.Contain($"\n## {name}\n\n- ");
        }

        using var json = JsonDocument.Parse(TargetReportWriter.Json(snapshot));
        var root = json.RootElement;
        root.GetProperty("schemaVersion").GetInt32().Should().Be(1);
        root.GetProperty("rows").GetArrayLength().Should().Be(14);
        root.GetProperty("unsaved").GetBoolean().Should().BeTrue();
        root.GetProperty("sha256").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("studioVersion").GetString().Should().Be("1.2.3");
        root.GetProperty("source").GetString().Should().Be(TargetCompatibility.Source);
        root.TryGetProperty("filePath", out _).Should().BeFalse();
    }

    private static TargetReport Inspect(DeviceDocument document, string key, bool modified = false)
        => TargetCompatibility.Inspect(document, TargetCompatibility.Targets.Single(t => t.Key == key), modified);

    [Fact]
    public void Only_identical_saved_bytes_have_direct_evidence()
    {
        string text = Sample.ReplaceLineEndings("\r\n") + "\r\n";
        DeviceDocument Open(string input) => DeviceDocument.ForDataSheet("renamed.eds", DeviceDescriptionFormat.Eds,
            CanOpenFile.Eds.ReadString(input), input, SourceEncoding.Utf8);
        var document = Open(text);
        TargetCompatibility.Targets.Should().HaveCount(14).And.OnlyHaveUniqueItems(t => t.Name);
        foreach (var target in TargetCompatibility.Targets)
        {
            var report = TargetCompatibility.Inspect(document, target, false);
            report.Exact.Should().Be(!target.IsVendor);
            report.Evidence.Should().NotBeEmpty();
        }

        Inspect(document, "opensyde").Evidence.Should().ContainSingle()
            .Which.Details.Should().Contain("2000:00.kind");
        Inspect(document, "cankit", true).Exact.Should().BeFalse();
        Inspect(Open(text.ReplaceLineEndings("\n")), "cankit").Exact.Should().BeFalse();
    }

    [Fact]
    public void Vendor_hints_follow_active_slots_and_preserve_the_original()
    {
        var device = DeviceDocument.ForNewDataSheet("sample.eds", new ElectronicDataSheet());
        var objects = device.ObjectDictionary.Objects;
        objects[0x2000] = new CanOpenObject { Index = 0x2000, ObjectType = CanOpenObjectType.Array, CompactSubObj = 2 };
        var mapping = objects[0x1A00] = new CanOpenObject { Index = 0x1A00, ObjectType = CanOpenObjectType.Record };
        mapping.SubObjects[0] = new CanOpenSubObject { SubIndex = 0, DefaultValue = "0" };
        mapping.SubObjects[1] = new CanOpenSubObject { SubIndex = 1, DefaultValue = "0x20000110" };
        Inspect(device, "epec-multitool").Evidence.Should().ContainSingle();
        mapping.SubObjects[0].DefaultValue = "1";
        Inspect(device, "epec-multitool").Evidence.Should().Contain(e => e.Id == "EPEC-002" && e.Details.Contains("@EPEC"));
        Inspect(device, "opensyde").Evidence.Should().Contain(e => e.Id == "compact.eds" && e.Status == "different");
        Inspect(device, "beckhoff-el6751").Evidence.Should().Contain(e => e.Status == "reported" && e.Sources.Contains("sick.com"));
        mapping.SubObjects[1].DefaultValue.Should().Be("0x20000110");
    }

    [Fact]
    public void Examples_respect_format_and_keep_unknowns()
    {
        var dcf = DeviceDocument.ForNewConfiguration("device.dcf", new DeviceConfigurationFile());
        dcf.ObjectDictionary.Objects[0x2000] = new CanOpenObject { Index = 0x2000, ParameterValue = "0" };
        Inspect(dcf, "objdictgen").Evidence.Should().ContainSingle(e => e.Id == "zero.dcf" && e.Status == "import-error");
        foreach (var key in new[] { "siemens-et200sp", "schneider-machine-expert", "beckhoff-el6751" })
        {
            Inspect(dcf, key).Evidence.Should().ContainSingle().Which.Status.Should().Be("unknown");
        }

        var xml = DeviceDocument.ForNewDataSheet("device.xdd", new ElectronicDataSheet(), DeviceDescriptionFormat.Xdd);
        Inspect(xml, "lely").Evidence.Should().BeEmpty();
        var eds = DeviceDocument.ForNewDataSheet("device.eds", new ElectronicDataSheet());
        eds.ObjectDictionary.Objects[0x1381] = new CanOpenObject { Index = 0x1381 };
        eds.ObjectDictionary.Objects[0x2000] = new CanOpenObject { Index = 0x2000, DataType = CanOpenDataType.OctetString };
        eds.ObjectDictionary.Objects[0x2001] = new CanOpenObject { Index = 0x2001, DataType = CanOpenDataType.Domain };
        var examples = Inspect(eds, "python").Evidence;
        examples.Should().Contain(e => e.Id == "srdo.eds" && e.Status == "partial");
        examples.Select(e => e.Id).Should().Contain(["octets.eds", "domain.eds"]);
    }

    // The pinned base.eds fixture, with explicit line endings in the test above.
    [Fact]
    public void The_rule_uses_the_open_address_and_only_the_selected_parser()
    {
        var doc = DeviceDocument.ForNewDataSheet("unrelated.eds", new ElectronicDataSheet());
        var array = doc.ObjectDictionary.Objects[0x3322] = new CanOpenObject
        {
            Index = 0x3322,
            ObjectType = CanOpenObjectType.Array,
            CompactSubObj = 3,
        };
        foreach (var target in new[] { "opensyde", "editor", "objdictgen", "python" })
        {
            Inspect(doc, target).Findings.Should().ContainSingle().Which.Should().Be(
                new ImportFinding("TC104", ImportFindingKind.Risk, "compact.eds", 0x3322));
        }

        foreach (var target in new[] { "stw-opensyde", "cankit", "lely" })
        {
            Inspect(doc, target).Findings.Should().BeEmpty();
        }

        array.CompactSubObj = null;
        Inspect(doc, "opensyde", true).Findings.Should().BeEmpty();
    }

    [Fact]
    public void Default_and_safety_rules_work_at_sub_indices_and_require_specific_features()
    {
        var doc = DeviceDocument.ForNewDataSheet("other.eds", new ElectronicDataSheet());
        var record = doc.ObjectDictionary.Objects[0x4123] = new CanOpenObject { Index = 0x4123, ObjectType = CanOpenObjectType.Record };
        var sub = record.SubObjects[3] = new CanOpenSubObject { SubIndex = 3, DataType = CanOpenDataType.Real32 };
        Inspect(doc, "lely").Findings.Should().BeEmpty();
        sub.DefaultValue = "-0.25";
        Inspect(doc, "lely").Findings.Should().ContainSingle().Which.Should().Be(
            new ImportFinding("TC106", ImportFindingKind.Risk, "real32.eds", 0x4123, 3));
        sub.DataType = CanOpenDataType.VisibleString;
        sub.DefaultValue = "Pump A";
        Inspect(doc, "lely").Findings.Should().ContainSingle().Which.Code.Should().Be("TC107");
        sub.DefaultValue = "\"Pump A\"";
        Inspect(doc, "lely").Findings.Should().BeEmpty();
        sub.InvertedSrad = "0x412304";
        Inspect(doc, "lely").Findings.Should().ContainSingle().Which.Detail.Should().Be("InvertedSRAD");
        Inspect(doc, "objdictgen").Findings.Should().BeEmpty();
        sub.SrdoMapping = true;
        Inspect(doc, "objdictgen").Findings.Should().ContainSingle().Which.Code.Should().Be("TC105");
        Inspect(doc, "python").Findings.Should().BeEmpty();
    }

    [Fact]
    public void The_configured_mapping_count_and_width_override_the_defaults()
    {
        var doc = DeviceDocument.ForNewConfiguration("plant.dcf", new DeviceConfigurationFile());
        var mapping = doc.ObjectDictionary.Objects[0x1382] = new CanOpenObject { Index = 0x1382 };
        mapping.SubObjects[0] = new CanOpenSubObject { SubIndex = 0, DefaultValue = "2", ParameterValue = "0" };
        mapping.SubObjects[1] = new CanOpenSubObject { SubIndex = 1, DefaultValue = "0x61200010" };
        mapping.SubObjects[2] = new CanOpenSubObject { SubIndex = 2, DefaultValue = "0x61210010", ParameterValue = "0x61210008" };
        Inspect(doc, "cankit").Findings.Should().BeEmpty();
        mapping.SubObjects[0].ParameterValue = "1";
        Inspect(doc, "cankit").Findings.Should().ContainSingle().Which.Code.Should().Be("TC001");
        mapping.SubObjects[0].ParameterValue = "2";
        Inspect(doc, "cankit").Findings.Should().ContainSingle().Which.Should().Be(
            new ImportFinding("TC002", ImportFindingKind.Structure, "SRDO", 0x1382, 2, "16 / 8 bit"));
        mapping.SubObjects[2].ParameterValue = null;
        Inspect(doc, "cankit").Findings.Should().BeEmpty();
    }

    [Fact]
    public void Commissioning_requires_a_section_and_vendor_gaps_are_review_only()
    {
        var doc = DeviceDocument.ForConfiguration("device.dcf", DeviceDescriptionFormat.Dcf,
            new DeviceConfigurationFile(), "; [DeviceComissioning]\n[DeviceInfo]\n");
        doc.ObjectDictionary.Objects[0x3000] = new CanOpenObject { Index = 0x3000, CompactSubObj = 1 };
        Inspect(doc, "objdictgen").Findings.Should().BeEmpty();
        Inspect(doc, "siemens-et200sp").Findings.Should().ContainSingle().Which.Should().Be(
            new ImportFinding("TC203", ImportFindingKind.Review, "SIE-003"));
        var actual = DeviceDocument.ForConfiguration("device.dcf", DeviceDescriptionFormat.Dcf,
            new DeviceConfigurationFile(), " [DeviceComissioning]\r\nNodeID=5");
        Inspect(actual, "objdictgen").Findings.Should().ContainSingle().Which.Code.Should().Be("TC108");
        var xml = DeviceDocument.ForNewConfiguration("sample.xdc", new DeviceConfigurationFile(), DeviceDescriptionFormat.Xdc);
        Inspect(xml, "objdictgen").Findings.Should().BeEmpty();
    }

    [Fact]
    public void Encoding_checks_distinguish_a_bom_and_invalid_bytes_from_plain_ascii()
    {
        DeviceDocument Open(string text, SourceEncoding encoding) => DeviceDocument.ForDataSheet("file.eds",
            DeviceDescriptionFormat.Eds, new ElectronicDataSheet(), text, encoding);
        var latin = new SourceEncoding(System.Text.Encoding.Latin1, false);
        Inspect(Open("Pressure", latin), "editor").Findings.Should().BeEmpty();
        Inspect(Open("Öl", latin), "editor").Findings.Should().ContainSingle().Which.Code.Should().Be("TC102");
        Inspect(Open("Öl", SourceEncoding.Utf8), "lely").Findings.Should().BeEmpty();
        var bom = Open("Pressure", new SourceEncoding(System.Text.Encoding.UTF8, true));
        Inspect(bom, "python").Findings.Should().ContainSingle().Which.Code.Should().Be("TC101");
        Inspect(bom, "cankit").Findings.Should().BeEmpty();
    }

    [Fact]
    public void Pdo_rules_ignore_unused_slots_and_follow_the_actual_mapping()
    {
        var doc = DeviceDocument.ForNewDataSheet("pump.eds", new ElectronicDataSheet());
        var objects = doc.ObjectDictionary.Objects;
        var mapping = objects[0x1603] = new CanOpenObject { Index = 0x1603 };
        mapping.SubObjects[0] = new CanOpenSubObject { SubIndex = 0, DefaultValue = "0" };
        mapping.SubObjects[1] = new CanOpenSubObject { SubIndex = 1, DefaultValue = "0x34560310" };
        Inspect(doc, "epec-multitool").Findings.Should().BeEmpty();
        mapping.SubObjects[0].DefaultValue = "1";
        Inspect(doc, "epec-multitool").Findings.Should().ContainSingle().Which.Code.Should().Be("TC003");
        objects[0x3456] = new CanOpenObject { Index = 0x3456, ObjectType = CanOpenObjectType.Array };
        Inspect(doc, "epec-multitool").Findings.Should().ContainSingle().Which.Should().Be(
            new ImportFinding("TC201", ImportFindingKind.Review, "EPEC-002", 0x1603, 1, "0x3456:03"));
        var comm = objects[0x1403] = new CanOpenObject { Index = 0x1403 };
        comm.SubObjects[1] = new CanOpenSubObject { SubIndex = 1, DefaultValue = "$NODEID+0x200" };
        Inspect(doc, "beckhoff-el6751").Findings.Should().ContainSingle().Which.Code.Should().Be("TC202");
        comm.SubObjects[1].DefaultValue = "0x211";
        Inspect(doc, "beckhoff-el6751").Findings.Should().BeEmpty();
    }

    [Fact]
    public void Module_sections_flag_only_failed_imports()
    {
        var sheet = CanOpenFile.Eds.ReadString(Sample + "\n[SupportedModules]\nNrOfEntries=1\n[M1ModuleInfo]\nProductName=Pump\n");
        var doc = DeviceDocument.ForNewDataSheet("pump.eds", sheet);
        Inspect(doc, "lely").Findings.Should().ContainSingle().Which.Code.Should().Be("TC103");
        Inspect(doc, "editor").Findings.Should().BeEmpty();
    }

    private const string Sample = """
        [FileInfo]
        FileName=base.eds
        FileVersion=1
        FileRevision=0
        EDSVersion=4.0
        Description=Synthetic CANopen interoperability probe
        CreationTime=12:00PM
        CreationDate=12-25-2026
        CreatedBy=busandtrace

        [DeviceInfo]
        VendorName=busandtrace
        VendorNumber=0
        ProductName=Interop probe
        ProductNumber=1
        RevisionNumber=1
        OrderCode=TEST
        BaudRate_10=0
        BaudRate_20=0
        BaudRate_50=0
        BaudRate_125=1
        BaudRate_250=1
        BaudRate_500=0
        BaudRate_800=0
        BaudRate_1000=0
        SimpleBootUpMaster=0
        SimpleBootUpSlave=1
        Granularity=8
        DynamicChannelsSupported=0
        GroupMessaging=0
        NrOfRXPDO=0
        NrOfTXPDO=0
        LSS_Supported=0

        [MandatoryObjects]
        SupportedObjects=3
        1=0x1000
        2=0x1001
        3=0x1018

        [OptionalObjects]
        SupportedObjects=0

        [ManufacturerObjects]
        SupportedObjects=1
        1=0x2000

        [1000]
        ParameterName=Device type
        ObjectType=0x7
        DataType=0x0007
        AccessType=ro
        DefaultValue=0
        PDOMapping=0

        [1001]
        ParameterName=Error register
        ObjectType=0x7
        DataType=0x0005
        AccessType=ro
        DefaultValue=0
        PDOMapping=0

        [1018]
        ParameterName=Identity object
        ObjectType=0x9
        SubNumber=2

        [1018sub0]
        ParameterName=Highest sub-index supported
        ObjectType=0x7
        DataType=0x0005
        AccessType=ro
        DefaultValue=1
        PDOMapping=0

        [1018sub1]
        ParameterName=Vendor ID
        ObjectType=0x7
        DataType=0x0007
        AccessType=ro
        DefaultValue=0
        PDOMapping=0

        [2000]
        ParameterName=Pressure
        ObjectType=0x7
        DataType=0x0006
        AccessType=rw
        DefaultValue=42
        PDOMapping=0
        """;
}

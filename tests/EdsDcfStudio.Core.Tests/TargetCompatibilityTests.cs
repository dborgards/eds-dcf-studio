using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Tests.Compatibility;

public sealed class TargetCompatibilityTests
{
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

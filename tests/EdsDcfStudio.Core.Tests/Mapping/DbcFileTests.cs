using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Core.Tests.Mapping;

public sealed class DbcFileTests
{
    private static ElectronicDataSheet Drive() => CanOpenFile.Eds.ReadFile(Path.Join(AppContext.BaseDirectory, "TestData", "pdo-drive.eds"));

    private static DbcFile Export(ElectronicDataSheet sheet, byte nodeId = 5)
        => new(DeviceDocument.ForNewDataSheet("drive.eds", sheet), nodeId, "EdsDcf Studio 1.6.0");

    private static CanOpenObject Variable(ushort index, string name, ushort dataType)
        => new() { Index = index, ObjectType = CanOpenObjectType.Var, ParameterName = name, DataType = dataType, AccessType = AccessType.ReadWrite, PdoMapping = true };

    private static CanOpenObject Record(ushort index, params string[] values)
    {
        CanOpenObject record = new() { Index = index, ObjectType = CanOpenObjectType.Record, ParameterName = "Parameter" };
        for (byte i = 0; i < values.Length; i++)
        {
            record.SubObjects[i] = new CanOpenSubObject { SubIndex = i, ParameterName = "Entry", DataType = CanOpenDataType.Unsigned32, DefaultValue = values[i] };
        }

        return record;
    }

    // A device with one TPDO that maps the objects one after the other.
    private static ElectronicDataSheet Device(string cobId, string[] mapping, params CanOpenObject[] objects)
    {
        ElectronicDataSheet sheet = new();
        sheet.DeviceInfo.ProductName = "Sensor";
        foreach (CanOpenObject item in objects.Concat([
            Record(0x1800, "2", cobId, "255"), Record(0x1A00, [mapping.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), .. mapping])]))
        {
            sheet.ObjectDictionary.Objects[item.Index] = item;
        }

        return sheet;
    }

    [Fact]
    public void Every_PDO_in_use_is_a_message_with_its_objects_as_signals()
    {
        DbcFile file = Export(Drive());

        file.NodeId.Should().Be(5);
        string[] lines = file.Text.Split("\r\n");
        lines.Should().Contain([
            "BU_: Sample_Drive_5",
            "BO_ 517 Sample_Drive_5_RPDO1: 6 Vector__XXX",
            " SG_ Controlword_6040_00 : 0|16@1+ (1,0) [0|0] \"\" Sample_Drive_5",
            " SG_ Target_position_607A_00 : 16|32@1- (1,0) [0|0] \"\" Sample_Drive_5",
            "BO_ 389 Sample_Drive_5_TPDO1: 8 Sample_Drive_5",
            "CM_ SG_ 517 Controlword_6040_00 \"0x6040:00 Controlword\";",
            "BA_ \"GenMsgCycleTime\" BO_ 389 500;",
        ]);
        file.Text.Replace("\r\n", string.Empty, StringComparison.Ordinal).Should().NotContain("\n");
        file.Text.Should().NotContain("_0005_00", "a gap is no signal");
    }

    [Fact]
    public void What_is_left_out_is_named_with_the_reason()
    {
        DbcFile file = Export(Drive());

        file.Omitted.Select(o => $"{o.Pdo.Direction} {o.Pdo.Number} {o.Reason}").Should().Contain([
            "Receive 2 SwitchedOff", "Transmit 2 NoLayout", "Transmit 5 NoLayout", "Transmit 6 NoIdentifier",
        ]);
        file.Text.Should().Contain("CM_ \"PDOs of drive.eds, node-ID 5, written by EdsDcf Studio 1.6.0.\r\nWithout RPDO2: it is switched off.\r\n")
            .And.Contain("Without TPDO2: it has no complete mapping of up to 64 bits.")
            .And.Contain("Without TPDO6: it has no CAN identifier.");
        file.MessageCount.Should().Be(PdoReader.Read(DeviceDocument.ForNewDataSheet("drive.eds", Drive())).Count - file.Omitted.Count);
    }

    [Fact]
    public void An_identifier_is_in_the_file_once()
    {
        ElectronicDataSheet sheet = Device("0x185", ["0x20000010"], Variable(0x2000, "Value", CanOpenDataType.Unsigned16));
        sheet.ObjectDictionary.Objects[0x1801] = Record(0x1801, "2", "$NODEID+0x180", "1");
        sheet.ObjectDictionary.Objects[0x1A01] = Record(0x1A01, "1", "0x20000010");

        DbcFile file = Export(sheet);

        file.MessageCount.Should().Be(1);
        file.Omitted.Should().ContainSingle().Which.Reason.Should().Be(DbcOmission.SameIdentifier);
        file.Text.Should().Contain("Without TPDO2: another PDO has the same CAN identifier.");
        Export(sheet, 6).MessageCount.Should().Be(2);
    }

    [Theory]
    [InlineData("0x20012345", "BO_ 2147558213 Sensor_5_TPDO1: 2 Sensor_5")]
    [InlineData("$NODEID+0x180", "BO_ 389 Sensor_5_TPDO1: 2 Sensor_5")]
    [InlineData("0", null)]
    [InlineData("not a number", null)]
    public void An_identifier_of_29_bits_is_marked_and_0_is_none(string cobId, string? expected)
    {
        DbcFile file = Export(Device(cobId, ["0x20000010"], Variable(0x2000, "Value", CanOpenDataType.Unsigned16)));

        if (expected is null)
        {
            file.Omitted.Should().ContainSingle().Which.Reason.Should().Be(DbcOmission.NoIdentifier);
        }
        else
        {
            file.Text.Should().Contain(expected);
        }
    }

    [Fact]
    public void Every_formula_of_a_PDO_is_calculated_with_the_node_ID_asked_for()
    {
        ElectronicDataSheet sheet = Device("$NODEID+0x180", ["$NODEID+0x2000000B"], Variable(0x2000, "Value", CanOpenDataType.Unsigned16));
        CanOpenObject communication = sheet.ObjectDictionary.Objects[0x1800];
        communication.SubObjects[5] = new CanOpenSubObject { SubIndex = 5, ParameterName = "Event timer", DataType = CanOpenDataType.Unsigned16, DefaultValue = "$NODEID+100" };

        Export(sheet).Text.Should().Contain("SG_ Value_2000_00 : 0|16@1+").And.Contain("BA_ \"GenMsgCycleTime\" BO_ 389 105;");
    }

    [Fact]
    public void Names_are_plain_short_and_unique()
    {
        CanOpenObject outputs = new() { Index = 0x6200, ObjectType = CanOpenObjectType.Array, ParameterName = "Outputs" };
        outputs.SubObjects[1] = new CanOpenSubObject { SubIndex = 1, ParameterName = "1 to 8", DataType = CanOpenDataType.Unsigned8 };
        outputs.SubObjects[2] = new CanOpenSubObject { SubIndex = 2, ParameterName = "Lamp\t\"A\\B\"", DataType = CanOpenDataType.Unsigned8 };
        outputs.SubObjects[3] = new CanOpenSubObject { SubIndex = 3, ParameterName = "Outputs3", DataType = CanOpenDataType.Unsigned8 };
        ElectronicDataSheet sheet = Device(
            "0x181", ["0x20000008", "0x20010008", "0x20000008", "0x62000108", "0x62000208", "0x62000308", "0x20020008", "0x20030008"],
            Variable(0x2000, "Größe  (Öl) in einem sehr langen Namen", CanOpenDataType.Unsigned8), Variable(0x2001, "2nd", CanOpenDataType.Unsigned8),
            Variable(0x2002, "温度", CanOpenDataType.Unsigned8), outputs);

        string text = Export(sheet).Text;

        System.Text.RegularExpressions.Regex.Matches(text, " SG_ (\\S+) :").Select(m => m.Groups[1].Value).Should()
            .Equal("Grosse_Ol_in_einem_sehr_2000_00", "_2nd_2001_00", "Grosse_Ol_in_einem_seh_2000_00_2",
                "Outputs_1_to_8_6200_01", "Outputs_Lamp_A_B_6200_02", "Outputs3_6200_03", "Object_2002_00", "Object_2003_00")
            .And.OnlyContain(n => n.Length <= 32);
        text.Should().Contain("\"0x6200:02 Outputs / Lamp 'A/B'\";").And.Contain("Object_2003_00 \"0x2003:00\";");
    }

    [Fact]
    public void A_REAL_is_marked_as_one()
    {
        string text = Export(Device("0x181", ["0x20000020"], Variable(0x2000, "Level", CanOpenDataType.Real32))).Text;
        string wide = Export(Device("0x181", ["0x20000040"], Variable(0x2000, "Level", CanOpenDataType.Real64))).Text;

        text.Should().Contain("SG_ Level_2000_00 : 0|32@1- ").And.EndWith("SIG_VALTYPE_ 385 Level_2000_00 : 1;\r\n");
        wide.Should().EndWith("SIG_VALTYPE_ 385 Level_2000_00 : 2;\r\n");
    }

    [Theory]
    [InlineData("-400", "0.1", "°C", "(0.1,-40) [0|0] \"°C\"")]
    [InlineData(null, "0.5", "Ω", "(0.5,0) [0|0] \"Ohm\"")]
    [InlineData("1", "none", "bar", "(1,0) [0|0] \"\"")]
    [InlineData("70000000000000000000000000000", "2", "bar", "(1,0) [0|0] \"\"")]
    public void The_scaling_adds_after_it_multiplies(string? offset, string multiplier, string unit, string expected)
    {
        CanOpenObject value = Variable(0x2000, "Value", CanOpenDataType.Integer16);
        value.UniqueIdRef = "P1";
        ElectronicDataSheet sheet = Device("0x181", ["0x20000010"], value);
        ApUnit label = new();
        label.LabelGroup.Labels.Add(new ApLabel { Lang = "en", Text = unit });
        sheet.ApplicationProcess = new ApplicationProcess();
        sheet.ApplicationProcess.ParameterList.Add(new ApParameter { UniqueId = "P1", Offset = offset, Multiplier = multiplier, Unit = label });

        Export(sheet).Text.Should().Contain(expected);
    }

    [Fact]
    public void A_configuration_has_its_own_node_ID_and_name()
    {
        DeviceConfigurationFile configuration = new();
        configuration.DeviceCommissioning.NodeId = 9;
        configuration.DeviceCommissioning.NodeName = "Pump left";
        foreach (CanOpenObject item in Device("$NODEID+0x180", ["0x20000010"], Variable(0x2000, "Value", CanOpenDataType.Unsigned16)).ObjectDictionary.Objects.Values)
        {
            configuration.ObjectDictionary.Objects[item.Index] = item;
        }

        DeviceDocument document = DeviceDocument.ForNewConfiguration("pump.dcf", configuration);

        DbcFile.NodeIdOf(document).Should().Be(9);
        new DbcFile(document, 5, "Tool").Text.Should().Contain("BO_ 393 Pump_left_9_TPDO1: 2 Pump_left_9");
        DbcFile.NodeIdOf(DeviceDocument.ForNewDataSheet("drive.eds", Drive())).Should().BeNull();
    }

    [Fact]
    public void It_is_stored_in_Windows_1252()
    {
        byte[] bytes = Export(Device("0x181", ["0x20000010"], Variable(0x2000, "Größe 温", CanOpenDataType.Unsigned16))).ToBytes();

        System.Text.Encoding.Latin1.GetString(bytes).Should().StartWith("VERSION \"\"\r\n").And.Contain("Größe ?\"");
    }

    [Fact]
    public void A_device_without_a_name_and_without_PDOs_gives_an_empty_file()
    {
        DbcFile file = Export(new ElectronicDataSheet());
        ReportFormats.NameOf(ReportFormat.Dbc).Should().Be("DBC");
        ReportFormats.ExtensionOf(ReportFormat.Dbc).Should().Be(".dbc");

        file.MessageCount.Should().Be(0);
        file.Omitted.Should().BeEmpty();
        file.Text.Should().Contain("BU_: Node_5\r\n");
    }
}

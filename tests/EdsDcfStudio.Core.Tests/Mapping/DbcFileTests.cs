using System.Text;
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
        => DbcFile.Of(DeviceDocument.ForNewDataSheet("drive.eds", sheet), nodeId, "EdsDcf Studio 1.6.0");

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
        file.PdoCount.Should().Be(PdoReader.Read(DeviceDocument.ForNewDataSheet("drive.eds", Drive())).Count - file.Omitted.Count);
    }

    [Fact]
    public void An_identifier_is_in_the_file_once()
    {
        ElectronicDataSheet sheet = Device("0x185", ["0x20000010"], Variable(0x2000, "Value", CanOpenDataType.Unsigned16));
        sheet.ObjectDictionary.Objects[0x1801] = Record(0x1801, "2", "$NODEID+0x180", "1");
        sheet.ObjectDictionary.Objects[0x1A01] = Record(0x1A01, "1", "0x20000010");

        DbcFile file = Export(sheet);

        file.PdoCount.Should().Be(1);
        file.Omitted.Should().ContainSingle().Which.Reason.Should().Be(DbcOmission.SameIdentifier);
        file.Text.Should().Contain("Without TPDO2: another PDO has the same CAN identifier.");
        Export(sheet, 6).PdoCount.Should().Be(2);
    }

    [Theory]
    [InlineData("0x985")]
    [InlineData("$NODEID+0x7FB")]
    public void An_identifier_that_does_not_fit_its_frame_is_left_out_and_not_cut(string cobId)
    {
        DbcFile file = Export(Device(cobId, ["0x20000010"], Variable(0x2000, "Value", CanOpenDataType.Unsigned16)));

        file.Omitted.Should().ContainSingle().Which.Reason.Should().Be(DbcOmission.IdentifierTooLong);
        file.Text.Should().Contain("Without TPDO1: its CAN identifier does not fit a frame with 11 bits.").And.NotContain("BO_ 389");
    }

    [Fact]
    public void A_letter_the_encoding_lacks_becomes_a_question_mark_and_no_similar_one()
    {
        DbcFile file = Export(Device("0x185", ["0x20000010"], Variable(0x2000, "Größe\uFF02 1\uFF3C2 \"a\" ß", CanOpenDataType.Unsigned16)));

        string comment = Encoding.Latin1.GetString(file.ToBytes()).Split("\r\n").Single(l => l.StartsWith("CM_ SG_", StringComparison.Ordinal));

        // A plain quotation mark would end the text.
        comment.Should().StartWith("CM_ SG_ 389 ").And.Contain("0x2000:00 Größe? 1?2 ").And.EndWith(" ß\";");
        comment.Count(c => c == '"').Should().Be(2);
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
    [InlineData(null, "0.5", "\u03BCm", "(0.5,0) [0|0] \"\u00B5m\"")]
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

    [Theory]
    [InlineData(CanOpenDataType.Integer16, "-400", "0.1", "-10", "1000", "(0.1,-40) [-41|60]")]
    [InlineData(CanOpenDataType.Integer16, "0", "-2", "-10", "1000", "(-2,0) [-2000|20]")]
    [InlineData(CanOpenDataType.Integer16, "0", "1e25", "-10", "10000", "(10000000000000000000000000,0) [0|0]")]
    [InlineData(CanOpenDataType.Real32, "0", "1e25", "1e-30", "2e-30", "(10000000000000000000000000,0) [0.00001|0.00002]")]
    [InlineData(CanOpenDataType.Real32, "0", "1e-20", "0", "3e30", "(0.00000000000000000001,0) [0|30000000000]")]
    [InlineData(CanOpenDataType.Real64, "0", "2", "1e-300", "1e300", "(2,0) [0|0]")]
    public void The_value_range_is_scaled_too(ushort dataType, string offset, string multiplier, string low, string high, string expected)
    {
        CanOpenObject value = Variable(0x2000, "Value", dataType);
        (value.UniqueIdRef, value.LowLimit, value.HighLimit) = ("P1", low, high);
        ElectronicDataSheet sheet = Device("0x181", [$"0x200000{CanOpenDataType.TryGetBitLength(dataType):X2}"], value);
        sheet.ApplicationProcess = new ApplicationProcess();
        sheet.ApplicationProcess.ParameterList.Add(new ApParameter { UniqueId = "P1", Offset = offset, Multiplier = multiplier });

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
        DbcFile.Of(document, 5, "Tool").Text.Should().Contain("BO_ 393 Pump_left_9_TPDO1: 2 Pump_left_9");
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

        file.PdoCount.Should().Be(0);
        file.Omitted.Should().BeEmpty();
        file.Text.Should().Contain("BU_: Node_5\r\n");
    }

    // A configured device with an RPDO or TPDO 1 that maps the objects 0x2000, 0x2001 …, each as an unsigned number.
    // 0 bits stand for a dummy entry of 16 bits, which the device skips.
    private static (string, DeviceDocument) Node(byte nodeId, string name, bool sends, string cobId, params byte[] bits)
    {
        DeviceConfigurationFile configuration = new();
        configuration.DeviceCommissioning.NodeId = nodeId;
        configuration.DeviceCommissioning.NodeName = name;
        void Add(CanOpenObject item) => configuration.ObjectDictionary.Objects[item.Index] = item;
        foreach (int i in Enumerable.Range(0, bits.Length).Where(i => bits[i] > 0))
        {
            Add(Variable((ushort)(0x2000 + i), $"{name} {i}", bits[i] == 8 ? CanOpenDataType.Unsigned8 : CanOpenDataType.Unsigned16));
        }

        Add(Record((ushort)(sends ? 0x1800 : 0x1400), "2", cobId, "255"));
        Add(Record((ushort)(sends ? 0x1A00 : 0x1600), [$"{bits.Length}", .. bits.Select((b, i) => b == 0 ? "0x00060010" : $"0x{0x2000 + i:X4}00{b:X2}")]));
        return ($"{name}.dcf", DeviceDocument.ForNewConfiguration("node.dcf", configuration));
    }

    [Fact]
    public void A_frame_of_a_network_is_one_message_of_its_sender_with_the_devices_that_receive_it()
    {
        DbcFile file = DbcFile.OfNetwork(
            [
                Node(2, "Valve", sends: false, "0x181", 16), Node(1, "Sensor", sends: true, "$NODEID+0x180", 16, 8),
                Node(3, "Panel", sends: false, "0x181", 8, 8, 8), Node(4, "Lamp", sends: false, "0x204", 8), Node(5, "Horn", sends: false, "0x204", 8),
                Node(6, "Relay", sends: false, "0x181", 0, 8),
            ],
            "line", "Tool");

        file.PdoCount.Should().Be(6);
        file.Omitted.Should().BeEmpty();
        file.Text.Split("\r\n").Where(l => l.StartsWith("BU_", StringComparison.Ordinal) || l.StartsWith("BO_", StringComparison.Ordinal) || l.Contains("SG_ ", StringComparison.Ordinal) && !l.StartsWith("CM_", StringComparison.Ordinal))
            .Should().Equal(
                "BU_: Valve_2 Sensor_1 Panel_3 Lamp_4 Horn_5 Relay_6",
                "BO_ 385 Sensor_1_TPDO1: 3 Sensor_1",
                " SG_ Sensor_0_2000_00 : 0|16@1+ (1,0) [0|0] \"\" Valve_2,Panel_3",
                " SG_ Sensor_1_2001_00 : 16|8@1+ (1,0) [0|0] \"\" Panel_3,Relay_6",
                "BO_ 516 Lamp_4_RPDO1: 1 Vector__XXX",
                " SG_ Lamp_0_2000_00 : 0|8@1+ (1,0) [0|0] \"\" Lamp_4,Horn_5");
        file.Text.Should().Contain("CM_ \"PDOs of the network line, written by Tool.\";\r\nCM_ BU_ Valve_2 \"Valve.dcf\";")
            .And.Contain("CM_ BO_ 385 \"Received as RPDO1 of Valve_2, RPDO1 of Panel_3, RPDO1 of Relay_6.\";");
    }

    [Theory]
    [InlineData(CanOpenDataType.Unsigned16, 16, "10", "0x3E8", "[10|1000]")]
    [InlineData(CanOpenDataType.Integer16, 16, "-100", null, "[-100|32767]")]
    [InlineData(CanOpenDataType.Integer16, 16, null, "100", "[-32768|100]")]
    [InlineData(CanOpenDataType.Unsigned16, 16, "$NODEID+1", "200", "[6|200]")]
    [InlineData(CanOpenDataType.Unsigned16, 16, null, null, "[0|0]")]
    [InlineData(CanOpenDataType.Unsigned16, 16, "20", "10", "[0|0]")]
    [InlineData(CanOpenDataType.Unsigned32, 8, "10", "1000", "[10|255]")]
    [InlineData(CanOpenDataType.Unsigned32, 8, "300", "1000", "[0|0]")]
    [InlineData(CanOpenDataType.Unsigned64, 64, "1", null, "[1|18446744073709551615]")]
    [InlineData(CanOpenDataType.Real32, 32, "-0.1", "2.5", "[-0.1|2.5]")]
    [InlineData(CanOpenDataType.Real32, 32, "0", null, "[0|0]")]
    [InlineData(CanOpenDataType.Real32, 32, null, "5", "[0|0]")]
    [InlineData(CanOpenDataType.Real32, 32, "0", "1e30", "[0|0]")]
    [InlineData(CanOpenDataType.Real32, 16, "1", "2", "[0|0]")]
    [InlineData(CanOpenDataType.Unsigned8, 16, "1", null, "[1|255]")]
    [InlineData(CanOpenDataType.Unsigned32, 8, null, "1000", "[0|255]")]
    [InlineData(CanOpenDataType.Boolean, 1, "0", "1", "[0|1]")]
    public void The_limits_of_an_object_are_the_value_range_of_its_signal(ushort dataType, int bits, string? low, string? high, string range)
    {
        CanOpenObject value = Variable(0x2000, "Value", dataType);
        (value.LowLimit, value.HighLimit) = (low, high);

        Export(Device("0x185", [$"0x200000{bits:X2}"], value)).Text.Should().Contain($" (1,0) {range} \"\" Vector__XXX");
    }

    [Theory]
    [InlineData(4, 1, null, null, "[1|2]")]
    [InlineData(4, 1, "0", "9", "[0|9]")]
    [InlineData(4, 0, null, null, "[0|0]")]
    [InlineData(4, 255, null, null, "[0|0]")]
    [InlineData(0, 1, null, null, "[0|0]")]
    public void The_elements_of_a_compact_array_have_the_limits_of_the_array(byte compact, byte subIndex, string? low, string? high, string range)
    {
        CanOpenObject array = new() { Index = 0x2000, ObjectType = CanOpenObjectType.Array, ParameterName = "Level", CompactSubObj = compact, LowLimit = "1", HighLimit = "2" };
        array.SubObjects[subIndex] = new CanOpenSubObject { SubIndex = subIndex, ParameterName = "Level", DataType = CanOpenDataType.Unsigned8, PdoMapping = true, LowLimit = low, HighLimit = high };

        Export(Device("0x185", [$"0x2000{subIndex:X2}08"], array)).Text.Should().Contain($" : 0|8@1+ (1,0) {range}");
    }

    [Fact]
    public void The_limits_of_a_sub_object_go_before_those_of_its_object()
    {
        CanOpenObject record = new() { Index = 0x2000, ObjectType = CanOpenObjectType.Record, ParameterName = "Sensor", LowLimit = "1", HighLimit = "2" };
        record.SubObjects[1] = new CanOpenSubObject { SubIndex = 1, ParameterName = "Level", DataType = CanOpenDataType.Unsigned8, PdoMapping = true, LowLimit = "3", HighLimit = "4" };

        Export(Device("0x185", ["0x20000108"], record)).Text.Should().Contain("Sensor_Level_2000_01 : 0|8@1+ (1,0) [3|4]");
    }

    [Fact]
    public void Devices_that_collide_in_a_network_are_named()
    {
        DbcFile file = DbcFile.OfNetwork(
            [
                Node(1, "First", sends: true, "0x181", 8), Node(1, "Twin", sends: true, "0x182", 8), Node(2, "Second", sends: true, "0x181", 8),
                ("drive.eds", DeviceDocument.ForNewDataSheet("drive.eds", Drive())),
            ],
            "line", "Tool");

        file.PdoCount.Should().Be(1);
        file.Omitted.Select(o => $"{o.FileName} {o.Reason}").Should().BeEquivalentTo("Twin.dcf SameNodeId", "Second.dcf SameIdentifier");
        file.Text.Should().Contain("Without Twin.dcf: another device has the same node-ID.\r\nWithout TPDO1 of Second.dcf: another PDO has the same CAN identifier.\";")
            .And.NotContain("Drive");
    }
}

using System.Text;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;

namespace EdsDcfStudio.Core.Tests.Mapping;

public sealed class DbcComparisonTests
{
    private const string Head = "VERSION \"\"\r\n\r\nBU_: Plc\r\n\r\n";

    private static DbcFile Drive()
        => DbcFile.Of(DeviceDocument.ForNewDataSheet("drive.eds", CanOpenFile.Eds.ReadFile(Path.Join(AppContext.BaseDirectory, "TestData", "pdo-drive.eds"))), 5, "Tool");

    // A device whose TPDO1 (0x185) has an UNSIGNED16 with a scaling, an INTEGER16 without one, and a REAL32.
    private static DbcFile Sensor(string unitName = "bar", string? multiplier = "0.1")
        => Device(
            unitName, multiplier,
            ["0x20000010", "0x20010010", "0x20020020"],
            new() { Index = 0x2000, ParameterName = "Pressure", DataType = CanOpenDataType.Unsigned16, UniqueIdRef = "P1", LowLimit = "0", HighLimit = "4000" },
            new() { Index = 0x2001, ParameterName = "Level", DataType = CanOpenDataType.Integer16, UniqueIdRef = "P2" },
            new() { Index = 0x2002, ParameterName = "Flow", DataType = CanOpenDataType.Real32 });

    private static DbcFile Device(string[] mapping, params CanOpenObject[] objects) => Device("bar", "0.1", mapping, objects);

    private static DbcFile Device(string unitName, string? multiplier, string[] mapping, params CanOpenObject[] objects)
    {
        ElectronicDataSheet sheet = new();
        sheet.DeviceInfo.ProductName = "Sensor";
        foreach (CanOpenObject item in objects)
        {
            (item.ObjectType, item.PdoMapping) = (CanOpenObjectType.Var, true);
            sheet.ObjectDictionary.Objects[item.Index] = item;
        }

        Record(0x1800, "2", "0x185", "255");
        Record(0x1A00, [mapping.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), .. mapping]);
        ApUnit unit = new();
        unit.LabelGroup.Labels.Add(new ApLabel { Lang = "en", Text = unitName });
        sheet.ApplicationProcess = new ApplicationProcess();
        sheet.ApplicationProcess.ParameterList.Add(new ApParameter { UniqueId = "P1", Multiplier = multiplier, Unit = unit });
        sheet.ApplicationProcess.ParameterList.Add(new ApParameter { UniqueId = "P2" });
        return DbcFile.Of(DeviceDocument.ForNewDataSheet("sensor.xdd", sheet), 5, "Tool");

        void Record(ushort index, params string[] values)
        {
            CanOpenObject record = new() { Index = index, ObjectType = CanOpenObjectType.Record, ParameterName = "Parameter" };
            for (byte i = 0; i < values.Length; i++)
            {
                record.SubObjects[i] = new CanOpenSubObject { SubIndex = i, ParameterName = "Entry", DataType = CanOpenDataType.Unsigned32, DefaultValue = values[i] };
            }

            sheet.ObjectDictionary.Objects[index] = record;
        }
    }

    private const string Pressure = "SG_ P : 0|16@1+ (0.1,0) [0|400] \"bar\" Plc";
    private const string Level = "SG_ L : 16|16@1- (1,0) [0|0] \"\" Plc";
    private const string Flow = "SG_ F : 32|32@1- (1,0) [0|0] \"\" Plc";
    private const string FlowIsReal = "SIG_VALTYPE_ 389 F : 1;";

    private static DbcComparison Compare(string pressure = Pressure, string level = Level, string flow = Flow, string end = FlowIsReal, string message = "BO_ 389 Sensor: 8 Plc")
        => new(Sensor(), DbcDatabase.Parse($"{Head}{message}\r\n {pressure}\r\n {level}\r\n {flow}\r\n\r\n{end}\r\n"));

    [Fact]
    public void An_exported_file_has_no_difference_to_its_device()
    {
        foreach (DbcFile file in new[] { Drive(), Sensor() })
        {
            DbcDatabase database = DbcDatabase.Read(file.ToBytes());

            database.Messages.Should().HaveCount(file.Messages.Count);
            database.UnreadableCount.Should().Be(0);
            DbcComparison comparison = new(file, database);
            comparison.Differences.Should().BeEmpty();
            comparison.ComparedCount.Should().Be(file.Messages.Count);
            comparison.OtherMessageCount.Should().Be(0);
        }
    }

    [Fact]
    public void Names_do_not_count_and_neither_does_the_last_digit_of_a_factor()
        => Compare(pressure: "SG_ Druck : 0|16@1+ (0.10000000000000001,0) [0|400] \"bar\" Plc").Differences.Should().BeEmpty();

    [Theory]
    [InlineData("SG_ P : 0|16@1+ (0.01,0) [0|40] \"bar\" Plc", DbcDifferenceKind.Scaling, false)]
    [InlineData("SG_ P : 0|16@1+ (0.1,-5) [0|400] \"bar\" Plc", DbcDifferenceKind.Scaling, false)]
    [InlineData("SG_ P : 0|16@1+ (0.1,0) [0|400] \"psi\" Plc", DbcDifferenceKind.Unit, false)]
    [InlineData("SG_ P : 0|16@1+ (0.1,0) [0|400] \"\" Plc", DbcDifferenceKind.UnitMissing, true)]
    [InlineData("SG_ P : 0|16@1+ (0.1,0) [0|100] \"bar\" Plc", DbcDifferenceKind.Range, true)]
    [InlineData("SG_ P : 0|16@1+ (0.1,0) [-10|400] \"bar\" Plc", DbcDifferenceKind.Range, true)]
    [InlineData("SG_ P : 0|16@1- (0.1,0) [0|400] \"bar\" Plc", DbcDifferenceKind.Type, false)]
    [InlineData("SG_ P : 7|16@0+ (0.1,0) [0|400] \"bar\" Plc", DbcDifferenceKind.ByteOrder, false)]
    [InlineData("SG_ P : 0|12@1+ (0.1,0) [0|400] \"bar\" Plc", DbcDifferenceKind.Place, false)]
    [InlineData("SG_ P m1 : 0|16@1+ (0.1,0) [0|400] \"bar\" Plc", DbcDifferenceKind.Multiplexed, false)]
    [InlineData("SG_ P1 : 0|8@1+ (1,0) [0|0] \"\" Plc\r\nSG_ P2 : 8|8@1+ (1,0) [0|0] \"\" Plc", DbcDifferenceKind.Divided, true)]
    [InlineData("SG_ P1 : 0|4@1+ (1,0) [0|0] \"\" Plc\r\nSG_ P2 : 8|4@1+ (1,0) [0|0] \"\" Plc", DbcDifferenceKind.DividedPartly, true)]
    [InlineData("", DbcDifferenceKind.SignalMissing, false)]
    public void A_signal_that_is_read_otherwise_is_a_difference_and_the_rest_a_note(string pressure, DbcDifferenceKind kind, bool isNote)
    {
        DbcDifference difference = Compare(pressure).Differences.Should().ContainSingle().Subject;

        difference.Kind.Should().Be(kind);
        difference.IsNote.Should().Be(isNote);
        difference.Own!.Object!.Address.Should().Be("0x2000:00");
        (difference.Pdo.Direction, difference.Pdo.Number).Should().Be((EdsDcfNet.PdoTesting.PdoDirection.Transmit, 1));
        difference.Signals.Count.Should().Be(kind is DbcDifferenceKind.Divided or DbcDifferenceKind.DividedPartly ? 2 : kind == DbcDifferenceKind.SignalMissing ? 0 : 1);
    }

    [Theory]
    [InlineData("SG_ L : 16|16@1- (0.5,0) [0|0] \"mm\" Plc", DbcDifferenceKind.ScalingAdded)]
    [InlineData("SG_ L : 16|16@1- (1,0) [0|0] \"mm\" Plc", null)]
    [InlineData("SG_ L : 16|16@1- (1,0) [-5|5] \"\" Plc", null)]
    public void What_the_device_file_does_not_state_cannot_contradict(string level, DbcDifferenceKind? kind)
        => Compare(level: level).Differences.Select(d => (DbcDifferenceKind?)d.Kind).Should().Equal(kind is null ? [] : [kind]);

    [Theory]
    [InlineData("3\"")]
    [InlineData("a\\b")]
    [InlineData("\u2103")]
    [InlineData("\u03BCm")]
    [InlineData("k\u2126")]
    [InlineData(" m³ ")]
    public void A_unit_a_DBC_file_cannot_hold_is_no_difference_to_the_exported_file(string unit)
    {
        DbcFile device = Sensor(unit);

        new DbcComparison(device, DbcDatabase.Read(device.ToBytes())).Differences.Should().BeEmpty();
    }

    [Theory]
    [InlineData("in\"", "in\\\"", true)]
    [InlineData("in'", "in\\\"", false)]
    [InlineData("a\\b", "a\\\\b", true)]
    [InlineData("a\\b", "a\\b", true)]
    [InlineData("\u2103", "\u2109", false)]
    [InlineData("k\u03A9", "kOhm", true)]
    public void A_unit_of_the_DBC_file_keeps_its_letters(string unit, string inFile, bool isSame)
        => new DbcComparison(Sensor(unit), DbcDatabase.Parse(Sensor().Text.Replace("\"bar\"", $"\"{inFile}\"", StringComparison.Ordinal)))
            .Differences.Select(d => d.Kind).Should().Equal(isSame ? [] : [DbcDifferenceKind.Unit]);

    [Theory]
    [InlineData("SG_ Again : 0|16@1- (0.1,0) [0|400] \"bar\" Plc", DbcDifferenceKind.Type)]
    [InlineData("SG_ Again : 8|16@1+ (1,0) [0|0] \"\" Plc", DbcDifferenceKind.Place)]
    [InlineData("SG_ Again : 0|1@1+ (1,0) [0|0] \"\" Plc", null)]
    public void Another_signal_at_the_same_bits_counts_in_either_order(string again, DbcDifferenceKind? kind)
    {
        foreach (string pressure in new[] { $"{Pressure}\r\n {again}", $"{again}\r\n {Pressure}" })
        {
            Compare(pressure).Differences.Where(d => d.Own!.Object!.Index == 0x2000).Select(d => (DbcDifferenceKind?)d.Kind).Should().Equal(kind is null ? [] : [kind]);
        }
    }

    [Fact]
    public void Tabs_separate_like_spaces()
        => new DbcComparison(Sensor(), DbcDatabase.Read(Encoding.Latin1.GetBytes(Sensor().Text.Replace(' ', '\t')))).Differences.Should().BeEmpty();

    // CiA 311: without a multiplier it is 1, so 123 is 123 bar.
    [Fact]
    public void A_unit_without_a_multiplier_states_the_scaling_too()
        => new DbcComparison(Sensor(multiplier: null), DbcDatabase.Parse($"{Head}BO_ 389 S: 8 Plc\n {Pressure}\n {Level}\n {Flow}\n{FlowIsReal}"))
            .Differences.Should().ContainSingle().Which.Kind.Should().Be(DbcDifferenceKind.Scaling);

    [Fact]
    public void Several_signals_of_which_one_takes_more_than_the_object_do_not_divide_it()
        => Compare(pressure: "SG_ P1 : 0|8@1+ (1,0) [0|0] \"\" Plc\r\nSG_ P2 : 8|16@1+ (1,0) [0|0] \"\" Plc", level: string.Empty)
            .Differences.Select(d => d.Kind).Should().Equal(DbcDifferenceKind.Place, DbcDifferenceKind.Place);

    [Fact]
    public void A_single_bit_and_an_unknown_data_type_have_no_sign_to_compare()
    {
        DbcFile device = Device(
            ["0x20000001", "0x20010007"],
            new() { Index = 0x2000, ParameterName = "On", DataType = CanOpenDataType.Boolean }, new() { Index = 0x2001, ParameterName = "Rest" });

        new DbcComparison(device, DbcDatabase.Parse($"{Head}BO_ 389 S: 1 Plc\n SG_ A : 0|1@1- (1,0) [0|0] \"\" Plc\n SG_ B : 1|7@1- (1,0) [0|0] \"\" Plc"))
            .Differences.Should().BeEmpty();
    }

    [Fact]
    public void A_cycle_only_one_of_them_states_is_no_difference()
    {
        new DbcComparison(Drive(), DbcDatabase.Parse(Drive().Text.Replace("BO_ 389 500;", "BO_ 389 0;", StringComparison.Ordinal))).Differences.Should().BeEmpty();
        Compare(end: $"{FlowIsReal}\r\nBA_ \"GenMsgCycleTime\" BO_ 389 100;").Differences.Should().BeEmpty();
    }

    [Fact]
    public void A_REAL_is_one_only_with_its_value_type()
        => Compare(end: string.Empty).Differences.Should().ContainSingle().Which.Kind.Should().Be(DbcDifferenceKind.Type);

    [Fact]
    public void The_message_counts_too()
    {
        DbcComparison comparison = Compare(flow: string.Empty, message: "BO_ 389 Sensor: 4 Plc");
        comparison.Differences.Select(d => d.Kind).Should().Equal(DbcDifferenceKind.Length, DbcDifferenceKind.SignalMissing);

        DbcComparison other = Compare(message: "BO_ 390 Sensor: 8 Plc");
        other.Differences.Should().ContainSingle().Which.Kind.Should().Be(DbcDifferenceKind.MessageMissing);
        (other.ComparedCount, other.OtherMessageCount).Should().Be((0, 1));
    }

    [Fact]
    public void A_signal_without_an_object_a_PDO_out_of_use_and_another_cycle_are_named()
    {
        DbcFile drive = Drive();
        string text = drive.Text.Replace("BA_ \"GenMsgCycleTime\" BO_ 389 500;", "BA_ \"GenMsgCycleTime\" BO_ 389 100;", StringComparison.Ordinal);
        uint unused = drive.Omitted.Select(o => DbcFile.Identifier(o.Pdo.CobId)).OfType<uint>().First();
        text += $"BO_ 517 Again: 8 Plc\r\nBO_ {unused} Unused: 8 Plc\r\n SG_ Extra : 0|8@1+ (1,0) [0|0] \"\" Plc\r\n";

        DbcComparison comparison = new(drive, DbcDatabase.Parse(text));

        comparison.Differences.Select(d => d.Kind).Should().Equal(DbcDifferenceKind.Cycle, DbcDifferenceKind.NotCompared);
        comparison.OtherMessageCount.Should().Be(0);

        string extra = Sensor().Text.Replace("BO_ 389 Sensor_5_TPDO1: 8", "BO_ 389 Sensor_5_TPDO1: 9", StringComparison.Ordinal)
            .Replace(" SG_ Pressure", " SG_ Extra : 64|8@1+ (1,0) [0|0] \"\" Plc\r\n SG_ Pressure", StringComparison.Ordinal);
        DbcDifference signal = new DbcComparison(Sensor(), DbcDatabase.Parse(extra)).Differences[^1];
        signal.Kind.Should().Be(DbcDifferenceKind.SignalExtra);
        signal.Signals.Should().ContainSingle().Which.Name.Should().Be("Extra");
        signal.Own.Should().BeNull();
    }

    [Theory]
    [InlineData("CM_ \"Diameter 3\\\"\";")]
    [InlineData("CM_ \"Diameter 3\\\" and\nBO_ 2 Text: 8 Plc\n4\\\"\";")]
    [InlineData("CM_ \"C:\\bus\\\";")]
    [InlineData("CM_ \"C:\\bus\";")]
    [InlineData("CM_ \"C:\\\\bus\\\\\";")]
    [InlineData("CM_ \"C:\\\\bus\\\\\" ; // path")]
    public void A_quotation_mark_in_a_text_hides_no_message(string comment)
    {
        DbcDatabase database = DbcDatabase.Parse($"{comment}\nBO_ 1 A: 8 Plc\n SG_ S : 0|8@1+ (1,0) [0|0] \"\\\"\" Plc\n SG_ T : 8|8@1+ (1,0) [0|0] \"mm\" Plc");

        database.UnreadableCount.Should().Be(0);
        database.Messages.Should().ContainSingle().Which.Signals.Select(s => (s.Name, s.Unit)).Should().Equal(("S", "\""), ("T", "mm"));
    }

    [Fact]
    public void A_file_is_read_as_the_tools_write_it()
    {
        const string text = Head + """
            CM_ "Written by hand:
            BO_ 1 NotAMessage: 8 Plc
            the end";
            BO_ 3221225472 VECTOR__INDEPENDENT_SIG_MSG: 0 Vector__XXX
             SG_ Orphan : 0|8@1+ (1,0) [0|0] "" Vector__XXX

            BO_ 2147558213 Wide: 8 Plc
             SG_ Mode M : 0|8@1+ (1,0) [0|0] "" Plc
             SG_ A m0 : 8|16@1- (1E-1,-4e1) [-1.7E+308|1.7E+308] "°C" Plc
             SG_ B m1M : 15|16@0+ (1,0) [0|65535] "" Plc
             SG_ Broken : 15|16@2+ (1,0) [0|65535] "" Plc
             SG_ NoLength : 0|0@1+ (1,0) [0|0] "" Plc
             SG_ NoNumber : 99999999999|8@1+ (1,0) [0|0] "" Plc
             SG_ NoNumberEither : 0|99999999999@1+ (1,0) [0|0] "" Plc
             SG_ TooLong : 0|65@1+ (1,0) [0|0] "" Plc
             SG_ TooFar : 600|8@1+ (1,0) [0|0] "" Plc
             SG_ NoFactor : 0|8@1+ (x,0) [0|0] "" Plc
             SG_ NoOffset : 0|8@1+ (1,x) [0|0] "" Plc
            BO_ 99999999999 TooHigh: 8 Plc
             SG_ Lost : 0|8@1+ (1,0) [0|0] "" Plc
            BO_ 12 Own: 8 Plc
            BO_ 12 Second: 4 Plc
            BA_DEF_DEF_ "GenMsgCycleTime" 20;
            BA_ "GenMsgCycleTime" BO_ 12 0;
            BA_ "GenMsgCycleTime" BO_ 99999999999 5;
            BA_ "GenMsgCycleTime" BO_ 12 99999999999;
            SIG_VALTYPE_ 99999999999 A : 1;
            """;

        DbcDatabase database = DbcDatabase.Read(Encoding.Latin1.GetBytes(text));

        database.Messages.Select(m => (m.Identifier, m.Name, m.Length, m.Cycle)).Should().Equal((2147558213u, "Wide", 8, 20u), (12u, "Own", 8, null));
        database.UnreadableCount.Should().Be(9);
        database.Messages[0].Signals.Select(s => (s.Name, s.IsMultiplexed)).Should().Equal(("Mode", false), ("A", true), ("B", true));
        DbcSignal a = database.Messages[0].Signals[1];
        (a.Factor, a.Offset, a.Unit, a.Kind, a.HasRange).Should().Be((0.1m, -40m, "°C", PdoValueKind.Signed, false));
        database.Messages[0].Signals[2].Bits.Should().Equal([16, 17, 18, 19, 20, 21, 22, 23, 8, 9, 10, 11, 12, 13, 14, 15]);
        DbcDatabase.Parse("no database\n SG_ A : 0|8@1+ (1,0) [0|0] \"\" Plc").Should().Match<DbcDatabase>(d => d.Messages.Count == 0 && d.UnreadableCount == 1);
        DbcDatabase.Parse("BA_DEF_DEF_ \"GenMsgCycleTime\" 99999999999;\nBO_ 1 A: 8 Plc").Messages.Should().ContainSingle().Which.Cycle.Should().BeNull();
    }
}

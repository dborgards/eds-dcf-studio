using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>The words for each kind of difference.</summary>
public sealed class DbcComparisonViewModelTests
{
    private static readonly Localizer English = new(System.Globalization.CultureInfo.GetCultureInfo("en"));

    // TPDO1 of node 5 with 0x2000 (UNSIGNED16 × 0.1 bar, 0 to 4000) and 0x2001 (INTEGER16), sent every 100 ms with 29 bits.
    private static DbcFile Device()
    {
        ElectronicDataSheet sheet = new();
        sheet.ObjectDictionary.Objects[0x2000] = new() { Index = 0x2000, ParameterName = "Pressure", DataType = CanOpenDataType.Unsigned16, UniqueIdRef = "P1", LowLimit = "0", HighLimit = "4000", PdoMapping = true };
        sheet.ObjectDictionary.Objects[0x2001] = new() { Index = 0x2001, ParameterName = "Level", DataType = CanOpenDataType.Integer16, PdoMapping = true };
        Record(0x1800, "5", "0x20000185", "255", "0", "0", "100");
        Record(0x1A00, "2", "0x20000010", "0x20010010");
        ApUnit unit = new();
        unit.LabelGroup.Labels.Add(new ApLabel { Lang = "en", Text = "bar" });
        sheet.ApplicationProcess = new ApplicationProcess();
        sheet.ApplicationProcess.ParameterList.Add(new ApParameter { UniqueId = "P1", Offset = "10", Multiplier = "0.1", Unit = unit });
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

    [Theory]
    [InlineData("P : 0|16@1+ (0.2,0) [0|0] \"psi\"", "P", "Scaling: x × 0.1 + 1 bar here, x × 0.2 psi in the DBC file.")]
    [InlineData("P : 0|16@1+ (0.1,1) [0|0] \"psi\"", "P", "Unit: bar here, psi in the DBC file.")]
    [InlineData("P : 0|16@1+ (0.1,1) [0|0] \"\"", "P", "The DBC file does not name the unit bar.")]
    [InlineData("P : 0|16@1+ (0.1,1) [0|50] \"bar\"", "P", "Value range: 1 … 401 here, 0 … 50 in the DBC file.")]
    [InlineData("P : 0|16@1- (0.1,1) [0|0] \"bar\"", "P", "Data type: UNSIGNED here, INTEGER in the DBC file.")]
    [InlineData("P : 7|16@0+ (0.1,1) [0|0] \"bar\"", "P", "Byte order: little-endian here, big-endian in the DBC file.")]
    [InlineData("P : 0|9@0+ (0.1,1) [0|0] \"bar\"", "P", "Bits: 0–15 here, 0, 8–15 in the DBC file.")]
    [InlineData("P m0 : 0|16@1+ (0.1,1) [0|0] \"bar\"", "P", "In the DBC file this place is multiplexed: its meaning changes from frame to frame. Here it is the same object in every frame.")]
    public void Every_difference_says_what_both_have(string signal, string names, string text)
    {
        DbcDifferenceLine line = Compare($"BO_ 2147484037 S: 4 Plc\n SG_ {signal} Plc\n SG_ L : 16|16@1- (1,0) [0|0] \"\" Plc").Rows.Should().ContainSingle().Subject;

        (line.Pdo, line.CanId, line.Object, line.Signals, line.Text).Should().Be(("TPDO 1", "0x00000185", "0x2000:00 Pressure", names, text));
    }

    [Fact]
    public void A_cycle_a_REAL_many_signals_and_a_signal_without_an_object_have_words_too()
    {
        string bits = string.Concat(Enumerable.Range(0, 5).Select(i => $" SG_ B{i} : {i}|1@1+ (1,0) [0|0] \"\" Plc\n"));
        DbcComparisonViewModel result = Compare(
            $"BO_ 2147484037 S: 4 Plc\n{bits} SG_ L : 16|16@1- (1,0) [0|0] \"\" Plc\n SG_ X : 40|8@1+ (1,0) [0|0] \"\" Plc\nBA_ \"GenMsgCycleTime\" BO_ 2147484037 20;\nSIG_VALTYPE_ 2147484037 L : 1;");

        result.Rows.Select(r => (r.Object, r.Signals, r.Text)).Should().Equal(
            ("0x2000:00 Pressure", "B0, B1, B2, B3, …", "The DBC file divides the object into signals: 5. No signal is at bits 5–15."),
            ("0x2001:00 Level", "L", "Data type: INTEGER here, REAL in the DBC file."),
            (string.Empty, "X", "The DBC file has a signal at bits 40–47, the PDO maps no object there."),
            (string.Empty, string.Empty, "Cycle time: 100 ms here, 20 ms in the DBC file."));
    }

    private static DbcComparisonViewModel Compare(string text) => new(new DbcComparison(Device(), DbcDatabase.Parse(text)), 0, "sensor.xdd", "bus.dbc", English);
}

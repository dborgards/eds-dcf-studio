using System.Globalization;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;

namespace EdsDcfStudio.Core.Tests.Mapping;

/// <summary>Reading and writing the frames of a PDO, and comparing two versions of it.</summary>
public sealed class PdoLayoutTests
{
    private const ushort Unsigned8 = CanOpenDataType.Unsigned8;
    private const ushort Unsigned16 = CanOpenDataType.Unsigned16;
    private const ushort Integer8 = CanOpenDataType.Integer8;
    private const ushort Integer16 = CanOpenDataType.Integer16;

    /// <summary>A device whose TPDO 1 carries the objects given, one after the other.</summary>
    internal static DeviceDocument Device(params (ushort Index, ushort DataType, int Bits)[] mapped)
        => Device("$NODEID+0x180", nodeId: null, mapped);

    private static DeviceDocument Device(string cobId, byte? nodeId, params (ushort Index, ushort DataType, int Bits)[] mapped)
    {
        CanOpenObject communication = Record(0x1800, "2", cobId, "255");
        CanOpenObject mapping = Record(
            0x1A00,
            [mapped.Length.ToString(CultureInfo.InvariantCulture), .. mapped.Select(m => string.Create(CultureInfo.InvariantCulture, $"0x{m.Index:X4}00{m.Bits:X2}"))]);
        CanOpenObject[] objects =
        [
            communication, mapping,
            .. mapped.Where(m => m.Index >= 0x1000).DistinctBy(m => m.Index)
                .Select(m => new CanOpenObject { Index = m.Index, ObjectType = 7, ParameterName = "Object", DataType = m.DataType }),
        ];
        if (nodeId is { } id)
        {
            DeviceConfigurationFile configuration = new();
            configuration.DeviceCommissioning.NodeId = id;
            Array.ForEach(objects, o => configuration.ObjectDictionary.Objects[o.Index] = o);
            return DeviceDocument.ForNewConfiguration("node.dcf", configuration);
        }

        ElectronicDataSheet sheet = new();
        Array.ForEach(objects, o => sheet.ObjectDictionary.Objects[o.Index] = o);
        return DeviceDocument.ForNewDataSheet("device.eds", sheet);
    }

    private static CanOpenObject Record(ushort index, params string[] values)
    {
        CanOpenObject record = new() { Index = index, ObjectType = 9, ParameterName = "Parameter" };
        for (byte i = 0; i < values.Length; i++)
        {
            record.SubObjects[i] = new CanOpenSubObject { SubIndex = i, ParameterName = "Entry", DefaultValue = values[i] };
        }

        return record;
    }

    private static PdoLayout Layout(params (ushort Index, ushort DataType, int Bits)[] mapped)
        => PdoLayout.ReadAll(Device(mapped)).Should().ContainSingle().Subject;

    private static byte[] Bytes(string hex) => Convert.FromHexString(hex.Replace(" ", string.Empty, StringComparison.Ordinal));

    [Theory]
    [InlineData(CanOpenDataType.Unsigned16, 16, "34 12", "4660", "0x1234")]
    [InlineData(CanOpenDataType.Integer16, 16, "FE FF", "-2", "0xFFFE")]
    [InlineData(CanOpenDataType.Integer24, 24, "00 00 80", "-8388608", "0x800000")]
    [InlineData(CanOpenDataType.Integer64, 64, "00 00 00 00 00 00 00 80", "-9223372036854775808", "0x8000000000000000")]
    [InlineData(CanOpenDataType.Unsigned64, 64, "FF FF FF FF FF FF FF FF", "18446744073709551615", "0xFFFFFFFFFFFFFFFF")]
    [InlineData(CanOpenDataType.Boolean, 1, "FF", "1", "0x1")]
    [InlineData(CanOpenDataType.Real32, 32, "00 00 20 40", "2.5", "0x40200000")]
    [InlineData(CanOpenDataType.Real64, 64, "9A 99 99 99 99 99 B9 3F", "0.1", "0x3FB999999999999A")]
    [InlineData(CanOpenDataType.VisibleString, 16, "41 42", "0x4241", "0x4241")]
    public void The_lowest_byte_goes_first_and_the_data_type_says_how_to_read_it(ushort dataType, int bits, string frame, string text, string hex)
    {
        PdoSignal signal = Layout((0x2000, dataType, bits)).Signals[0];

        PdoValue value = signal.Read(Bytes(frame))!.Value;

        (value.Text, value.Hex).Should().Be((text, hex));
        signal.TryParse(text, out PdoValue read).Should().Be(PdoValueError.None);
        read.Should().Be(value);
        signal.TryParse(hex, out read).Should().Be(PdoValueError.None);
        read.Should().Be(value);
    }

    [Fact]
    public void Objects_need_not_start_with_a_byte()
    {
        PdoLayout layout = Layout((0x2000, CanOpenDataType.Boolean, 1), (0x0005, 0, 3), (0x2001, Integer16, 16), (0x2002, Unsigned8, 8));

        layout.Length.Should().Be(4);
        layout.Signals.Select(s => (s.Address, s.StartBit, s.IsGap)).Should().Equal(
            ("0x2000:00", 0, false), ("0x0005:00", 1, true), ("0x2001:00", 4, false), ("0x2002:00", 20, false));

        IReadOnlyList<byte> frame = [0, 0, 0, 0];
        foreach ((int signal, string value) in new[] { (0, "1"), (2, "-2"), (3, "0xA5") })
        {
            layout.Signals[signal].TryParse(value, out PdoValue parsed).Should().Be(PdoValueError.None);
            frame = layout.Signals[signal].Write(frame, parsed);
        }

        CanFrame.Write(frame).Should().Be("E1 FF 5F 0A");
        layout.Signals.Select(s => s.Read(frame)!.Value.Text).Should().Equal("1", "0", "-2", "165");
    }

    [Fact]
    public void A_frame_that_is_too_short_has_no_value_and_grows_when_one_is_put_in()
    {
        PdoLayout layout = Layout((0x2000, Unsigned16, 16), (0x2001, Unsigned8, 8));

        layout.Signals[1].Read(Bytes("01 02")).Should().BeNull();
        layout.Signals[1].TryParse("7", out PdoValue seven);
        CanFrame.Write(layout.Signals[1].Write(Bytes("01"), seven)).Should().Be("01 00 07");
        CanFrame.Write(layout.Signals[1].Write(Bytes("01 02 03 04"), seven)).Should().Be("01 02 07 04");
    }

    [Theory]
    [InlineData(CanOpenDataType.Unsigned8, 8, "256", PdoValueError.OutOfRange)]
    [InlineData(CanOpenDataType.Unsigned8, 8, "-1", PdoValueError.OutOfRange)]
    [InlineData(CanOpenDataType.Integer8, 8, "128", PdoValueError.OutOfRange)]
    [InlineData(CanOpenDataType.Integer8, 8, "0x100", PdoValueError.OutOfRange)]
    [InlineData(CanOpenDataType.Boolean, 1, "2", PdoValueError.OutOfRange)]
    [InlineData(CanOpenDataType.Real32, 32, "1e39", PdoValueError.OutOfRange)]
    [InlineData(CanOpenDataType.Real64, 64, "1e309", PdoValueError.OutOfRange)]
    [InlineData(CanOpenDataType.Unsigned8, 8, null, PdoValueError.NotANumber)]
    [InlineData(CanOpenDataType.Unsigned8, 8, "", PdoValueError.NotANumber)]
    [InlineData(CanOpenDataType.Unsigned8, 8, "1.5", PdoValueError.NotANumber)]
    [InlineData(CanOpenDataType.Real32, 32, "x", PdoValueError.NotANumber)]
    [InlineData(CanOpenDataType.Real32, 32, "2,5", PdoValueError.None)]
    [InlineData(CanOpenDataType.Real32, 32, "-Infinity", PdoValueError.None)]
    [InlineData(CanOpenDataType.Integer8, 8, "0xFF", PdoValueError.None)]
    public void A_value_that_does_not_fit_is_refused(ushort dataType, int bits, string? text, PdoValueError error)
        => Layout((0x2000, dataType, bits)).Signals[0].TryParse(text, out _).Should().Be(error);

    [Fact]
    public void Only_a_mapping_that_fits_a_frame_has_a_layout()
    {
        PdoLayout.ReadAll(Device((0x2000, CanOpenDataType.Unsigned64, 64), (0x2001, Unsigned8, 8))).Should().BeEmpty();
        PdoLayout.ReadAll(Device((0x2000, Unsigned8, 0))).Should().BeEmpty();
        PdoLayout.ReadAll(Device()).Should().BeEmpty();

        // The parameter says there is an entry, but has none.
        DeviceDocument empty = Device((0x2000, Unsigned8, 8));
        empty.ObjectDictionary.Objects[0x1A00].SubObjects.Remove(1);
        PdoLayout.ReadAll(empty).Should().BeEmpty();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Without_one_of_the_entries_that_are_counted_no_place_is_certain(byte missing)
    {
        DeviceDocument device = Device((0x2000, Unsigned8, 8), (0x2001, Unsigned8, 8), (0x2002, Unsigned8, 8));
        PdoLayout.ReadAll(device).Should().ContainSingle();

        device.ObjectDictionary.Objects[0x1A00].SubObjects.Remove(missing);

        PdoLayout.ReadAll(device).Should().BeEmpty();
    }

    [Theory]
    [InlineData(CanOpenDataType.Unsigned16, "010", "10")]
    [InlineData(CanOpenDataType.Unsigned16, "08", "8")]
    [InlineData(CanOpenDataType.Integer16, "-010", "-10")]
    [InlineData(CanOpenDataType.Unsigned16, "0x010", "16")]
    public void A_leading_zero_does_not_make_a_number_octal(ushort dataType, string text, string value)
    {
        Layout((0x2000, dataType, 16)).Signals[0].TryParse(text, out PdoValue parsed).Should().Be(PdoValueError.None);

        parsed.Text.Should().Be(value);
    }

    [Fact]
    public void The_data_type_is_that_of_the_object_or_sub_object_and_unknown_without_one()
    {
        DeviceDocument device = Device((0x2000, Unsigned8, 8));
        CanOpenObject record = Record(0x2001, "1", "0");
        record.SubObjects[1].DataType = Integer8;
        device.ObjectDictionary.Objects[0x2001] = record;
        CanOpenSubObject entry = device.ObjectDictionary.Objects[0x1A00].SubObjects[1];

        foreach ((string mapped, ushort? dataType) in new (string, ushort?)[]
        {
            ("0x20000008", Unsigned8), ("0x20000108", null), ("0x20010108", Integer8), ("0x20010208", null), ("0x30000008", null),
        })
        {
            entry.DefaultValue = mapped;
            PdoLayout.ReadAll(device)[0].Signals[0].DataType.Should().Be(dataType, mapped);
        }
    }

    [Theory]
    [InlineData("00 00 00 00", true)]
    [InlineData("00 00 80 3F", false)]
    [InlineData("00 00 00 3F", false)]
    [InlineData("00 00 80 7F", false)]
    public void A_REAL_is_the_same_as_a_whole_number_only_when_it_is_that_number(string frame, bool same)
    {
        PdoValue real = Layout((0x2000, CanOpenDataType.Real32, 32)).Signals[0].Read(Bytes(frame))!.Value;
        PdoValue whole = Layout((0x2000, CanOpenDataType.Unsigned32, 32)).Signals[0].Read(Bytes(frame))!.Value;

        real.MeansTheSameAs(whole).Should().Be(same);
        whole.MeansTheSameAs(real).Should().Be(same);
        real.MeansTheSameAs(real).Should().BeTrue();
        real.MeansTheSameAs(new PdoValue(PdoValueKind.Unsigned, 8, 1)).Should().Be(frame == "00 00 80 3F");
        new PdoValue(PdoValueKind.Unsigned, 8, 1).MeansTheSameAs(real).Should().Be(frame == "00 00 80 3F");
    }

    [Theory]
    [InlineData("$NODEID+0x180", null, 0x185u, true, (byte)5)]
    [InlineData("$NODEID+0x180", null, 0x200u, false, null)]
    [InlineData("$NODEID+0x40000180", (byte)5, 0x185u, true, null)]
    [InlineData("$NODEID+0x180", (byte)5, 0x186u, false, null)]
    [InlineData("0x80000181", null, 0x181u, true, null)]
    [InlineData("none", null, 0x181u, false, null)]
    public void The_identifier_tells_the_PDO(string cobId, byte? nodeId, uint identifier, bool found, byte? assumed)
    {
        IReadOnlyList<PdoLayout> layouts = PdoLayout.ReadAll(Device(cobId, nodeId, (0x2000, Unsigned8, 8)));

        (PdoLayout Layout, byte? NodeId)? match = PdoLayout.Find(layouts, new CanFrame(identifier, false, []));

        (match is not null).Should().Be(found);
        match?.NodeId.Should().Be(assumed);
        PdoLayout.Find(layouts, new CanFrame(identifier, true, [])).Should().BeNull();
        PdoLayout.Find(layouts, new CanFrame(null, false, [])).Should().BeNull();
    }

    [Theory]
    [InlineData("0x981", (byte)5)]
    [InlineData("$NODEID+0x980", null)]
    public void A_number_that_is_too_long_is_not_the_identifier_of_another_frame(string cobId, byte? nodeId)
        => PdoLayout.Find(PdoLayout.ReadAll(Device(cobId, nodeId, (0x2000, Unsigned8, 8))), new CanFrame(0x181, false, [])).Should().BeNull();

    // 0x7FB and node 5 are 0x800; no other node is to be assumed for a known one.
    [Theory]
    [InlineData((byte)5, false)]
    [InlineData(null, true)]
    public void Another_node_is_only_assumed_where_the_node_is_not_known(byte? nodeId, bool isFound)
    {
        (PdoLayout Layout, byte? NodeId)? match = PdoLayout.Find(PdoLayout.ReadAll(Device("$NODEID+0x7FB", nodeId, (0x2000, Unsigned8, 8))), new CanFrame(0x7FC, false, []));

        match.HasValue.Should().Be(isFound);
        match?.NodeId.Should().Be(1);
    }

    [Fact]
    public void Two_numbers_that_are_too_long_are_still_two()
    {
        PdoLayout Read(string cobId) => PdoLayout.ReadAll(Device(cobId, nodeId: 5, (0x2000, Unsigned8, 8)))[0];

        new PdoLayoutComparison(Read("0x981"), Read("0x982")).HasOtherIdentifier.Should().BeTrue();
        new PdoLayoutComparison(Read("0x981"), Read("0x0981")).HasOtherIdentifier.Should().BeFalse();
        new PdoLayoutComparison(Read("0x981"), Read("no number")).HasOtherIdentifier.Should().BeTrue();
    }

    [Fact]
    public void An_identifier_of_29_bits_and_a_PDO_without_a_COB_ID_are_told_apart()
    {
        DeviceDocument extended = Device("$NODEID+0x38FF0100", nodeId: null, (0x2000, Unsigned8, 8));
        PdoLayout.Find(PdoLayout.ReadAll(extended), new CanFrame(0x18FF0105, true, [])).Should().Match<(PdoLayout Layout, byte? NodeId)?>(m => m!.Value.NodeId == 5);

        extended.ObjectDictionary.Objects.Remove(0x1800);
        PdoLayout.Find(PdoLayout.ReadAll(extended), new CanFrame(0x18FF0105, true, [])).Should().BeNull();
    }

    [Fact]
    public void Of_several_PDOs_with_the_identifier_the_preferred_one_is_taken_that_is_switched_on()
    {
        PdoLayout Read(string cobId) => PdoLayout.ReadAll(Device(cobId, nodeId: null, (0x2000, Unsigned8, 8)))[0];
        PdoLayout off = Read("0x80000181");
        PdoLayout first = Read("0x181");
        PdoLayout second = Read("0x181");
        CanFrame frame = new(0x181, false, []);

        PdoLayout.Find([off, first, second], frame)!.Value.Layout.Should().BeSameAs(first);
        PdoLayout.Find([off, first, second], frame, second)!.Value.Layout.Should().BeSameAs(second);
        PdoLayout.Find([off, first, second], frame, off)!.Value.Layout.Should().BeSameAs(first);
    }

    [Fact]
    public void An_object_behind_the_end_of_the_frame_is_no_difference_unless_one_version_still_has_it()
    {
        PdoLayoutComparison comparison = new(Layout((0x2000, Unsigned8, 8), (0x2001, Unsigned8, 8)), Layout((0x2000, Unsigned8, 8), (0x2001, Integer16, 16)));

        comparison.Pairs[1].Differs(Bytes("01")).Should().BeFalse();
        comparison.Pairs[1].Differs(Bytes("01 02")).Should().BeTrue();

        PdoSignalPair alone = new(null, comparison.Pairs[1].Right);
        alone.ShowsDifference(Bytes("01 02")).Should().BeFalse("nothing of it is in the frame");
        alone.ShowsDifference(Bytes("01 02 00")).Should().BeTrue();
    }

    [Fact]
    public void The_same_layout_has_no_counterexample()
    {
        PdoLayout left = Layout((0x2000, Unsigned16, 16), (0x2001, CanOpenDataType.Real32, 32));
        PdoLayout right = Layout((0x2000, Unsigned16, 16), (0x2001, CanOpenDataType.Real32, 32), (0x0005, 0, 8));

        new PdoLayoutComparison(left, right).FindCounterexample().Should().BeNull();
    }

    [Fact]
    public void A_sign_that_is_new_is_found_although_nothing_moved()
    {
        PdoLayoutComparison comparison = new(Layout((0x2000, Unsigned16, 16), (0x2001, Unsigned8, 8)), Layout((0x2000, Integer16, 16), (0x2001, Unsigned8, 8)));

        IReadOnlyList<byte> frame = comparison.FindCounterexample()!;

        CanFrame.Write(frame).Should().Be("00 80 00");
        comparison.Pairs.Select(p => p.Differs(frame)).Should().Equal(true, false);
        comparison.Pairs[0].Left!.Read(frame)!.Value.Text.Should().Be("32768");
        comparison.Pairs[0].Right!.Read(frame)!.Value.Text.Should().Be("-32768");
        comparison.Pairs[0].Differs(Bytes("FF 7F 00")).Should().BeFalse();
    }

    [Fact]
    public void One_frame_shows_all_objects_that_moved()
    {
        PdoLayoutComparison comparison = new(
            Layout((0x2000, Unsigned8, 8), (0x2001, Unsigned8, 8), (0x2002, Unsigned8, 8)),
            Layout((0x2002, Unsigned8, 8), (0x2000, Unsigned8, 8), (0x2001, Unsigned8, 8)));

        IReadOnlyList<byte> frame = comparison.FindCounterexample()!;

        comparison.Pairs.Should().HaveCount(3).And.OnlyContain(p => p.Differs(frame));
    }

    [Fact]
    public void An_object_only_one_version_has_is_a_difference()
    {
        PdoLayoutComparison comparison = new(Layout((0x2000, Unsigned8, 8), (0x2001, Unsigned8, 8)), Layout((0x2000, Unsigned8, 8), (0x2002, Unsigned8, 8)));

        IReadOnlyList<byte> frame = comparison.FindCounterexample()!;

        comparison.Pairs.Select(p => (p.Left?.Address, p.Right?.Address)).Should().Equal(("0x2000:00", "0x2000:00"), ("0x2001:00", null), (null, "0x2002:00"));
        frame[1].Should().NotBe(0);
        comparison.Pairs.Select(p => p.Differs(frame)).Should().Equal(false, true, true);
    }

    [Theory]
    [InlineData("$NODEID+0x180", null, "$NODEID+0x40000180", null, false)]
    [InlineData("$NODEID+0x180", null, "$NODEID+0x280", null, true)]
    [InlineData("$NODEID+0x180", null, "0x17F+2*$NODEID", null, true)] // the same for node 1 only
    [InlineData("$NODEID+0x180", null, "$NODEID + 0x0180", null, false)]
    [InlineData("$NODEID+0x180", null, "$NODEID+0x180", (byte)5, false)]
    [InlineData("0x185", null, "$NODEID+0x180", null, false)]
    [InlineData("0x205", null, "$NODEID+0x180", null, true)]
    [InlineData("0x185", null, "0x186", null, true)]
    [InlineData("0x185", null, "0x20000185", null, true)]
    public void Another_identifier_is_told(string left, byte? leftNode, string right, byte? rightNode, bool differs)
    {
        PdoLayout Read(string cobId, byte? nodeId) => PdoLayout.ReadAll(Device(cobId, nodeId, (0x2000, Unsigned8, 8)))[0];

        new PdoLayoutComparison(Read(left, leftNode), Read(right, rightNode)).HasOtherIdentifier.Should().Be(differs);
        new PdoLayoutComparison(Read(right, rightNode), Read(left, leftNode)).HasOtherIdentifier.Should().Be(differs);
    }

    [Fact]
    public void Without_a_COB_ID_on_one_side_the_identifier_is_another()
    {
        DeviceDocument without = Device((0x2000, Unsigned8, 8));
        without.ObjectDictionary.Objects.Remove(0x1800);
        PdoLayout none = PdoLayout.ReadAll(without)[0];
        PdoLayout some = Layout((0x2000, Unsigned8, 8));

        new PdoLayoutComparison(none, none).HasOtherIdentifier.Should().BeFalse();
        new PdoLayoutComparison(none, some).HasOtherIdentifier.Should().BeTrue();
        new PdoLayoutComparison(some, none).HasOtherIdentifier.Should().BeTrue();
    }

    // Every pair of ways to place one object in two bytes, against all 65536 frames.
    [Fact]
    public void A_counterexample_is_found_exactly_when_there_is_one()
    {
        (ushort Type, int Bits)[] kinds = [(Unsigned8, 8), (Integer8, 8), (Unsigned8, 5), (Integer8, 5), (CanOpenDataType.VisibleString, 8)];
        PdoLayout[] layouts =
        [
            .. from kind in kinds
               from gap in new[] { 0, 1, 3, 8 }
               select Layout([.. gap == 0 ? Array.Empty<(ushort, ushort, int)>() : [((ushort)0x0005, (ushort)0, gap)], (0x2000, kind.Type, kind.Bits)]),
        ];
        byte[][] frames = [.. Enumerable.Range(0, 0x10000).Select(i => new[] { (byte)i, (byte)(i >> 8) })];

        foreach (PdoLayout left in layouts)
        {
            foreach (PdoLayout right in layouts)
            {
                PdoLayoutComparison comparison = new(left, right);
                bool exists = frames.Any(f => comparison.Pairs[0].Differs(f));

                IReadOnlyList<byte>? found = comparison.FindCounterexample();

                (found is not null).Should().Be(exists);
                (found is null || comparison.Pairs[0].Differs(found)).Should().BeTrue();
            }
        }
    }
}

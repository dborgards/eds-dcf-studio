using System.Globalization;
using EdsDcfNet.Models;
using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Templates;

namespace EdsDcfStudio.Core.Tests.Mapping;

public sealed class PdoReaderTests
{
    private static CanOpenObject Record(ushort index, params (byte SubIndex, string? Default)[] values)
    {
        CanOpenObject record = new() { Index = index, ObjectType = 9, ParameterName = index.ToString("X4", CultureInfo.InvariantCulture) };
        foreach ((byte subIndex, string? value) in values)
        {
            record.SubObjects[subIndex] = new CanOpenSubObject { SubIndex = subIndex, ParameterName = "Entry", DefaultValue = value };
        }

        return record;
    }

    private static DeviceDocument Eds(params CanOpenObject[] objects)
    {
        ElectronicDataSheet sheet = new();
        foreach (CanOpenObject item in objects)
        {
            sheet.ObjectDictionary.Objects[item.Index] = item;
        }

        return DeviceDocument.ForNewDataSheet("device.eds", sheet);
    }

    private static DeviceDocument Dcf(byte nodeId, params CanOpenObject[] objects)
    {
        DeviceConfigurationFile configuration = new();
        configuration.DeviceCommissioning.NodeId = nodeId;
        foreach (CanOpenObject item in objects)
        {
            configuration.ObjectDictionary.Objects[item.Index] = item;
        }

        return DeviceDocument.ForNewConfiguration("node.dcf", configuration);
    }

    [Fact]
    public void Receive_comes_before_transmit_and_each_is_in_order()
    {
        IReadOnlyList<Pdo> pdos = PdoReader.Read(Eds(Record(0x1A00), Record(0x1801), Record(0x19FF), Record(0x1600), Record(0x1403), Record(0x1400), Record(0x1C00)));

        pdos.Select(p => (p.Direction, p.Number, p.HasCommunication, p.HasMapping)).Should().Equal(
            (PdoDirection.Receive, 1, true, true),
            (PdoDirection.Receive, 4, true, false),
            (PdoDirection.Transmit, 1, false, true),
            (PdoDirection.Transmit, 2, true, false),
            (PdoDirection.Transmit, 512, true, false));
        pdos[0].Should().BeEquivalentTo(new { CommunicationIndex = 0x1400, MappingIndex = 0x1600 });
        pdos[^1].Should().BeEquivalentTo(new { CommunicationIndex = 0x19FF, MappingIndex = 0x1BFF });
    }

    [Fact]
    public void The_communication_parameter_says_when_it_is_sent()
    {
        Pdo pdo = PdoReader.Read(Eds(Record(0x1800, (0, "5"), (1, "$NODEID+0x40000180"), (2, "0xFF"), (3, "100"), (5, " ")))).Should().ContainSingle().Subject;

        pdo.CobId.Should().Be(new PdoCobId("$NODEID+0x40000180", null, false, false), "the node-ID of a device type is not known");
        pdo.TransmissionType.Should().Be(new PdoParameter(2, "0xFF", 255));
        pdo.InhibitTime.Should().Be(new PdoParameter(3, "100", 100));
        pdo.EventTimer.Should().BeNull("it has no value");
    }

    [Theory]
    [InlineData("$NODEID+0x180", 0x185, false, false)]
    [InlineData("$NODEID+0x80000180", 0x185, false, true)]
    [InlineData("0xC0000201", 0x201, false, true)]
    [InlineData("0x20012345", 0x12345, true, false)]
    [InlineData("nonsense", null, false, false)]
    public void The_COB_ID_is_an_identifier_and_flags(string raw, int? identifier, bool extended, bool switchedOff)
        => PdoReader.Read(Dcf(5, Record(0x1800, (1, raw))))[0].CobId
            .Should().Be(new PdoCobId(raw, (uint?)identifier, extended, switchedOff));

    [Theory]
    [InlineData("0x7FF", 0x7FF, false)]
    [InlineData("0x800", null, true)]
    [InlineData("0x985", null, true)] // its lower 11 bits are those of another frame
    [InlineData("0x40000985", null, true)] // bit 30 says something about remote frames
    [InlineData("0xC0000185", 0x185, false)]
    [InlineData("$NODEID+0x7FA", 0x7FF, false)]
    [InlineData("$NODEID+0x7FB", null, true)]
    [InlineData("0x20000985", 0x985, false)] // 29 bits
    public void A_number_that_needs_more_than_11_bits_is_no_identifier_without_bit_29(string raw, int? identifier, bool isTooLong)
    {
        PdoCobId cobId = PdoReader.Read(Dcf(5, Record(0x1800, (1, raw))))[0].CobId!;

        (cobId.Identifier, cobId.IsTooLong).Should().Be(((uint?)identifier, isTooLong));
    }

    [Fact]
    public void Without_a_node_ID_the_flags_of_the_COB_ID_are_known_all_the_same()
        => PdoReader.Read(Eds(Record(0x1400, (1, "$NODEID+0x80000200"))))[0].CobId
            .Should().Be(new PdoCobId("$NODEID+0x80000200", null, false, true));

    [Fact]
    public void Entries_follow_one_another_and_the_ones_not_counted_take_no_place()
    {
        Pdo pdo = PdoReader.Read(Eds(Record(0x1600, (0, "3"), (1, "0x60400010"), (2, "0x00050008"), (3, "0x607A0020"), (4, "0x60600008"))))[0];

        pdo.State.Should().Be(PdoMappingState.Mapped);
        pdo.Entries.Should().Equal(
            new PdoEntry(1, "0x60400010", new PdoMappingEntry(0x6040, 0, 16), 0),
            new PdoEntry(2, "0x00050008", new PdoMappingEntry(0x0005, 0, 8), 16),
            new PdoEntry(3, "0x607A0020", new PdoMappingEntry(0x607A, 0, 32), 24),
            new PdoEntry(4, "0x60600008", new PdoMappingEntry(0x6060, 0, 8), null));
        pdo.UsedBits.Should().Be(56);
        pdo.FreeBits.Should().Be(8);
    }

    [Fact]
    public void An_entry_that_is_empty_takes_no_bits_and_too_many_bits_leave_none_free()
    {
        Pdo pdo = PdoReader.Read(Eds(Record(0x1A00, (0, "4"), (1, "0x20000040"), (2, null), (3, "0"), (4, "0x20010010"))))[0];

        pdo.Entries.Select(e => (e.Raw, e.StartBit, e.BitLength)).Should().Equal(("0x20000040", 0, 64), ("", 64, 0), ("0", 64, 0), ("0x20010010", 64, 16));
        pdo.UsedBits.Should().Be(80);
        pdo.FreeBits.Should().Be(0);
    }

    [Theory]
    [InlineData("0", PdoMappingState.Off)]
    [InlineData("64", PdoMappingState.Mapped)]
    [InlineData("65", PdoMappingState.Invalid)]
    [InlineData("0xFE", PdoMappingState.Multiplexed)]
    [InlineData("255", PdoMappingState.Multiplexed)]
    [InlineData(null, PdoMappingState.Unknown)]
    public void Sub_index_0_says_what_the_mapping_is(string? count, PdoMappingState state)
    {
        Pdo pdo = PdoReader.Read(Eds(Record(0x1A00, (0, count), (1, "0x60410010"))))[0];

        pdo.State.Should().Be(state);
        pdo.UsedBits.Should().Be(state == PdoMappingState.Mapped ? 16 : 0);
        pdo.Entries.Should().ContainSingle();
    }

    [Fact]
    public void Of_a_configuration_the_configured_values_count()
    {
        CanOpenObject mapping = Record(0x1A00, (0, "1"), (1, "0x60410010"), (2, "0x60640020"));
        mapping.SubObjects[0].ParameterValue = "2";
        mapping.SubObjects[1].ParameterValue = "0x60610008";

        PdoReader.Read(Dcf(1, mapping))[0].Entries.Select(e => (e.Raw, e.StartBit)).Should().Equal(("0x60610008", 0), ("0x60640020", 8));
        PdoReader.Read(Eds(mapping))[0].Entries.Select(e => (e.Raw, e.StartBit)).Should().Equal(("0x60410010", 0), ("0x60640020", null));
    }

    [Fact]
    public void The_template_of_a_drive_has_one_of_each()
    {
        DeviceDocument document = new DeviceDocumentService().CreateFromTemplate(
            DeviceTemplates.All.Single(t => t.Id == "cia402"), new NewDeviceOptions("Vendor", "Drive"));

        PdoReader.Read(document).Select(p => (p.Direction, p.CobId!.Raw, p.Entries.Single().Raw, p.FreeBits)).Should().Equal(
            (PdoDirection.Receive, "$NODEID+0x200", "0x60400010", 48),
            (PdoDirection.Transmit, "$NODEID+0x180", "0x60410010", 48));
    }
}

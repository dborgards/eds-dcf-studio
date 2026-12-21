using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

/// <summary>Reading what an entry of a PDO mapping parameter points at.</summary>
public sealed class PdoMappingEntryTests
{
    [Theory]
    [InlineData("0x60410010", 0x6041, 0x00, 16)]
    [InlineData("0x63010110", 0x6301, 0x01, 16)]
    [InlineData("1614872592", 0x6041, 0x00, 16)]
    [InlineData("0x00050008", 0x0005, 0x00, 8)]
    public void A_value_is_index_sub_index_and_bit_length(string raw, int index, int subIndex, int bits)
        => PdoMappingEntry.Parse(raw).Should().Be(new PdoMappingEntry((ushort)index, (byte)subIndex, (byte)bits));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("0x00000000")]
    [InlineData("0x100000000")]
    [InlineData("-1")]
    [InlineData("$NODEID+1")]
    [InlineData("abc")]
    public void No_value_zero_and_text_that_is_not_32_bits_map_nothing(string? raw)
        => PdoMappingEntry.Parse(raw).Should().BeNull();

    [Fact]
    public void An_expression_with_the_node_id_is_resolved_when_the_node_id_is_known()
    {
        PdoMappingEntry.Parse("$NODEID+0x60410010", 2).Should().Be(new PdoMappingEntry(0x6041, 0x00, 0x12));
        PdoMappingEntry.Parse("$NODEID+0x60410010").Should().BeNull("without a node-ID no number is invented");
    }

    [Fact]
    public void A_data_type_fills_a_gap()
    {
        PdoMappingEntry.Parse("0x00050008")!.Value.IsDummy.Should().BeTrue();
        PdoMappingEntry.Parse("0x60410010")!.Value.IsDummy.Should().BeFalse();
    }

    [Theory]
    [InlineData(0x15FF, false)]
    [InlineData(0x1600, true)]
    [InlineData(0x17FF, true)]
    [InlineData(0x1800, false)]
    [InlineData(0x19FF, false)]
    [InlineData(0x1A00, true)]
    [InlineData(0x1BFF, true)]
    [InlineData(0x1C00, false)]
    public void The_mapping_parameters_are_0x1600_to_0x17FF_and_0x1A00_to_0x1BFF(int index, bool expected)
        => PdoMappingEntry.IsMappingParameter((ushort)index).Should().Be(expected);
}

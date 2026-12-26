using System.Globalization;
using EdsDcfNet;
using EdsDcfNet.Utilities;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

public sealed class ValueNotationTests
{
    private const ushort Unsigned8 = CanOpenDataType.Unsigned8;
    private const ushort Unsigned32 = CanOpenDataType.Unsigned32;
    private const ushort Integer8 = CanOpenDataType.Integer8;

    [Theory]
    [InlineData("0x1F", Unsigned8, "31")]
    [InlineData("0X1f", Unsigned8, "31")]
    [InlineData("31", Unsigned8, "0x1F")]
    [InlineData("0", Unsigned8, "0x0")]
    [InlineData("0xFFFFFFFF", Unsigned32, "4294967295")]
    [InlineData("18446744073709551615", CanOpenDataType.Unsigned64, "0xFFFFFFFFFFFFFFFF")]
    public void An_integer_shows_the_other_notation_beside_the_one_written(string raw, ushort dataType, string other)
    {
        ValueNotation? notation = ValueNotation.Describe(raw, dataType, nodeId: null);

        notation.Should().Be(new ValueNotation(raw, other));
    }

    [Fact]
    public void A_leading_zero_is_octal_as_cia_306_defines_it()
    {
        ValueNotation.Describe("010", Unsigned8, null)!.Other.Should().Be("8 · 0x8");
        ValueNotation.Describe("09", Unsigned8, null)!.Other.Should().BeNull("9 is no octal digit");
    }

    [Fact]
    public void A_negative_number_shows_its_bit_pattern_when_the_data_type_gives_the_width()
    {
        ValueNotation.Describe("-1", Integer8, null)!.Other.Should().Be("0xFF");
        ValueNotation.Describe("-1000", CanOpenDataType.Integer16, null)!.Other.Should().Be("0xFC18");
        ValueNotation.Describe("-1", dataType: null, nodeId: null)!.Other.Should().BeNull("the width is unknown");
    }

    [Theory]
    [InlineData("1.5", CanOpenDataType.Real32)]
    [InlineData("1", CanOpenDataType.Real32)]
    [InlineData("0x10", CanOpenDataType.VisibleString)]
    [InlineData("10", CanOpenDataType.Domain)]
    [InlineData("0x10", CanOpenDataType.OctetString)]
    public void A_value_of_a_type_that_is_not_an_integer_shows_only_the_raw_text(string raw, ushort dataType)
        => ValueNotation.Describe(raw, dataType, null).Should().Be(new ValueNotation(raw, null));

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void Nothing_written_is_nothing_to_describe(string? raw)
        => ValueNotation.Describe(raw, Unsigned8, null).Should().BeNull();

    [Theory]
    [InlineData("abc")]
    [InlineData("0x")]
    [InlineData("0xZZ")]
    [InlineData("1.5")]
    public void Text_that_is_no_integer_literal_is_left_alone(string raw)
        => ValueNotation.Describe(raw, Unsigned8, null)!.Other.Should().BeNull();

    [Fact]
    public void A_node_id_expression_is_resolved_with_the_node_id_of_a_dcf()
    {
        ValueNotation.Describe("$NODEID+0x200", Unsigned32, nodeId: 1)!.Other.Should().Be("0x201 · 513");
        ValueNotation.Describe("$NODEID+0x200", dataType: null, nodeId: 5)!.Other.Should().Be("0x205 · 517");
        ValueNotation.Describe("$NODEID", Unsigned32, nodeId: 127)!.Other.Should().Be("0x7F · 127");
        ValueNotation.Describe("$NODEID+0x200+1", Unsigned32, nodeId: 2)!.Other.Should().Be("0x203 · 515");
    }

    [Fact]
    public void A_node_id_expression_can_resolve_to_a_negative_number()
        => ValueNotation.Describe("$NODEID-2", Integer8, nodeId: 1)!.Other.Should().Be("-1");

    [Fact]
    public void Without_a_node_id_an_expression_stays_unresolved()
    {
        ValueNotation.Describe("$NODEID+0x200", Unsigned32, nodeId: null).Should().Be(new ValueNotation("$NODEID+0x200", null));
    }

    [Fact]
    public void An_expression_with_a_factor_is_evaluated()
        => ValueNotation.Describe("0xFF+2*$NODEID", Unsigned32, nodeId: 28)!.Other.Should().Be(ValueNotation.Describe("$NODEID+0x11B", Unsigned32, nodeId: 28)!.Other).And.NotBeNull();

    [Fact]
    public void An_expression_the_library_cannot_evaluate_is_shown_as_written()
        => ValueNotation.Describe("$NODEID+foo", Unsigned32, nodeId: 1).Should().Be(new ValueNotation("$NODEID+foo", null));

    [Theory]
    [InlineData("$NODEID/2")]
    [InlineData("$NODEID+")]
    [InlineData("$NODEID+0x")]
    public void An_expression_the_library_rejects_is_shown_as_written(string expression)
    {
        ValueNotation.Describe(expression, Unsigned32, nodeId: 1).Should().Be(new ValueNotation(expression, null));
        ValueNotation.Describe(expression, dataType: null, nodeId: 1).Should().Be(new ValueNotation(expression, null));
    }

    [Theory]
    [InlineData("-128", "0x80")]
    [InlineData("-129", null)]
    [InlineData("-256", null)]
    [InlineData("-1000", null)]
    public void A_negative_number_shows_its_bit_pattern_only_when_the_type_can_hold_it(string raw, string? other)
        => ValueNotation.Describe(raw, Integer8, nodeId: null)!.Other.Should().Be(other);

    [Theory]
    [InlineData("0xFF", CanOpenDataType.Integer8, "-1")]
    [InlineData("0xFD", CanOpenDataType.Integer8, "-3")]
    [InlineData("0x80", CanOpenDataType.Integer8, "-128")]
    [InlineData("0x7F", CanOpenDataType.Integer8, "127")]
    [InlineData("0x00FF", CanOpenDataType.Integer8, "-1")]
    [InlineData("0xFC18", CanOpenDataType.Integer16, "-1000")]
    [InlineData("0xFF", CanOpenDataType.Integer16, "255")]
    [InlineData("0xFFFFFF", CanOpenDataType.Integer24, "-1")]
    [InlineData("0x800000", CanOpenDataType.Integer32, "8388608")]
    [InlineData("0xFFFFFFFF", CanOpenDataType.Integer32, "-1")]
    [InlineData("0xFFFFFFFFFF", CanOpenDataType.Integer40, "-1")]
    [InlineData("0xFFFFFFFFFFFF", CanOpenDataType.Integer48, "-1")]
    [InlineData("0xFFFFFFFFFFFFFF", CanOpenDataType.Integer56, "-1")]
    [InlineData("0xFFFFFFFFFFFFFFFF", CanOpenDataType.Integer64, "-1")]
    [InlineData("0xFF", CanOpenDataType.Unsigned8, "255")]
    [InlineData("0377", CanOpenDataType.Integer8, "-1 · 0xFF")]
    [InlineData("0200", CanOpenDataType.Integer8, "-128 · 0x80")]
    [InlineData("0377", CanOpenDataType.Integer16, "255 · 0xFF")]
    public void A_hexadecimal_or_octal_literal_of_a_signed_type_is_its_bit_pattern(string raw, ushort dataType, string other)
    {
        ValueNotation.Describe(raw, dataType, nodeId: null).Should().Be(new ValueNotation(raw, other));

        // The number is the one EdsDcfNet reads.
        Convert.ToString(CanOpenValueConverter.Parse(raw, dataType, null), CultureInfo.InvariantCulture)
            .Should().Be(other.Split(' ')[0]);
    }

    [Theory]
    [InlineData("0x100", CanOpenDataType.Integer8)]
    [InlineData("0x1FF", CanOpenDataType.Integer8)]
    [InlineData("0400", CanOpenDataType.Integer8)]
    [InlineData("128", CanOpenDataType.Integer8)]
    [InlineData("0x1000000", CanOpenDataType.Integer24)]
    [InlineData("0x10000000000000000", CanOpenDataType.Integer64)]
    public void A_number_too_wide_for_a_signed_type_has_no_other_notation_as_the_library_reads_none(string raw, ushort dataType)
    {
        ValueNotation.Describe(raw, dataType, nodeId: null)!.Other.Should().BeNull();

        Action read = () => CanOpenValueConverter.Parse(raw, dataType, null);
        read.Should().Throw<OverflowException>();
    }
}

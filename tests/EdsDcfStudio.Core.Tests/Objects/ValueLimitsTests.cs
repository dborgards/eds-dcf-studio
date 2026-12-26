using EdsDcfNet;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

public sealed class ValueLimitsTests
{
    [Theory]
    [InlineData("0", true)]
    [InlineData("1000", true)]
    [InlineData("0x3E8", true)]
    [InlineData("01750", true)] // octal 1000
    [InlineData("1001", false)]
    [InlineData("0x3E9", false)]
    [InlineData("", true)]
    [InlineData(null, true)]
    public void An_unsigned_value_is_held_against_both_limits(string? value, bool allowed)
    {
        ValueLimits limits = ValueLimits.Of(CanOpenDataType.Unsigned16, "0", "1000", nodeId: null)!;

        limits.Range.Should().Be("0\u00A0…\u00A01000");
        limits.Allows(value).Should().Be(allowed);
    }

    [Theory]
    [InlineData("-1", true)]
    [InlineData("0xFF", true)] // the bit pattern of -1
    [InlineData("0x9C", true)] // -100
    [InlineData("0x9B", false)] // -101
    [InlineData("11", false)]
    public void A_signed_value_and_limit_may_be_written_as_a_bit_pattern(string value, bool allowed)
    {
        ValueLimits limits = ValueLimits.Of(CanOpenDataType.Integer8, "0x9C", "10", nodeId: null)!;

        limits.Range.Should().Be("-100\u00A0…\u00A010");
        limits.Allows(value).Should().Be(allowed);
    }

    [Fact]
    public void A_missing_limit_leaves_that_end_to_the_data_type()
    {
        ValueLimits.Of(CanOpenDataType.Unsigned8, "5", null, null)!.Range.Should().Be("5\u00A0…\u00A0255");
        ValueLimits.Of(CanOpenDataType.Integer16, null, "5", null)!.Range.Should().Be("-32768\u00A0…\u00A05");
        ValueLimits.Of(CanOpenDataType.Unsigned8, "5", " ", null)!.Allows("4").Should().BeFalse();
    }

    [Theory]
    [InlineData("0x205", true)]
    [InlineData("0x204", false)]
    [InlineData("$NODEID+0x200", true)]
    [InlineData("$NODEID+0x300", false)]
    [InlineData("0x200+2*$NODEID", true)]
    [InlineData("0x300+2*$NODEID", false)]
    public void Formulas_are_evaluated_with_the_node_id(string value, bool allowed)
    {
        ValueLimits limits = ValueLimits.Of(CanOpenDataType.Unsigned32, "$NODEID+0x200", "$NODEID+0x27F", nodeId: 5)!;

        limits.Range.Should().Be("517\u00A0…\u00A0644");
        limits.Allows(value).Should().Be(allowed);
    }

    [Fact]
    public void A_formula_that_does_not_fit_the_type_is_outside_the_limits()
        => ValueLimits.Of(CanOpenDataType.Unsigned8, "0", "100", nodeId: 5)!.Allows("$NODEID+0x200").Should().BeFalse();

    [Fact]
    public void Without_a_node_id_a_formula_limit_is_not_applied()
    {
        ValueLimits.Of(CanOpenDataType.Unsigned32, "$NODEID+0x200", null, nodeId: null).Should().BeNull();
        ValueLimits limits = ValueLimits.Of(CanOpenDataType.Unsigned32, "$NODEID+0x200", "1000", nodeId: null)!;
        limits.Range.Should().Be("0\u00A0…\u00A01000");
        limits.Allows("$NODEID+0x900").Should().BeTrue("the value cannot be evaluated either");
    }

    [Theory]
    [InlineData(CanOpenDataType.Unsigned8, null, null)]
    [InlineData(CanOpenDataType.Unsigned8, "abc", "300")]
    [InlineData(CanOpenDataType.Unsigned8, "20", "10")] // reversed: VAL002 says so
    [InlineData(CanOpenDataType.VisibleString, "0", "10")]
    [InlineData(CanOpenDataType.Real32, "0x3F800000", null)] // a bit pattern the library does not compare
    public void Limits_that_cannot_be_applied_give_no_check(ushort dataType, string? low, string? high)
        => ValueLimits.Of(dataType, low, high, nodeId: 1).Should().BeNull();

    [Fact]
    public void An_entry_without_a_data_type_has_no_limits()
        => ValueLimits.Of(null, "0", "1", null).Should().BeNull();

    [Theory]
    [InlineData(CanOpenDataType.Real32, "1.5", true)]
    [InlineData(CanOpenDataType.Real32, "2.5", true)]
    [InlineData(CanOpenDataType.Real32, "2.6", false)]
    [InlineData(CanOpenDataType.Real64, "1e1", false)]
    [InlineData(CanOpenDataType.Real64, "0x3FF0000000000000", true)]
    public void Real_values_are_compared(ushort dataType, string value, bool allowed)
        => ValueLimits.Of(dataType, "-0.5", "2.5", null)!.Allows(value).Should().Be(allowed);

    [Fact]
    public void A_real_range_with_one_limit_says_which()
    {
        ValueLimits.Of(CanOpenDataType.Real32, "0.5", null, null)!.Range.Should().Be("≥\u00A00.5");
        ValueLimits.Of(CanOpenDataType.Real32, null, "10", null)!.Range.Should().Be("≤\u00A010");
        ValueLimits.Of(CanOpenDataType.Real32, "0.5", "10", null)!.Range.Should().Be("0.5\u00A0…\u00A010");
    }

    [Fact]
    public void Booleans_written_in_hexadecimal_are_read()
    {
        ValueLimits limits = ValueLimits.Of(CanOpenDataType.Boolean, "0x1", null, null)!;

        limits.Allows("0x1").Should().BeTrue();
        limits.Allows("0").Should().BeFalse();
    }

    [Fact]
    public void A_formula_beyond_the_data_type_is_outside_also_where_no_limit_is_written()
    {
        // UNSIGNED8 with a low limit only: the range shown ends at 255.
        ValueLimits limits = ValueLimits.Of(CanOpenDataType.Unsigned8, "1", null, 5)!;

        limits.Range.Should().Be("1\u00A0…\u00A0255");
        limits.Allows("$NODEID+0x10").Should().BeTrue();
        limits.Allows("0x200+2*$NODEID").Should().BeFalse();
        limits.Allows("$NODEID+0x200").Should().BeFalse();
    }

    [Fact]
    public void A_REAL32_limit_is_shown_as_it_was_written()
    {
        ValueLimits limits = ValueLimits.Of(CanOpenDataType.Real32, "0.1", "2.5", null)!;

        limits.Range.Should().Be("0.1\u00A0…\u00A02.5");
        limits.Allows("0.1").Should().BeTrue();
        limits.Allows("3").Should().BeFalse();
    }
}

using EdsDcfNet;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

public sealed class ValueInputTests
{
    [Theory]
    [InlineData(CanOpenDataType.Unsigned8, "0")]
    [InlineData(CanOpenDataType.Unsigned8, "255")]
    [InlineData(CanOpenDataType.Unsigned8, "0xFF")]
    [InlineData(CanOpenDataType.Unsigned8, "0xff")]
    [InlineData(CanOpenDataType.Unsigned8, "0377")]
    [InlineData(CanOpenDataType.Unsigned16, "0x10")]
    [InlineData(CanOpenDataType.Unsigned32, "4294967295")]
    [InlineData(CanOpenDataType.Unsigned32, "0xFFFFFFFF")]
    [InlineData(CanOpenDataType.Unsigned64, "18446744073709551615")]
    [InlineData(CanOpenDataType.Unsigned64, "0xFFFFFFFFFFFFFFFF")]
    [InlineData(CanOpenDataType.Integer8, "-128")]
    [InlineData(CanOpenDataType.Integer8, "127")]
    [InlineData(CanOpenDataType.Integer16, "-32768")]
    [InlineData(CanOpenDataType.Integer32, "-2147483648")]
    [InlineData(CanOpenDataType.Integer64, "-9223372036854775808")]
    [InlineData(CanOpenDataType.Integer64, "9223372036854775807")]
    [InlineData(CanOpenDataType.Unsigned24, "16777215")]
    [InlineData(CanOpenDataType.Boolean, "0")]
    [InlineData(CanOpenDataType.Boolean, "1")]
    [InlineData(CanOpenDataType.Boolean, "0x1")]
    [InlineData(CanOpenDataType.Integer8, "0xFF")]
    [InlineData(CanOpenDataType.Integer16, "0x8000")]
    [InlineData(CanOpenDataType.Integer32, "0xFFFFFFFF")]
    [InlineData(CanOpenDataType.Integer8, "0377")]
    [InlineData(CanOpenDataType.Integer16, "0177777")]
    public void An_integer_in_range_is_accepted_in_any_notation(ushort dataType, string input)
    {
        ValueInputResult result = ValueInput.Check(input, dataType);

        result.IsValid.Should().BeTrue();
        result.Value.Should().Be(input);
    }

    [Theory]
    [InlineData(CanOpenDataType.Unsigned8, "256")]
    [InlineData(CanOpenDataType.Unsigned8, "0x100")]
    [InlineData(CanOpenDataType.Unsigned8, "-1")]
    [InlineData(CanOpenDataType.Unsigned16, "65536")]
    [InlineData(CanOpenDataType.Unsigned32, "4294967296")]
    [InlineData(CanOpenDataType.Unsigned64, "18446744073709551616")]
    [InlineData(CanOpenDataType.Integer8, "128")]
    [InlineData(CanOpenDataType.Integer8, "-129")]
    [InlineData(CanOpenDataType.Integer8, "0x100")]
    [InlineData(CanOpenDataType.Integer8, "0400")]
    [InlineData(CanOpenDataType.Integer32, "2147483648")]
    [InlineData(CanOpenDataType.Integer64, "9223372036854775808")]
    [InlineData(CanOpenDataType.Boolean, "2")]
    [InlineData(CanOpenDataType.Boolean, "-1")]
    [InlineData(CanOpenDataType.Unsigned24, "16777216")]
    public void An_integer_outside_the_range_of_its_type_is_refused_with_the_range(ushort dataType, string input)
    {
        ValueInputResult result = ValueInput.Check(input, dataType);

        result.Problem.Should().Be(ValueInputProblem.OutOfRange);
        result.Range.Should().Be(DataTypeLimits.Of(dataType)!.Range);
        result.Value.Should().BeNull();
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1.5")]
    [InlineData("0x")]
    [InlineData("0xZZ")]
    [InlineData("089")]
    [InlineData("1 2")]
    [InlineData("--1")]
    [InlineData("0x1.8")]
    [InlineData("1e3")]
    [InlineData("NODEID+1")]
    [InlineData("0x180+$NODEID")]
    [InlineData("Node $NODEID")]
    public void Text_that_is_no_integer_is_refused_for_an_integer_type(string input)
        => ValueInput.Check(input, CanOpenDataType.Unsigned32).Problem.Should().Be(ValueInputProblem.NotAnInteger);

    [Theory]
    [InlineData("$NODEID")]
    [InlineData("$NODEID+0x200")]
    [InlineData("$NODEID + 0x180")]
    [InlineData("$nodeid+1")]
    [InlineData("$NODEID+0x80000000")]
    [InlineData("$NODEID*2+0xFF")]
    [InlineData("0xFF+2*$NODEID")]
    [InlineData("2*$nodeid")]
    public void An_expression_with_the_node_id_is_accepted_for_an_integer_type(string input)
    {
        ValueInputResult result = ValueInput.Check(input, CanOpenDataType.Unsigned32);

        result.IsValid.Should().BeTrue();
        result.Value.Should().Be(input);
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("-0.25")]
    [InlineData("3")]
    [InlineData("1e3")]
    [InlineData("1.5E-3")]
    public void A_float_literal_is_accepted_for_a_real_type(string input)
    {
        ValueInput.Check(input, CanOpenDataType.Real32).IsValid.Should().BeTrue();
        ValueInput.Check(input, CanOpenDataType.Real64).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1,5")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("0xZZ")]
    [InlineData("1.5.2")]
    public void Text_that_is_no_float_is_refused_for_a_real_type(string input)
        => ValueInput.Check(input, CanOpenDataType.Real64).Problem.Should().Be(ValueInputProblem.NotAReal);

    [Fact]
    public void A_number_too_large_for_a_single_is_refused_for_real32_only()
    {
        ValueInput.Check("1e39", CanOpenDataType.Real32).Problem.Should().Be(ValueInputProblem.NotAReal);
        ValueInput.Check("1e39", CanOpenDataType.Real64).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(CanOpenDataType.VisibleString)]
    [InlineData(CanOpenDataType.OctetString)]
    [InlineData(CanOpenDataType.UnicodeString)]
    [InlineData(CanOpenDataType.Domain)]
    [InlineData(CanOpenDataType.TimeOfDay)]
    [InlineData(0x0040)]
    public void Strings_and_other_types_accept_any_text(ushort dataType)
        => ValueInput.Check("anything = at; all", dataType).Value.Should().Be("anything = at; all");

    [Fact]
    public void Without_a_data_type_any_text_is_accepted()
        => ValueInput.Check("whatever", null).Value.Should().Be("whatever");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_input_is_valid_and_means_no_value(string? input)
    {
        ushort[] types = [CanOpenDataType.Unsigned8, CanOpenDataType.Real32, CanOpenDataType.VisibleString];

        types.Select(type => ValueInput.Check(input, type))
            .Should().AllSatisfy(result =>
            {
                result.IsValid.Should().BeTrue();
                result.Value.Should().BeNull();
            });
    }

    [Theory]
    [InlineData("line one\nline two")]
    [InlineData("line one\r\nline two")]
    [InlineData("a\rb")]
    public void A_line_break_is_refused_for_every_type(string input)
    {
        ValueInput.Check(input, CanOpenDataType.VisibleString).Problem.Should().Be(ValueInputProblem.NotSingleLine);
        ValueInput.Check(input, CanOpenDataType.Unsigned8).Problem.Should().Be(ValueInputProblem.NotSingleLine);
        ValueInput.Check(input, null).Problem.Should().Be(ValueInputProblem.NotSingleLine);
    }

    [Fact]
    public void The_text_is_trimmed_and_otherwise_stored_as_typed()
    {
        ValueInput.Check("  0x10 ", CanOpenDataType.Unsigned8).Value.Should().Be("0x10");
        ValueInput.Check("  0X1f", CanOpenDataType.Unsigned8).Value.Should().Be("0X1f");
        ValueInput.Check(" 010 ", CanOpenDataType.Unsigned8).Value.Should().Be("010");
        ValueInput.Check("  Some name ", CanOpenDataType.VisibleString).Value.Should().Be("Some name");
    }

    [Theory]
    [InlineData(CanOpenDataType.Real32, "0x3F800000", true)]
    [InlineData(CanOpenDataType.Real32, "0x100000000", false)]
    [InlineData(CanOpenDataType.Real64, "0x3FF0000000000000", true)]
    [InlineData(CanOpenDataType.Real64, "0x10000000000000000", false)]
    public void A_real_may_be_written_as_its_bit_pattern_in_hexadecimal(ushort dataType, string input, bool valid)
        => ValueInput.Check(input, dataType).IsValid.Should().Be(valid);

    [Theory]
    [InlineData("0", "0")]
    [InlineData(" 255 ", "255")]
    [InlineData("010", "010")]
    public void A_file_number_is_a_decimal_byte(string input, string stored)
        => ValueInput.CheckFileNumber(input).Should().Be(new ValueInputResult(ValueInputProblem.None, stored));

    [Theory]
    [InlineData("", ValueInputProblem.NotAnInteger)]
    [InlineData(null, ValueInputProblem.NotAnInteger)]
    [InlineData("0x10", ValueInputProblem.NotAnInteger)]
    [InlineData("$NODEID", ValueInputProblem.NotAnInteger)]
    [InlineData("-1", ValueInputProblem.NotAnInteger)]
    [InlineData("1.0", ValueInputProblem.NotAnInteger)]
    [InlineData("one", ValueInputProblem.NotAnInteger)]
    [InlineData("256", ValueInputProblem.OutOfRange)]
    [InlineData("300", ValueInputProblem.OutOfRange)]
    public void Anything_else_is_no_file_number(string? input, ValueInputProblem problem)
        => ValueInput.CheckFileNumber(input).Problem.Should().Be(problem);

    [Theory]
    [InlineData("0", 64u, false, "0")]
    [InlineData(" 64 ", 64u, false, "64")]
    [InlineData("427", uint.MaxValue, true, "427")]
    [InlineData("0x1aB", uint.MaxValue, true, "427")]
    [InlineData("0XFFFFFFFF", uint.MaxValue, true, "4294967295")]
    public void A_device_number_is_accepted_as_a_decimal_value(string input, uint maximum, bool hexadecimal, string value)
        => ValueInput.CheckUnsigned(input, maximum, hexadecimal).Should().Be(new ValueInputResult(ValueInputProblem.None, value));

    [Theory]
    [InlineData("", ValueInputProblem.NotAnInteger)]
    [InlineData(null, ValueInputProblem.NotAnInteger)]
    [InlineData("$NODEID", ValueInputProblem.NotAnInteger)]
    [InlineData("-1", ValueInputProblem.NotAnInteger)]
    [InlineData("1.0", ValueInputProblem.NotAnInteger)]
    [InlineData("010", ValueInputProblem.NotAnInteger)]
    [InlineData("0x", ValueInputProblem.NotAnInteger)]
    [InlineData("0x10", ValueInputProblem.NotAnInteger)]
    [InlineData("65", ValueInputProblem.OutOfRange)]
    [InlineData("99999999999999999999", ValueInputProblem.OutOfRange)]
    public void Anything_else_is_no_decimal_device_number(string? input, ValueInputProblem problem)
        => ValueInput.CheckUnsigned(input, 64, allowHexadecimal: false).Problem.Should().Be(problem);

    [Fact]
    public void A_device_number_that_is_too_large_names_the_range()
        => ValueInput.CheckUnsigned("0x100000000", uint.MaxValue, allowHexadecimal: true)
            .Should().Be(new ValueInputResult(ValueInputProblem.OutOfRange, null, "0 … 4294967295"));
}

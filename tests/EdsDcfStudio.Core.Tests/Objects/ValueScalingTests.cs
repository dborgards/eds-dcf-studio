using EdsDcfNet;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

/// <summary>A value times a factor plus an offset, in the notation it is written in.</summary>
public sealed class ValueScalingTests
{
    [Theory]
    [InlineData("500", CanOpenDataType.Unsigned16, "2", "5", "1005", false)]
    [InlineData("0x0A", CanOpenDataType.Unsigned16, "3", "0", "0x1E", false)]
    [InlineData("0xFF", CanOpenDataType.Integer8, "10", "0", "0xF6", false)]
    [InlineData("10", CanOpenDataType.Integer16, "-1", "0", "-10", false)]
    [InlineData("5", CanOpenDataType.Unsigned8, "0.5", "0", "3", true)]
    [InlineData("-5", CanOpenDataType.Integer8, "0.5", "0", "-3", true)]
    [InlineData("0x0A", CanOpenDataType.Unsigned8, "1", "0.2", "0x0A", true)]
    [InlineData("18446744073709551614", CanOpenDataType.Unsigned64, "1", "1", "18446744073709551615", false)]
    [InlineData("0.1", CanOpenDataType.Real32, "3", "0", "0.3", false)]
    [InlineData("1.50", CanOpenDataType.Real64, "1", "0", "1.50", false)]
    [InlineData("0", CanOpenDataType.Real64, "2", "1.5", "1.5", false)]
    [InlineData("1e300", CanOpenDataType.Real64, "2", "0", "2E+300", false)]
    [InlineData("1e-12", CanOpenDataType.Real64, "2", "0", "2E-12", false)]
    public void A_number_is_calculated_in_its_own_notation(
        string value, ushort dataType, string factor, string offset, string expected, bool isRounded)
    {
        ScaledValue scaled = Scale(value, dataType, factor, offset)!;

        scaled.Result.Should().Be(new ValueInputResult(ValueInputProblem.None, expected));
        scaled.IsRounded.Should().Be(isRounded);
    }

    [Theory]
    [InlineData("200", CanOpenDataType.Unsigned8, "2", ValueInputProblem.OutOfRange)]
    [InlineData("0x0A", CanOpenDataType.Unsigned8, "-1", ValueInputProblem.OutOfRange)]
    [InlineData("18446744073709551615", CanOpenDataType.Unsigned64, "70000000000000000000", ValueInputProblem.OutOfRange)]
    [InlineData("3e38", CanOpenDataType.Real32, "2", ValueInputProblem.NotAReal)]
    public void A_result_the_data_type_cannot_hold_is_refused(string value, ushort dataType, string factor, ValueInputProblem problem)
        => Scale(value, dataType, factor, "0")!.Result.Problem.Should().Be(problem);

    [Theory]
    [InlineData(null, CanOpenDataType.Unsigned8)]
    [InlineData(" ", CanOpenDataType.Unsigned8)]
    [InlineData("$NODEID+1", CanOpenDataType.Unsigned32)]
    [InlineData("300", CanOpenDataType.Unsigned8)]
    [InlineData("1", CanOpenDataType.Boolean)]
    [InlineData("0x3F800000", CanOpenDataType.Real32)]
    [InlineData("10", CanOpenDataType.VisibleString)]
    [InlineData("0xFFFFFFFFFF", null)]
    public void Without_a_number_there_is_nothing_to_calculate(string? value, ushort? dataType)
        => Scale(value, dataType, "2", "0").Should().BeNull();

    private static ScaledValue? Scale(string? value, ushort? dataType, string factor, string offset)
        => ValueScaling.Scale(
            value, dataType,
            decimal.Parse(factor, System.Globalization.CultureInfo.InvariantCulture),
            decimal.Parse(offset, System.Globalization.CultureInfo.InvariantCulture));
}

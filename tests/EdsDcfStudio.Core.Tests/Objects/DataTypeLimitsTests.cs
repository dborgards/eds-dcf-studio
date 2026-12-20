using EdsDcfNet;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

public sealed class DataTypeLimitsTests
{
    [Theory]
    [InlineData(CanOpenDataType.Boolean, 1, "0 … 1")]
    [InlineData(CanOpenDataType.Integer8, 8, "-128 … 127")]
    [InlineData(CanOpenDataType.Integer16, 16, "-32768 … 32767")]
    [InlineData(CanOpenDataType.Integer24, 24, "-8388608 … 8388607")]
    [InlineData(CanOpenDataType.Integer32, 32, "-2147483648 … 2147483647")]
    [InlineData(CanOpenDataType.Integer40, 40, "-549755813888 … 549755813887")]
    [InlineData(CanOpenDataType.Integer64, 64, "-9223372036854775808 … 9223372036854775807")]
    [InlineData(CanOpenDataType.Unsigned8, 8, "0 … 255")]
    [InlineData(CanOpenDataType.Unsigned16, 16, "0 … 65535")]
    [InlineData(CanOpenDataType.Unsigned24, 24, "0 … 16777215")]
    [InlineData(CanOpenDataType.Unsigned32, 32, "0 … 4294967295")]
    [InlineData(CanOpenDataType.Unsigned48, 48, "0 … 281474976710655")]
    [InlineData(CanOpenDataType.Unsigned56, 56, "0 … 72057594037927935")]
    [InlineData(CanOpenDataType.Unsigned64, 64, "0 … 18446744073709551615")]
    public void An_integer_type_has_a_bit_length_and_a_range(ushort dataType, int bits, string range)
        => DataTypeLimits.Of(dataType).Should().Be(new DataTypeLimits(bits, range));

    [Theory]
    [InlineData(CanOpenDataType.Real32, 32)]
    [InlineData(CanOpenDataType.Real64, 64)]
    public void A_real_type_has_a_bit_length_but_no_range(ushort dataType, int bits)
        => DataTypeLimits.Of(dataType).Should().Be(new DataTypeLimits(bits, null));

    [Theory]
    [InlineData(CanOpenDataType.VisibleString)]
    [InlineData(CanOpenDataType.OctetString)]
    [InlineData(CanOpenDataType.UnicodeString)]
    [InlineData(CanOpenDataType.Domain)]
    [InlineData(CanOpenDataType.TimeOfDay)]
    [InlineData(0x0040)]
    public void Other_types_have_no_limits(ushort dataType)
        => DataTypeLimits.Of(dataType).Should().BeNull();

    [Fact]
    public void An_entry_without_a_data_type_has_no_limits()
        => DataTypeLimits.Of(null).Should().BeNull();
}

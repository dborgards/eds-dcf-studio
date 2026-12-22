using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

public sealed class ObjectQueryTests
{
    [Theory]
    [InlineData("1018", "1018", null)]
    [InlineData("0x1018", "1018", null)]
    [InlineData("0X1018", "1018", null)]
    [InlineData("  1018  ", "1018", null)]
    [InlineData("10", "10", null)]
    [InlineData("a0ff", "A0FF", null)]
    [InlineData("1018:1", "1018", (byte)1)]
    [InlineData("0x1018:01", "1018", (byte)1)]
    [InlineData("0x1018:0x01", "1018", (byte)1)]
    [InlineData("1018 : FF", "1018", (byte)255)]
    [InlineData("1018:", "1018", null)]
    [InlineData("1018h", "1018", null)]
    [InlineData("1018H:01h", "1018", (byte)1)]
    public void An_index_with_or_without_sub_index_is_recognised(string input, string digits, byte? sub)
    {
        ObjectQuery query = ObjectQuery.Parse(input);

        query.CanBeIndex.Should().BeTrue();
        query.IndexDigits.Should().Be(digits);
        query.SubIndex.Should().Be(sub);
        query.Index.Should().Be(ushort.Parse(digits, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("0x1018", (ushort)0x1018, null, 0)]
    [InlineData("101", (ushort)0x1018, null, 1)]
    [InlineData("101", (ushort)0x1018, (byte)2, 1)]
    [InlineData("1018:2", (ushort)0x1018, (byte)2, 0)]
    [InlineData("101:2", (ushort)0x1018, (byte)2, 1)]
    [InlineData("1018:2", (ushort)0x1018, (byte)1, null)]
    [InlineData("1018:2", (ushort)0x1018, null, null)]
    [InlineData("1019", (ushort)0x1018, null, null)]
    [InlineData("heartbeat", (ushort)0x1017, null, null)]
    public void An_address_is_matched_exactly_or_by_the_start_of_the_index(string input, ushort index, byte? sub, int? rank)
        => ObjectQuery.Parse(input).AddressRank(index, sub).Should().Be(rank);

    [Theory]
    [InlineData("heartbeat")]
    [InlineData("0x")]
    [InlineData("10180")]
    [InlineData("1018:100")]
    [InlineData("1018:zz")]
    [InlineData("Vendor: ID")]
    public void Anything_else_is_a_name(string input)
    {
        ObjectQuery query = ObjectQuery.Parse(input);

        query.CanBeIndex.Should().BeFalse();
        query.Index.Should().BeNull();
        query.Text.Should().Be(input.Trim());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void No_input_is_an_empty_query(string? input)
        => ObjectQuery.Parse(input).IsEmpty.Should().BeTrue();

    [Fact]
    public void Words_made_of_hex_digits_are_both_an_index_and_a_name()
    {
        ObjectQuery query = ObjectQuery.Parse("dead");

        query.CanBeIndex.Should().BeTrue();
        query.Text.Should().Be("dead");
    }

    [Theory]
    [InlineData("ObjectDictionary.Objects[0x1018]", (ushort)0x1018, null)]
    [InlineData("ObjectDictionary.Objects[0x1018].SubObjects[0x01]", (ushort)0x1018, (byte)1)]
    [InlineData("ObjectDictionary.Objects[0x6040].DataType", (ushort)0x6040, null)]
    public void A_finding_path_names_its_object(string path, ushort index, byte? sub)
    {
        ObjectPath.TryParse(path, out ushort actualIndex, out byte? actualSub).Should().BeTrue();
        actualIndex.Should().Be(index);
        actualSub.Should().Be(sub);
    }

    [Theory]
    [InlineData("FileInfo.FileName")]
    [InlineData("ObjectDictionary.MandatoryObjects")]
    [InlineData("")]
    [InlineData(null)]
    public void A_finding_path_without_an_object_names_none(string? path)
        => ObjectPath.TryParse(path, out _, out _).Should().BeFalse();
}

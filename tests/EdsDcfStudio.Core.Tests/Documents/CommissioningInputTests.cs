using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Tests.Documents;

public sealed class CommissioningInputTests
{
    [Theory]
    [InlineData("1", (byte)1)]
    [InlineData("127", (byte)127)]
    [InlineData("0x7F", (byte)127)]
    [InlineData("0", null)]
    [InlineData("128", null)]
    [InlineData("", null)]
    [InlineData("$NODEID", null)]
    public void A_node_id_is_a_number_from_1_to_127(string text, byte? expected)
        => CommissioningInput.NodeId(text).Should().Be(expected);

    [Theory]
    [InlineData("", 0u)]
    [InlineData("0x10", 16u)]
    [InlineData("4294967295", uint.MaxValue)]
    [InlineData("4294967296", null)]
    [InlineData("-1", null)]
    public void A_network_number_is_an_unsigned32_or_none(string text, uint? expected)
        => CommissioningInput.NetNumber(text).Should().Be(expected);

    [Fact]
    public void A_name_keeps_the_length_of_the_entry_and_one_line()
    {
        CommissioningInput.IsName(" " + new string('a', 243) + " ", DcfFromEds.MaxNetworkNameLength).Should().BeTrue();
        CommissioningInput.IsName(new string('a', 244), DcfFromEds.MaxNetworkNameLength).Should().BeFalse();
        CommissioningInput.IsName("a\nb", DcfFromEds.MaxNodeNameLength).Should().BeFalse();
    }
}

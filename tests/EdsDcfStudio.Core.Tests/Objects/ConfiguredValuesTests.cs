using EdsDcfNet;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

/// <summary>The configured value that an entry's default value stands for.</summary>
public sealed class ConfiguredValuesTests
{
    [Theory]
    [InlineData(null, "10", "10")]
    [InlineData("500", "0x0A", "0x0A")]
    [InlineData("500", "$NODEID+0x180", "0x185")]
    [InlineData("not a number", "10", "10")]
    public void The_default_is_taken_as_written_and_NODEID_is_evaluated(string? configured, string defaultValue, string expected)
        => ConfiguredValues.FromDefault(configured, defaultValue, CanOpenDataType.Unsigned32, 5).Should().Be(expected);

    [Theory]
    [InlineData("500", null)]
    [InlineData("500", " ")]
    [InlineData("10", "10")]
    [InlineData("10", "0x0A")]
    [InlineData("0x185", "$NODEID+0x180")]
    [InlineData("389", "$NODEID+0x180")]
    public void Nothing_changes_without_a_default_and_when_the_value_is_the_same(string? configured, string? defaultValue)
        => ConfiguredValues.FromDefault(configured, defaultValue, CanOpenDataType.Unsigned32, 5).Should().BeNull();

    [Fact]
    public void An_expression_stays_one_without_a_node_id()
    {
        ConfiguredValues.FromDefault(null, "$NODEID+0x180", CanOpenDataType.Unsigned32, null).Should().Be("$NODEID+0x180");
        ConfiguredValues.FromDefault("389", "$NODEID+0x180", CanOpenDataType.Unsigned32, null).Should().Be("$NODEID+0x180");
    }

    [Fact]
    public void Texts_and_values_without_a_data_type_are_compared_as_written()
    {
        ConfiguredValues.FromDefault("10", "0x0A", CanOpenDataType.VisibleString, 5).Should().Be("0x0A");
        ConfiguredValues.FromDefault("10", "0x0A", null, 5).Should().Be("0x0A");
        ConfiguredValues.FromDefault("Valve", "Valve", CanOpenDataType.VisibleString, 5).Should().BeNull();
    }
}

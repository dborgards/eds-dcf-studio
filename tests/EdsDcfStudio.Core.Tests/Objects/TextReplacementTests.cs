using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

public sealed class TextReplacementTests
{
    [Theory]
    [InlineData("Valve valve", "valve", "Pump", false, false, "Pump Pump")]
    [InlineData("Valve valve", "valve", "Pump", true, false, "Valve Pump")]
    [InlineData("Valve", "valve", "Pump", true, false, null)]
    [InlineData("0x15", "5", "7", false, false, "0x17")]
    [InlineData("0x15", "5", "7", false, true, null)]
    [InlineData("0X15", "0x15", "7", false, true, "7")]
    [InlineData("0X15", "0x15", "7", true, true, null)]
    [InlineData("Motor (old)", " (old)", "", false, false, "Motor")]
    [InlineData("Valve", "", "x", false, false, null)]
    [InlineData("", "x", "y", false, false, null)]
    [InlineData(null, "x", "y", false, false, null)]
    [InlineData("a.c", ".", "$0", false, false, "a$0c")]
    public void Text_is_replaced_as_written(string? text, string find, string with, bool matchCase, bool wholeText, string? expected)
        => new TextReplacement(find, with, matchCase, wholeText).In(text).Should().Be(expected);
}

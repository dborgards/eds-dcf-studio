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

    [Theory]
    [InlineData("Valve 12", "[0-9]+", "x", false, false, "Valve x")]
    [InlineData("Channel 3 input", @"channel (\d) (\w+)", "$2 $1", false, false, "input 3")]
    [InlineData("Channel 3", @"channel (?<n>\d)", "CH${n}", false, false, "CH3")]
    [InlineData("Channel 3", "channel", "CH", true, false, null)]
    [InlineData("0x15", "5|0x1", "7", false, true, null)]
    [InlineData("0x15", "5|0x.+", "7", false, true, "7")]
    [InlineData("Valve", "^", "Old ", false, false, "Old Valve")]
    [InlineData("a.c", ".", "x", false, false, "xxx")]
    [InlineData("abc", "", "x", false, false, null)]
    [InlineData("", "^", "x", false, false, null)]
    public void A_pattern_is_replaced_with_its_groups(string? text, string find, string with, bool matchCase, bool wholeText, string? expected)
    {
        var replacement = new TextReplacement(find, with, matchCase, wholeText, isPattern: true);
        replacement.In(text).Should().Be(expected);
        replacement.IsInvalid.Should().BeFalse();
    }

    [Theory]
    [InlineData("(")]
    [InlineData("[a")]
    [InlineData(@"(a)\1")]
    [InlineData("a(?=b)")]
    public void A_pattern_that_cannot_be_used_finds_nothing(string find)
    {
        var replacement = new TextReplacement(find, "x", isPattern: true);
        (replacement.IsInvalid, replacement.In("aab(")).Should().Be((true, null));
        new TextReplacement(find, "x").IsInvalid.Should().BeFalse("it is a text like any other");
    }

    [Theory]
    [InlineData("$99999999999")]
    [InlineData("${99999999999}")]
    public void A_replacement_that_cannot_be_used_finds_nothing(string with)
    {
        var replacement = new TextReplacement("a", with, isPattern: true);

        replacement.IsInvalid.Should().BeTrue();
        replacement.In("a").Should().BeNull();
        new TextReplacement("a", with).In("a").Should().Be(with, "it is a text like any other without the pattern");
    }

    [Fact]
    public void A_pattern_that_would_backtrack_for_ages_is_done_at_once()
        => new TextReplacement("^(a+)+$", "x", isPattern: true).In(new string('a', 5000) + "!").Should().BeNull();
}

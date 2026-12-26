using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

/// <summary>The names a pattern gives several objects.</summary>
public sealed class NamePatternTests
{
    [Theory]
    [InlineData("Axis 1 {name}", "Axis 1 Speed")]
    [InlineData("Setpoint {n}", "Setpoint 7")]
    [InlineData("{n}. {name} ({name})", "7. Speed (Speed)")]
    [InlineData("Same for all {x}", "Same for all {x}")]
    public void The_markers_stand_for_the_old_name_and_the_number(string pattern, string expected)
        => NamePattern.Name(pattern, "Speed", 7).Should().Be(expected);

    [Fact]
    public void A_marker_in_the_old_name_is_taken_as_it_is()
        => NamePattern.Name("{name} {n}", "Speed {n}", 7).Should().Be("Speed {n} 7");
}

using System.Globalization;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>The dates of <c>[FileInfo]</c>, read for display.</summary>
public sealed class FileInfoDateTests
{
    [Theory]
    [InlineData("12-20-2026", 2026, 12, 20)]
    [InlineData("1-5-2026", 2026, 1, 5)]
    [InlineData(" 02-29-2028 ", 2028, 2, 29)]
    public void A_date_is_month_day_year(string text, int year, int month, int day)
    {
        FileInfoDate.TryParseDate(text, out DateOnly date).Should().BeTrue();
        date.Should().Be(new DateOnly(year, month, day));
    }

    [Theory]
    [InlineData("20-12-2026")]
    [InlineData("2026-12-20")]
    [InlineData("02-30-2026")]
    [InlineData("")]
    [InlineData(null)]
    public void Anything_else_is_not_a_date(string? text)
        => FileInfoDate.TryParseDate(text, out _).Should().BeFalse();

    [Theory]
    [InlineData("10:00AM", 10, 0)]
    [InlineData("03:06PM", 15, 6)]
    [InlineData("12:00AM", 0, 0)]
    [InlineData("12:30PM", 12, 30)]
    [InlineData("9:15 am", 9, 15)]
    public void A_time_has_twelve_hours_and_a_half_of_the_day(string text, int hour, int minute)
    {
        FileInfoDate.TryParseTime(text, out TimeOnly time).Should().BeTrue();
        time.Should().Be(new TimeOnly(hour, minute));
    }

    [Theory]
    [InlineData("15:06")]
    [InlineData("13:00PM")]
    [InlineData("noon")]
    public void Anything_else_is_not_a_time(string text)
        => FileInfoDate.TryParseTime(text, out _).Should().BeFalse();

    [Fact]
    public void Display_writes_both_the_way_of_the_culture()
    {
        var german = CultureInfo.GetCultureInfo("de-DE");

        FileInfoDate.Display("12-20-2026", "03:06PM", german).Should().Be("20.12.2026 15:06");
    }

    [Fact]
    public void Display_keeps_a_part_that_it_cannot_read_and_leaves_out_an_empty_one()
    {
        var german = CultureInfo.GetCultureInfo("de-DE");

        FileInfoDate.Display("2026-12-20", "03:06PM", german).Should().Be("2026-12-20 15:06");
        FileInfoDate.Display("12-20-2026", "", german).Should().Be("20.12.2026");
        FileInfoDate.Display(null, " ", german).Should().BeEmpty();
    }
}

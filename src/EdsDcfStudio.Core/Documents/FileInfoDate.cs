using System.Globalization;

namespace EdsDcfStudio.Core.Documents;

/// <summary>
/// The dates of <c>[FileInfo]</c> as CiA 306 writes them: <c>CreationDate</c> and
/// <c>ModificationDate</c> as <c>mm-dd-yyyy</c>, <c>CreationTime</c> and
/// <c>ModificationTime</c> as <c>hh:mm(AM|PM)</c>. Reading them is for display only; the file
/// keeps the text it has.
/// </summary>
public static class FileInfoDate
{
    private static readonly string[] _dateFormats = ["MM-dd-yyyy", "M-d-yyyy"];
    private static readonly string[] _timeFormats = ["hh:mmtt", "h:mmtt", "hh:mm tt", "h:mm tt"];

    /// <summary>Reads a date written as <c>mm-dd-yyyy</c>.</summary>
    /// <param name="text">The entry's text.</param>
    /// <param name="date">The date, when the text is one.</param>
    /// <returns><see langword="true"/> when the text is a date in the format of CiA 306.</returns>
    public static bool TryParseDate(string? text, out DateOnly date)
        => DateOnly.TryParseExact(text?.Trim(), _dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    /// <summary>Reads a time written as <c>hh:mm(AM|PM)</c>.</summary>
    /// <param name="text">The entry's text.</param>
    /// <param name="time">The time, when the text is one.</param>
    /// <returns><see langword="true"/> when the text is a time in the format of CiA 306.</returns>
    public static bool TryParseTime(string? text, out TimeOnly time)
        => TimeOnly.TryParseExact(text?.Trim(), _timeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    /// <summary>
    /// Writes a date and a time the way a culture writes them (short date, short time). A part
    /// that is not in the format of CiA 306 is shown as the file has it; an empty part is left out.
    /// </summary>
    /// <param name="date">The text of the date entry.</param>
    /// <param name="time">The text of the time entry.</param>
    /// <param name="culture">The culture to write for.</param>
    /// <returns>Date and time separated by a space; empty when both are empty.</returns>
    public static string Display(string? date, string? time, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        string?[] parts =
        [
            TryParseDate(date, out DateOnly day) ? day.ToString("d", culture) : date?.Trim(),
            TryParseTime(time, out TimeOnly clock) ? clock.ToString("t", culture) : time?.Trim(),
        ];
        return string.Join(' ', parts.Where(p => !string.IsNullOrEmpty(p)));
    }
}

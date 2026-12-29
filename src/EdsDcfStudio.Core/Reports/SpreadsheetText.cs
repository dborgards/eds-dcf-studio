using System.Globalization;

namespace EdsDcfStudio.Core.Reports;

/// <summary>Text from a device description in a CSV file, which spreadsheets open.</summary>
internal static class SpreadsheetText
{
    /// <summary>
    /// The text, with an apostrophe in front of what a spreadsheet would take for a formula. A plain
    /// number such as <c>-5</c> is none and stays as it is.
    /// </summary>
    /// <param name="text">The text of a cell.</param>
    public static string Of(string text)
        => text.TrimStart() is ['=' or '+' or '-' or '@', ..] && !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
            ? "'" + text
            : text;
}

namespace EdsDcfStudio.Core.Objects;

/// <summary>Formats one row of the object table as text for the clipboard.</summary>
public static class ObjectRowFormat
{
    /// <summary>One CSV record (RFC 4180): fields with a comma, quote or line break are quoted, quotes doubled. No line break at the end.</summary>
    public static string Csv(IEnumerable<string?> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        return string.Join(',', fields.Select(Quote));

        static string Quote(string? field)
        {
            field ??= string.Empty;
            return field.AsSpan().IndexOfAny(",\"\r\n") >= 0
                ? "\"" + field.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
                : field;
        }
    }

    /// <summary>One Markdown table row, <c>| a | b |</c>: <c>|</c> is escaped as <c>\|</c>, line breaks become spaces.</summary>
    public static string Markdown(IEnumerable<string?> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        string cells = string.Join(" | ", fields.Select(f => (f ?? string.Empty)
            .Replace("|", "\\|", StringComparison.Ordinal)
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\n', ' ')
            .Replace('\r', ' ')));
        return $"| {cells} |";
    }
}

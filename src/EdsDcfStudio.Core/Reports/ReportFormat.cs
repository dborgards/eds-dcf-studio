namespace EdsDcfStudio.Core.Reports;

/// <summary>The file formats a report can be written in.</summary>
public enum ReportFormat
{
    /// <summary>One self-contained HTML page, for people (<c>.html</c>).</summary>
    Html,

    /// <summary>Markdown with a table, for people and bug trackers (<c>.md</c>).</summary>
    Markdown,

    /// <summary>SARIF 2.1.0, for code-scanning pipelines (<c>.sarif</c>).</summary>
    Sarif,

    /// <summary>The application's own JSON shape, for scripts (<c>.json</c>).</summary>
    Json,

    /// <summary>Comma-separated values, for spreadsheets (<c>.csv</c>); only for tables.</summary>
    Csv,

    /// <summary>Pages for people, to print and to pass on (<c>.pdf</c>). No text: the application writes it from a <see cref="ReportDocument"/>.</summary>
    Pdf,

    /// <summary>A CAN database, for bus analysers (<c>.dbc</c>); only for PDOs, written by <see cref="Mapping.DbcFile"/>.</summary>
    Dbc,
}

/// <summary>Maps report formats to file extensions and renders a report in a format.</summary>
public static class ReportFormats
{
    /// <summary>The extensions of the report formats, lower case, with the leading dot, in the order of <see cref="ReportFormat"/>.</summary>
    public static IReadOnlyList<string> Extensions { get; } = [".html", ".md", ".sarif", ".json", ".csv", ".pdf", ".dbc"];

    /// <summary>The formats of the validation reports.</summary>
    public static IReadOnlyList<ReportFormat> All { get; } = [ReportFormat.Html, ReportFormat.Markdown, ReportFormat.Pdf, ReportFormat.Sarif, ReportFormat.Json];

    /// <summary>The name of a format as a file dialog shows it; a proper name, never translated.</summary>
    public static string NameOf(ReportFormat format) => format switch
    {
        ReportFormat.Html => "HTML",
        ReportFormat.Markdown => "Markdown",
        ReportFormat.Sarif => "SARIF 2.1.0",
        ReportFormat.Csv => "CSV",
        ReportFormat.Pdf => "PDF",
        ReportFormat.Dbc => "DBC",
        _ => "JSON",
    };

    /// <summary>The extension of a format, with the leading dot.</summary>
    public static string ExtensionOf(ReportFormat format) => Extensions[(int)format];

    /// <summary>Determines the format from the extension of <paramref name="path"/>, ignoring case.</summary>
    /// <returns><see langword="false"/> when the extension is none of the report formats.</returns>
    public static bool TryFromPath(string path, out ReportFormat format)
    {
        ArgumentNullException.ThrowIfNull(path);

        string extension = Path.GetExtension(path);
        for (int i = 0; i < Extensions.Count; i++)
        {
            if (string.Equals(extension, Extensions[i], StringComparison.OrdinalIgnoreCase))
            {
                format = (ReportFormat)i;
                return true;
            }
        }

        format = default;
        return false;
    }

    /// <summary>Renders <paramref name="report"/> in <paramref name="format"/>: text with <c>\n</c> line endings.</summary>
    public static string Render(ValidationReport report, ReportFormat format)
    {
        ArgumentNullException.ThrowIfNull(report);

        return format switch
        {
            ReportFormat.Html => HtmlReportWriter.Write(report),
            ReportFormat.Markdown => MarkdownReportWriter.Write(report),
            ReportFormat.Sarif => SarifReportWriter.Write(report),
            ReportFormat.Json => JsonReportWriter.Write(report),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
        };
    }

    /// <summary>The same report for the PDF, which is no text and has its writer in the application.</summary>
    public static ReportDocument Document(ValidationReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return ReportDocuments.Of(report);
    }
}

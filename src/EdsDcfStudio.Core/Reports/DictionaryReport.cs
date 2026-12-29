using System.Globalization;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Reports;

/// <summary>An object or a sub-object of a <see cref="DictionaryReport"/>.</summary>
/// <param name="Index">The index of the object.</param>
/// <param name="SubIndex">The sub-index; <see langword="null"/> for the object itself.</param>
/// <param name="Name">Its parameter name.</param>
/// <param name="ObjectType">Its object type.</param>
/// <param name="DataType">Its data type; empty for an object that has sub-objects.</param>
/// <param name="Access">Its access type; empty for an object that has sub-objects.</param>
/// <param name="DefaultValue">The default value as the file writes it.</param>
/// <param name="ConfiguredValue">The configured value as the file writes it.</param>
/// <param name="LowLimit">The lower limit as the file writes it.</param>
/// <param name="HighLimit">The upper limit as the file writes it.</param>
/// <param name="PdoMapping">Whether it can be mapped into a PDO, and which.</param>
internal sealed record DictionaryReportRow(
    ushort Index, byte? SubIndex, string Name, string ObjectType, string DataType, string Access,
    string DefaultValue, string ConfiguredValue, string LowLimit, string HighLimit, string PdoMapping);

/// <summary>
/// The object dictionary of a document for a documentation: every object and sub-object with its
/// attributes. Like the other reports it is a plain model and English (docs/reports.md).
/// </summary>
public sealed class DictionaryReport
{
    /// <summary>Reads <paramref name="document"/>; later changes of it are not in the report.</summary>
    /// <param name="document">The document.</param>
    /// <param name="hasUnsavedChanges">Whether the document holds changes that are not in its file.</param>
    /// <param name="toolName">The name of the tool that made the report.</param>
    /// <param name="toolVersion">The tool's version.</param>
    /// <param name="generatedAt">When the report was made; passed in, so that a report is reproducible.</param>
    public DictionaryReport(DeviceDocument document, bool hasUnsavedChanges, string toolName, string toolVersion, DateTimeOffset generatedAt)
    {
        ArgumentNullException.ThrowIfNull(document);
        FileName = document.FileName;
        IsConfiguration = document.Configuration is not null;
        DeviceInfo device = document.DeviceInfo;
        Facts =
        [
            ("File", new ComparedDocument(document.FileName, document.FilePath, document.Format, hasUnsavedChanges).Description),
            .. Fact("Product", device.ProductName),
            .. Fact("Vendor", device.VendorName),
            .. Fact("Order code", device.OrderCode),
            ("Identity", string.Create(CultureInfo.InvariantCulture,
                $"vendor-ID 0x{device.VendorNumber:X8}, product code 0x{device.ProductNumber:X8}, revision 0x{device.RevisionNumber:X8}")),
            .. document.Commissioning is { NodeId: > 0 and var id } ? Fact("Node-ID", id.ToString(CultureInfo.InvariantCulture)) : [],
            ("Tool", $"{toolName} {toolVersion}"),
            ("Generated", generatedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)),
        ];
        Rows = [.. document.ObjectDictionary.Objects.Values.OrderBy(o => o.Index).SelectMany(RowsOf)];
        ObjectCount = document.ObjectDictionary.Objects.Count;
    }

    /// <summary>The file name without directory.</summary>
    public string FileName { get; }

    /// <summary>The number of objects, without their sub-objects.</summary>
    public int ObjectCount { get; }

    /// <summary>Whether the document is a DCF or XDC, whose configured values have a column.</summary>
    internal bool IsConfiguration { get; }

    internal IReadOnlyList<(string Name, string Value)> Facts { get; }

    internal IReadOnlyList<DictionaryReportRow> Rows { get; }

    private static (string Name, string Value)[] Fact(string name, string? value)
        => string.IsNullOrWhiteSpace(value) ? [] : [(name, value)];

    private static IEnumerable<DictionaryReportRow> RowsOf(CanOpenObject item)
    {
        // An object with sub-objects has its values in them.
        bool hasValue = item.SubObjects.Count == 0;
        yield return new DictionaryReportRow(
            item.Index, null, item.ParameterName, ObjectDescriptions.ObjectType(item.ObjectType),
            hasValue ? ObjectDescriptions.DataType(item.DataType) : string.Empty,
            hasValue ? ObjectDescriptions.Access(item.AccessType) : string.Empty,
            item.DefaultValue ?? string.Empty, item.ParameterValue ?? string.Empty,
            item.LowLimit ?? string.Empty, item.HighLimit ?? string.Empty,
            hasValue ? Mapping(item.PdoMappingMode) : string.Empty);

        foreach ((byte subIndex, CanOpenSubObject sub) in item.SubObjects.OrderBy(s => s.Key))
        {
            yield return new DictionaryReportRow(
                item.Index, subIndex, sub.ParameterName, ObjectDescriptions.ObjectType(sub.ObjectType),
                ObjectDescriptions.DataType(sub.DataType), ObjectDescriptions.Access(sub.AccessType),
                sub.DefaultValue ?? string.Empty, sub.ParameterValue ?? string.Empty,
                sub.LowLimit ?? string.Empty, sub.HighLimit ?? string.Empty, Mapping(sub.PdoMappingMode));
        }
    }

    // EDS and DCF know yes and no; XDD and XDC can name the direction or a default mapping.
    private static string Mapping(PdoMappingMode mode) => mode switch
    {
        PdoMappingMode.No => "no",
        PdoMappingMode.Tpdo => "TPDO",
        PdoMappingMode.Rpdo => "RPDO",
        _ => "yes",
    };
}

/// <summary>Renders a <see cref="DictionaryReport"/> in one of the formats it has.</summary>
public static class DictionaryReportFormats
{
    private const string Empty = "The object dictionary is empty.";

    // A spreadsheet takes a file without it for the character set of the system.
    private const char ByteOrderMark = '\uFEFF';

    /// <summary>The formats: three for people and one for spreadsheets.</summary>
    public static IReadOnlyList<ReportFormat> All { get; } = [ReportFormat.Html, ReportFormat.Markdown, ReportFormat.Pdf, ReportFormat.Csv];

    /// <summary>
    /// Renders <paramref name="report"/> in <paramref name="format"/>: text with <c>\n</c> line
    /// endings, CSV with CR LF (RFC 4180) and a byte-order mark.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is no text format of <see cref="All"/>.</exception>
    public static string Render(DictionaryReport report, ReportFormat format)
    {
        ArgumentNullException.ThrowIfNull(report);
        string title = Title(report);
        return format switch
        {
            ReportFormat.Html => TableReportWriter.Html(title, report.Facts, Tables(report), Empty),
            ReportFormat.Markdown => TableReportWriter.Markdown(title, report.Facts, Tables(report), Empty),
            ReportFormat.Csv => Csv(report),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
        };
    }

    // One table per area of CiA 301. An empty column would only take room, so the configured
    // values are there for a configuration only.
    private static IReadOnlyList<ReportTable> Tables(DictionaryReport report)
    {
        string[] heads =
        [
            "Object", "Name", "Object type", "Data type", "Access", "Default value",
            .. report.IsConfiguration ? ["Configured value"] : Array.Empty<string>(),
            "Limits", "PDO mapping",
        ];
        return
        [
            .. report.Rows.GroupBy(r => ObjectAreas.Of(r.Index))
                .Select(area => new ReportTable(Title(area.Key), heads, area.Select(r => Cells(r, report.IsConfiguration)))),
        ];
    }

    private static string[] Cells(DictionaryReportRow row, bool isConfiguration) =>
    [
        Address(row), row.Name, row.ObjectType, row.DataType, row.Access, row.DefaultValue,
        .. isConfiguration ? [row.ConfiguredValue] : Array.Empty<string>(),
        Limits(row), row.PdoMapping,
    ];

    // One table without the facts around it: every line is a record.
    private static string Csv(DictionaryReport report)
    {
        string[] heads =
        [
            "Index", "Sub-index", "Name", "Object type", "Data type", "Access", "Default value", "Configured value", "Low limit", "High limit", "PDO mapping",
        ];
        IEnumerable<string[]> rows = report.Rows.Select(r => new[]
        {
            ObjectDescriptions.Index(r.Index), r.SubIndex is { } sub ? ObjectDescriptions.SubIndex(sub) : string.Empty,
            r.Name, r.ObjectType, r.DataType, r.Access, r.DefaultValue, r.ConfiguredValue, r.LowLimit, r.HighLimit, r.PdoMapping,
        });
        return ByteOrderMark + string.Concat(rows.Prepend(heads).Select(row => ObjectRowFormat.Csv(row.Select(SpreadsheetText.Of)) + "\r\n"));
    }

    private static string Address(DictionaryReportRow row)
        => row.SubIndex is { } sub ? string.Create(CultureInfo.InvariantCulture, $"{ObjectDescriptions.Index(row.Index)}:{sub:X2}") : ObjectDescriptions.Index(row.Index);

    private static string Limits(DictionaryReportRow row) => (row.LowLimit, row.HighLimit) switch
    {
        ("", "") => string.Empty,
        (var low, "") => $"≥ {low}",
        ("", var high) => $"≤ {high}",
        var (low, high) => $"{low} … {high}",
    };

    private static string Title(ObjectArea area) => area switch
    {
        ObjectArea.DataTypes => "Data types (0x0001–0x0FFF)",
        ObjectArea.Communication => "Communication profile (0x1000–0x1FFF)",
        ObjectArea.Manufacturer => "Manufacturer-specific (0x2000–0x5FFF)",
        ObjectArea.DeviceProfile => "Device profile (0x6000–0x9FFF)",
        _ => "Other (0xA000–0xFFFF)",
    };

    /// <summary>The same report for the PDF, which is no text and has its writer in the application.</summary>
    public static ReportDocument Document(DictionaryReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return ReportDocument.OfTables(Title(report), report.Facts, Tables(report), Empty);
    }

    private static string Title(DictionaryReport report) => $"Object dictionary: {report.FileName}";
}

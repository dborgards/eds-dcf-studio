using System.Globalization;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Reports;

/// <summary>One PDO of a <see cref="PdoReport"/>, in words.</summary>
/// <param name="Name"><c>RPDO 1</c>.</param>
/// <param name="Parameters">The indices of the parameters the file has.</param>
/// <param name="CobId">The COB-ID as the file writes it, with what it says; empty without one.</param>
/// <param name="Transmission">The transmission type with its meaning.</param>
/// <param name="InhibitTime">The inhibit time in milliseconds.</param>
/// <param name="EventTimer">The event timer in milliseconds.</param>
/// <param name="Mapped">How many bits are mapped, or why there is no mapping to list.</param>
internal sealed record PdoReportRow(string Name, string Parameters, string CobId, string Transmission, string InhibitTime, string EventTimer, string Mapped);

/// <summary>One mapped object of a <see cref="PdoReport"/>.</summary>
/// <param name="Pdo"><c>RPDO 1</c>.</param>
/// <param name="Entry">The number of the entry, from 1.</param>
/// <param name="Bits">The bits it takes, from 0.</param>
/// <param name="Bytes">The bytes it touches, from 0.</param>
/// <param name="Address"><c>0x6040:00</c>.</param>
/// <param name="Name">The name of the object, or what stands in its place.</param>
/// <param name="DataType">Its data type.</param>
/// <param name="Access">Its access type.</param>
internal sealed record PdoReportEntry(string Pdo, int Entry, string Bits, string Bytes, string Address, string Name, string DataType, string Access);

/// <summary>
/// The PDO mapping of a document as tables for a documentation: when each PDO is sent, and what it
/// carries in which bits. Like the other reports it is a plain model and English (docs/reports.md).
/// </summary>
/// <param name="document">The document.</param>
/// <param name="hasUnsavedChanges">Whether the document holds changes that are not in its file.</param>
/// <param name="toolName">The name of the tool that made the report.</param>
/// <param name="toolVersion">The tool's version.</param>
/// <param name="generatedAt">When the report was made; passed in, so that a report is reproducible.</param>
public sealed class PdoReport(DeviceDocument document, bool hasUnsavedChanges, string toolName, string toolVersion, DateTimeOffset generatedAt)
{
    private const string None = "–";

    /// <summary>The file name without directory.</summary>
    public string FileName { get; } = document.FileName;

    /// <summary>The PDOs, read when the report was made.</summary>
    public IReadOnlyList<Pdo> Pdos { get; } = PdoReader.Read(document);

    internal IReadOnlyList<(string Name, string Value)> Facts { get; } =
    [
        ("File", new ComparedDocument(document.FileName, document.FilePath, document.Format, hasUnsavedChanges).Description),
        .. document.Commissioning is { NodeId: > 0 and var id } ? [("Node-ID", id.ToString(CultureInfo.InvariantCulture))] : Array.Empty<(string, string)>(),
        ("Tool", $"{toolName} {toolVersion}"),
        ("Generated", generatedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)),
    ];

    internal IReadOnlyList<PdoReportRow> Rows => [.. Pdos.Select(Row)];

    internal IReadOnlyList<PdoReportEntry> Entries { get; } =
    [
        .. from pdo in PdoReader.Read(document)
           from entry in pdo.Entries
           where entry is { IsActive: true, BitLength: > 0 }
           select Entry(document, pdo, entry),
    ];

    private static string NameOf(Pdo pdo)
        => string.Create(CultureInfo.InvariantCulture, $"{(pdo.Direction == PdoDirection.Receive ? "RPDO" : "TPDO")} {pdo.Number}");

    private static PdoReportRow Row(Pdo pdo) => new(
        NameOf(pdo),
        string.Join(", ", new[]
        {
            pdo.HasCommunication ? ObjectDescriptions.Index(pdo.CommunicationIndex) : null,
            pdo.HasMapping ? ObjectDescriptions.Index(pdo.MappingIndex) : null,
        }.Where(i => i is not null)),
        CobId(pdo.CobId),
        pdo.TransmissionType is { } type ? With(type.Raw, Transmission(pdo.Direction, type.Number)) : None,
        Time(pdo.InhibitTime, 10),
        Time(pdo.EventTimer, 1),
        Mapped(pdo));

    private static string CobId(PdoCobId? cobId)
    {
        if (cobId is null)
        {
            return None;
        }

        string? identifier = cobId.Identifier is { } id ? string.Create(CultureInfo.InvariantCulture, $"0x{id:X}") : null;
        string[] says =
        [
            .. identifier is not null && !identifier.Equals(cobId.Raw, StringComparison.OrdinalIgnoreCase) ? [identifier] : Array.Empty<string>(),
            .. cobId.IsSwitchedOff ? ["switched off"] : Array.Empty<string>(),
        ];
        return With(cobId.Raw, string.Join(", ", says));
    }

    private static string With(string value, string meaning) => meaning.Length > 0 ? $"{value} ({meaning})" : value;

    // CiA 301, transmission type of the PDO communication parameters.
    private static string Transmission(PdoDirection direction, uint? type) => (direction, type) switch
    {
        (_, null) => string.Empty,
        (PdoDirection.Receive, <= 240) => "with the next SYNC",
        (_, 0) => "with SYNC, after an event",
        (_, <= 240) => string.Create(CultureInfo.InvariantCulture, $"with SYNC, cycle {type}"),
        (PdoDirection.Transmit, 252 or 253) => "on request (RTR)",
        (_, 254 or 255) => "event-driven",
        _ => "reserved",
    };

    private static string Time(PdoParameter? time, int perMillisecond) => time switch
    {
        null => None,
        { Number: 0 } => "not used",
        { Number: { } number } => string.Create(CultureInfo.InvariantCulture, $"{number / (decimal)perMillisecond:0.#} ms"),
        _ => time.Raw,
    };

    private static string Mapped(Pdo pdo) => pdo.State switch
    {
        PdoMappingState.Mapped when pdo.UsedBits > Pdo.FrameBits => string.Create(CultureInfo.InvariantCulture, $"{pdo.UsedBits} bits, more than a frame carries"),
        PdoMappingState.Mapped => string.Create(CultureInfo.InvariantCulture, $"{pdo.UsedBits} of {Pdo.FrameBits} bits"),
        PdoMappingState.Off => "nothing",
        PdoMappingState.Multiplexed => "multiplexed (MPDO)",
        PdoMappingState.Invalid => "invalid number of entries",
        _ => "not stated",
    };

    private static PdoReportEntry Entry(DeviceDocument document, Pdo pdo, PdoEntry entry)
    {
        PdoMappingEntry target = entry.Target.GetValueOrDefault();
        int first = entry.StartBit.GetValueOrDefault(), last = first + entry.BitLength - 1;
        CanOpenObject? holder = document.ObjectDictionary.Objects.GetValueOrDefault(target.Index);
        CanOpenSubObject? sub = holder?.SubObjects.GetValueOrDefault(target.SubIndex);
        bool isObject = holder is { SubObjects.Count: 0 } && target.SubIndex == 0;
        (string name, string type, string access) = target.IsDummy
            ? ("gap", ObjectDescriptions.DataType(target.Index), None)
            : sub is not null
                ? ($"{holder!.ParameterName} / {sub.ParameterName}", ObjectDescriptions.DataType(sub.DataType), ObjectDescriptions.Access(sub.AccessType))
                : isObject
                    ? (holder!.ParameterName, ObjectDescriptions.DataType(holder.DataType), ObjectDescriptions.Access(holder.AccessType))
                    : ("not in the object dictionary", None, None);
        return new PdoReportEntry(
            NameOf(pdo), entry.SubIndex, Range(first, last), Range(first / 8, last / 8),
            string.Create(CultureInfo.InvariantCulture, $"{ObjectDescriptions.Index(target.Index)}:{target.SubIndex:X2}"), name, type, access);
    }

    private static string Range(int first, int last)
        => first == last ? first.ToString(CultureInfo.InvariantCulture) : string.Create(CultureInfo.InvariantCulture, $"{first}–{last}");
}

/// <summary>Renders a <see cref="PdoReport"/> in one of the formats it has.</summary>
public static class PdoReportFormats
{
    private static readonly string[] PdoHeads = ["PDO", "Parameters", "COB-ID", "Transmission type", "Inhibit time", "Event timer", "Mapped"];
    private static readonly string[] EntryHeads = ["PDO", "Entry", "Bits", "Bytes", "Object", "Name", "Data type", "Access"];

    /// <summary>The formats of a PDO report, both for people.</summary>
    public static IReadOnlyList<ReportFormat> All { get; } = [ReportFormat.Html, ReportFormat.Markdown];

    /// <summary>Renders <paramref name="report"/> in <paramref name="format"/>: text with <c>\n</c> line endings.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not in <see cref="All"/>.</exception>
    public static string Render(PdoReport report, ReportFormat format)
    {
        ArgumentNullException.ThrowIfNull(report);
        return format switch
        {
            ReportFormat.Html => Html(report),
            ReportFormat.Markdown => Markdown(report),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
        };
    }

    private static string Title(PdoReport report) => $"PDO mapping: {report.FileName}";

    private static IEnumerable<(string Title, string[] Heads, IEnumerable<string[]> Rows)> Tables(PdoReport report)
    {
        if (report.Pdos.Count > 0)
        {
            yield return ("PDOs", PdoHeads, report.Rows.Select(r => new[] { r.Name, r.Parameters, r.CobId, r.Transmission, r.InhibitTime, r.EventTimer, r.Mapped }));
        }

        if (report.Entries.Count > 0)
        {
            yield return ("Mapped objects", EntryHeads, report.Entries.Select(e => new[]
            {
                e.Pdo, e.Entry.ToString(CultureInfo.InvariantCulture), e.Bits, e.Bytes, e.Address, e.Name, e.DataType, e.Access,
            }));
        }
    }

    private static string Markdown(PdoReport report)
    {
        var text = new System.Text.StringBuilder();
        text.Append("# ").Append(MarkdownReportWriter.Escape(Title(report))).Append("\n\n");
        foreach ((string name, string value) in report.Facts)
        {
            text.Append("- **").Append(name).Append(":** ").Append(MarkdownReportWriter.Escape(value)).Append('\n');
        }

        if (report.Pdos.Count == 0)
        {
            text.Append("\nThe file describes no PDO.\n");
        }

        foreach ((string title, string[] heads, IEnumerable<string[]> rows) in Tables(report))
        {
            text.Append("\n## ").Append(title).Append("\n\n| ").AppendJoin(" | ", heads).Append(" |\n|");
            text.Insert(text.Length, " --- |", heads.Length).Append('\n');
            foreach (string[] row in rows)
            {
                text.Append("| ").AppendJoin(" | ", row.Select(MarkdownReportWriter.Escape)).Append(" |\n");
            }
        }

        return text.ToString();
    }

    private static string Html(PdoReport report)
    {
        var html = new System.Text.StringBuilder();
        HtmlReportWriter.AppendStart(html, Title(report));
        html.Append("<dl>\n");
        foreach ((string name, string value) in report.Facts)
        {
            HtmlReportWriter.Fact(html, name, value);
        }

        html.Append("</dl>\n");
        if (report.Pdos.Count == 0)
        {
            html.Append("<p class=\"summary\">The file describes no PDO.</p>\n");
        }

        foreach ((string title, string[] heads, IEnumerable<string[]> rows) in Tables(report))
        {
            html.Append("<h2>").Append(title).Append("</h2>\n<table>\n<thead>\n<tr>");
            foreach (string head in heads)
            {
                html.Append("<th>").Append(head).Append("</th>");
            }

            html.Append("</tr>\n</thead>\n<tbody>\n");
            foreach (string[] row in rows)
            {
                html.Append("<tr>");
                foreach (string cell in row)
                {
                    html.Append("<td>").Append(HtmlReportWriter.Encode(cell)).Append("</td>");
                }

                html.Append("</tr>\n");
            }

            html.Append("</tbody>\n</table>\n");
        }

        return html.Append("</body>\n</html>\n").ToString();
    }
}

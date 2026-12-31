using System.Globalization;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Reports;

/// <summary>
/// The safety-relevant parameters of a document as tables for a documentation: the communication
/// parameters and the signature of each SRDO, the pairs of plain and inverted data, and what the check
/// of the file found. It says of itself that it is no assessment of functional safety. Like the other
/// reports it is a plain model and English (docs/reports.md).
/// </summary>
/// <param name="document">The document.</param>
/// <param name="hasUnsavedChanges">Whether the document holds changes that are not in its file.</param>
/// <param name="toolName">The name of the tool that made the report.</param>
/// <param name="toolVersion">The tool's version.</param>
/// <param name="generatedAt">When the report was made; passed in, so that a report is reproducible.</param>
public sealed class SrdoReport(DeviceDocument document, bool hasUnsavedChanges, string toolName, string toolVersion, DateTimeOffset generatedAt)
{
    /// <summary>What the report is not.</summary>
    internal const string Scope = "Static check of the file. It is no assessment of functional safety and replaces no validation of the device or the machine.";

    private const string None = "–";
    private const ushort ConfigurationValid = 0x13FE;

    /// <summary>The file name without directory.</summary>
    public string FileName { get; } = document.FileName;

    /// <summary>The SRDOs, read when the report was made.</summary>
    public IReadOnlyList<Srdo> Srdos { get; } = SrdoReader.Read(document);

    internal IReadOnlyList<(string Name, string Value)> Facts { get; } =
    [
        ("File", new ComparedDocument(document.FileName, document.FilePath, document.Format, hasUnsavedChanges).Description),
        .. document.Commissioning is { NodeId: > 0 and var id } ? [("Node-ID", id.ToString(CultureInfo.InvariantCulture))] : Array.Empty<(string, string)>(),
        .. Valid(document) is { } valid ? [("Configuration valid (0x13FE)", valid)] : Array.Empty<(string, string)>(),
        ("Scope", Scope),
        ("Tool", $"{toolName} {toolVersion}"),
        ("Generated", generatedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)),
    ];

    internal IReadOnlyList<ReportTable> Tables { get; } = [.. MakeTables(document, SrdoReader.Read(document))];

    private static IEnumerable<ReportTable> MakeTables(DeviceDocument document, IReadOnlyList<Srdo> srdos)
    {
        if (srdos.Count == 0)
        {
            yield break;
        }

        yield return new ReportTable(
            "SRDOs",
            ["SRDO", "Parameters", "Direction", "COB-ID, plain data", "COB-ID, inverted data", "Refresh time or SCT", "SRVT", "Mapped", "Signature, stored", "Signature, calculated", "Result"],
            srdos.Select(Row));
        string[][] entries = [.. srdos.SelectMany(s => s.Pairs.SelectMany(p => Rows(document, s, p)))];
        if (entries.Length > 0)
        {
            yield return new ReportTable("Mapped objects", ["SRDO", "Pair", "Data", "Bits", "Object", "Name", "Data type", "Access"], entries);
        }

        string[][] problems = [.. srdos.SelectMany(s => SrdoChecks.Of(document, s).Select(p => new[] { Number(s.Number), p.Pair is { } pair ? Number(pair) : None, ProblemText(p.Kind) })),
            .. SrdoSignature.WithoutSrdo(document).Select(number => new[] { Number(number), None, "0x13FF has a signature for this SRDO, which the file does not describe." })];
        yield return new ReportTable(
            "Findings of the file check", ["SRDO", "Pair", "Finding"], problems.Length > 0 ? problems : [[None, None, "No findings."]]);
    }

    private static string[] Row(Srdo srdo) =>
    [
        Number(srdo.Number),
        string.Join(", ", new[]
        {
            srdo.HasCommunication ? ObjectDescriptions.Index(srdo.CommunicationIndex) : null,
            srdo.HasMapping ? ObjectDescriptions.Index(srdo.MappingIndex) : null,
        }.Where(i => i is not null)),
        srdo.Direction switch
        {
            SrdoDirection.Off => "not used",
            SrdoDirection.Transmit => "transmit",
            SrdoDirection.Receive => "receive",
            _ => "not stated",
        },
        CobId(srdo.PlainCobId),
        CobId(srdo.InvertedCobId),
        Time(srdo.CycleTime),
        Time(srdo.ValidationTime),
        string.Create(CultureInfo.InvariantCulture, $"{srdo.UsedBits} of {Pdo.FrameBits} bits"),
        srdo.StoredSignature?.Raw ?? None,
        srdo.CalculatedSignature is { } signature ? ObjectDescriptions.Index(signature) : None,
        SignatureText(srdo),
    ];

    /// <summary>How the stored signature compares with the calculated one, in the words of the reports.</summary>
    internal static string SignatureText(Srdo srdo) => srdo.SignatureState switch
    {
        SrdoSignatureState.Matches => "matches",
        SrdoSignatureState.Differs => srdo.SignatureExample is not null ? "differs for every node-ID" : "differs",
        SrdoSignatureState.Missing => srdo.SignatureExample is null ? "not stored" : "not stored, depends on the node-ID",
        SrdoSignatureState.MatchesNodeId => string.Create(CultureInfo.InvariantCulture, $"matches with node-ID {srdo.SignatureNodeId}"),
        SrdoSignatureState.NotComparable => "cannot be compared for any node-ID",
        SrdoSignatureState.Unreadable => "stored value is no number",
        SrdoSignatureState.DependsOnNodeId => "depends on the node-ID",
        _ => "cannot be calculated",
    };

    private static IEnumerable<string[]> Rows(DeviceDocument document, Srdo srdo, SrdoPair pair)
        => pair.Entries.Select(e => Entry(document, srdo, pair, e, e.SubIndex % 2 == 1 ? "plain" : "inverted"));

    private static string[] Entry(DeviceDocument document, Srdo srdo, SrdoPair pair, PdoEntry entry, string data)
    {
        int first = entry.StartBit.GetValueOrDefault();
        string bits = entry.BitLength == 0 ? None : string.Create(CultureInfo.InvariantCulture, $"{first}–{first + entry.BitLength - 1}");
        if (entry.Target is not { } target)
        {
            return [Number(srdo.Number), Number(pair.Number), data, bits, entry.Raw, "no object", None, None];
        }

        PdoMapping.Target? found = PdoMapping.Find(document, target.Index, target.SubIndex);
        return
        [
            Number(srdo.Number), Number(pair.Number), data, bits,
            string.Create(CultureInfo.InvariantCulture, $"{ObjectDescriptions.Index(target.Index)}:{target.SubIndex:X2}"),
            target.IsDummy ? "gap" : found is null ? "not in the object dictionary" : NameOf(document, target),
            target.IsDummy ? ObjectDescriptions.DataType(target.Index) : found is { } typed ? ObjectDescriptions.DataType(typed.DataType) : None,
            found is { } known ? ObjectDescriptions.Access(known.Access) : None,
        ];
    }

    private static string NameOf(DeviceDocument document, PdoMappingEntry target)
    {
        CanOpenObject holder = document.ObjectDictionary.Objects[target.Index];
        return holder.SubObjects.TryGetValue(target.SubIndex, out CanOpenSubObject? sub) ? $"{holder.ParameterName} / {sub.ParameterName}" : holder.ParameterName;
    }

    private static string CobId(PdoParameter? cobId)
        => cobId is null ? None
            : cobId.Number is { } number && !ValueNotation.TryParseInteger(cobId.Raw, out _) ? string.Create(CultureInfo.InvariantCulture, $"{cobId.Raw} (0x{number:X})")
            : cobId.Raw;

    private static string Time(PdoParameter? time)
        => time is null ? None : time.Number is { } number ? string.Create(CultureInfo.InvariantCulture, $"{number} ms") : time.Raw;

    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

    // CiA 304: A5h says that the configuration was confirmed.
    private static string? Valid(DeviceDocument document)
    {
        if (document.ObjectDictionary.Objects.GetValueOrDefault(ConfigurationValid) is not { } o)
        {
            return null;
        }

        string? raw = document.Configuration is not null && !string.IsNullOrWhiteSpace(o.ParameterValue) ? o.ParameterValue : o.DefaultValue;
        return string.IsNullOrWhiteSpace(raw) ? None : raw.Trim();
    }

    private static string ProblemText(SrdoProblemKind kind) => kind switch
    {
        SrdoProblemKind.Direction => "The information direction is none of 0, 1 and 2.",
        SrdoProblemKind.CobIds => "The COB-IDs are no pair of an odd number from 0x101 to 0x17F and the next one.",
        SrdoProblemKind.Times => "The refresh time or the validation time is 0.",
        SrdoProblemKind.HalfMissing => "The plain or the inverted entry is missing.",
        SrdoProblemKind.PairMissing => "Sub-index 0 counts the pair, but the file has neither its plain nor its inverted entry.",
        SrdoProblemKind.TooLong => "More bits are mapped than a CAN frame carries.",
        SrdoProblemKind.PairLength => "The plain and the inverted entry do not have the same length.",
        SrdoProblemKind.ObjectMissing => "A mapped object is not in the object dictionary.",
        SrdoProblemKind.NotMappable => "SRDOMapping of a mapped object does not allow the mapping.",
        SrdoProblemKind.ObjectLength => "The mapped length is not the one of the object's data type.",
        SrdoProblemKind.Access => "The access type of a mapped object does not fit the direction.",
        _ => "InvertedSRAD of the plain object names another object.",
    };
}

/// <summary>Renders a <see cref="SrdoReport"/> in one of the formats it has.</summary>
public static class SrdoReportFormats
{
    private const string Empty = "The file describes no SRDO.";

    /// <summary>The formats of an SRDO report, both for people.</summary>
    public static IReadOnlyList<ReportFormat> All { get; } = [ReportFormat.Html, ReportFormat.Markdown, ReportFormat.Pdf];

    /// <summary>Renders <paramref name="report"/> in <paramref name="format"/>: text with <c>\n</c> line endings.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is no text format of <see cref="All"/>.</exception>
    public static string Render(SrdoReport report, ReportFormat format)
    {
        ArgumentNullException.ThrowIfNull(report);
        string title = Title(report);
        return format switch
        {
            ReportFormat.Html => TableReportWriter.Html(title, report.Facts, report.Tables, Empty),
            ReportFormat.Markdown => TableReportWriter.Markdown(title, report.Facts, report.Tables, Empty),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
        };
    }

    /// <summary>The same report for the PDF, which is no text and has its writer in the application.</summary>
    public static ReportDocument Document(SrdoReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return ReportDocument.OfTables(Title(report), report.Facts, report.Tables, Empty);
    }

    private static string Title(SrdoReport report) => $"Safety-relevant parameters: {report.FileName}";
}

using System.Globalization;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Reports;

/// <summary>A difference of a conversion with the name of the object it belongs to.</summary>
/// <param name="Loss">The difference.</param>
/// <param name="ObjectName">The name of the object, and of the sub-object after it; empty when it belongs to none.</param>
public sealed record NamedConversionLoss(ConversionLoss Loss, string ObjectName);

/// <summary>
/// What a conversion between the formats did not carry as the source had it. It tells the state at
/// the conversion, whatever became of the two documents since. Like the other reports it is a plain
/// model and English (docs/reports.md).
/// </summary>
/// <param name="Source">The document that was converted, as it was then.</param>
/// <param name="Target">The document the conversion made, as it is now.</param>
/// <param name="Losses">The differences, in the order of the source; see <see cref="NameLosses"/>.</param>
/// <param name="ToolName">The name of the tool that made the report.</param>
/// <param name="ToolVersion">The tool's version.</param>
/// <param name="GeneratedAt">When the report was made; passed in, so that a report is reproducible.</param>
public sealed record ConversionReport(
    ComparedDocument Source,
    ComparedDocument Target,
    IReadOnlyList<NamedConversionLoss> Losses,
    string ToolName,
    string ToolVersion,
    DateTimeOffset GeneratedAt)
{
    private const string None = "–";

    // Not the one of the target: a new EDS can be saved as XDD afterwards, and the other way round.
    private string TargetFormat => NameOf(FormatConversion.CounterpartOf(Source.Format));

    internal string Title => $"Conversion: {Source.FileName} to {TargetFormat}";

    internal IReadOnlyList<(string Name, string Value)> Facts =>
    [
        ("Source", Source.Description),
        ("Converted to", TargetFormat),
        ("New file", Target.Description),
        ("Note", "The differences are those at the conversion. Later changes to either file are not in this report."),
        ("Tool", $"{ToolName} {ToolVersion}"),
        ("Generated", GeneratedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)),
    ];

    internal IReadOnlyList<ReportTable> Tables
    {
        get
        {
            if (Losses.Count == 0)
            {
                return [];
            }

            string source = $"Value in the {NameOf(Source.Format)}", target = $"Value in the {TargetFormat}";
            (string Title, string[] ValueHeads, NamedConversionLoss[] Losses)[] kinds =
            [
                .. new[]
                {
                    (Title: "Not carried over", ValueHeads: new[] { source }, Losses: Of(ConversionLossKind.Dropped)),
                    ("Changed", [source, target], Of(ConversionLossKind.Altered)),
                    ("Added", [target], Of(ConversionLossKind.Added)),
                }.Where(k => k.Losses.Length > 0),
            ];
            return
            [
                new("Result", ["Difference", "Number"], kinds.Select(k => new[] { k.Title, k.Losses.Length.ToString(CultureInfo.InvariantCulture) })),
                .. kinds.Select(k => new ReportTable(k.Title, ["Object", "Name", "Place", "Entry", .. k.ValueHeads], k.Losses.Select(Row))),
            ];
        }
    }

    /// <summary>
    /// Adds the names of the objects to <paramref name="losses"/>. To be called with the conversion,
    /// as both documents can be edited afterwards.
    /// </summary>
    /// <param name="losses">The differences.</param>
    /// <param name="source">The document that was converted.</param>
    /// <param name="converted">The document the conversion made.</param>
    public static IReadOnlyList<NamedConversionLoss> NameLosses(IEnumerable<ConversionLoss> losses, DeviceDocument source, DeviceDocument converted)
    {
        ArgumentNullException.ThrowIfNull(losses);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(converted);

        // What was added is in the new document only.
        return [.. losses.Select(l => new NamedConversionLoss(l, ObjectName((l.Kind == ConversionLossKind.Added ? converted : source).ObjectDictionary, l)))];
    }

    private static string ObjectName(ObjectDictionary dictionary, ConversionLoss loss)
    {
        if (loss.Index is not { } index || !dictionary.Objects.TryGetValue(index, out CanOpenObject? o))
        {
            return string.Empty;
        }

        return loss.SubIndex is { } sub && o.SubObjects.TryGetValue(sub, out CanOpenSubObject? subObject)
            ? $"{o.ParameterName} / {subObject.ParameterName}"
            : o.ParameterName;
    }

    private NamedConversionLoss[] Of(ConversionLossKind kind) => [.. Losses.Where(l => l.Loss.Kind == kind)];

    private static string[] Row(NamedConversionLoss named)
    {
        ConversionLoss loss = named.Loss;
        if (loss.Place == ConversionLoss.CommentsPlace)
        {
            return [None, None, "Comments of the file", "Number of comments", loss.Before];
        }

        string[] start = [Address(loss), OrNone(named.ObjectName), loss.Place, loss.Item.Length > 0 ? loss.Item : "(all of it)"];
        return loss.Kind switch
        {
            ConversionLossKind.Dropped => [.. start, OrNone(loss.Before)],
            ConversionLossKind.Altered => [.. start, OrNone(loss.Before), OrNone(loss.After)],
            _ => [.. start, OrNone(loss.After)],
        };
    }

    private static string Address(ConversionLoss loss) => (loss.Index, loss.SubIndex) switch
    {
        ({ } index, { } sub) => $"{ObjectDescriptions.Index(index)}:{sub:X2}",
        ({ } index, _) => ObjectDescriptions.Index(index),
        _ => None,
    };

    private static string OrNone(string text) => text.Length > 0 ? text : None;

    private static string NameOf(DeviceDescriptionFormat format) => format.ToString().ToUpperInvariant();
}

/// <summary>Renders a <see cref="ConversionReport"/> in one of the formats it has.</summary>
public static class ConversionReportFormats
{
    private const string Empty = "Everything was carried over.";

    /// <summary>The formats of a conversion report, both for people.</summary>
    public static IReadOnlyList<ReportFormat> All { get; } = [ReportFormat.Html, ReportFormat.Markdown, ReportFormat.Pdf];

    /// <summary>Renders <paramref name="report"/> in <paramref name="format"/>: text with <c>\n</c> line endings.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is no text format of <see cref="All"/>.</exception>
    public static string Render(ConversionReport report, ReportFormat format)
    {
        ArgumentNullException.ThrowIfNull(report);
        return format switch
        {
            ReportFormat.Html => TableReportWriter.Html(report.Title, report.Facts, report.Tables, Empty),
            ReportFormat.Markdown => TableReportWriter.Markdown(report.Title, report.Facts, report.Tables, Empty),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
        };
    }

    /// <summary>The same report for the PDF, which is no text and has its writer in the application.</summary>
    public static ReportDocument Document(ConversionReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return ReportDocument.OfTables(report.Title, report.Facts, report.Tables, Empty);
    }
}

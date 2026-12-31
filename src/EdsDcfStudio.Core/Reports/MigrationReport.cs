using System.Globalization;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Reports;

/// <summary>
/// What becomes of a configuration in another version of its device, with what was decided. Like the
/// other reports it is a plain model and English (docs/reports.md).
/// </summary>
/// <param name="Configuration">The DCF or XDC.</param>
/// <param name="OldSheet">The EDS or XDD it was made from; <see langword="null"/> without one.</param>
/// <param name="NewSheet">The EDS or XDD of the new version.</param>
/// <param name="RulesPath">The file with the rules; <see langword="null"/> without one.</param>
/// <param name="Migration">The migration.</param>
/// <param name="Decisions">What was decided so far, by the address in the old version.</param>
/// <param name="ToolName">The name of the tool that made the report.</param>
/// <param name="ToolVersion">The tool's version.</param>
/// <param name="GeneratedAt">When the report was made; passed in, so that a report is reproducible.</param>
public sealed record MigrationReport(
    ComparedDocument Configuration,
    ComparedDocument? OldSheet,
    ComparedDocument NewSheet,
    string? RulesPath,
    DcfMigration Migration,
    IReadOnlyDictionary<ParameterAddress, MigrationDecision> Decisions,
    string ToolName,
    string ToolVersion,
    DateTimeOffset GeneratedAt)
{
    internal const string None = "–";

    internal string Title => $"{NameOf(Configuration.Format)} migration: {Configuration.FileName} to {NewSheet.FileName}";

    internal IReadOnlyList<(string Name, string Value)> Facts =>
    [
        ("Configuration", Configuration.Description),
        ("Old version", OldSheet?.Description ?? None),
        ("New version", NewSheet.Description),
        ("Rules", RulesPath ?? None),
        .. Migration.Notes.Select(n => ("Note", NoteText(n, Configuration.Format))),
        ("Tool", $"{ToolName} {ToolVersion}"),
        ("Generated", GeneratedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)),
    ];

    internal IReadOnlyList<ReportTable> Tables
    {
        get
        {
            MigrationItem[] decided = [.. Migration.Items.Where(i => i.NeedsDecision)];
            IReadOnlyList<MigratedSignature>? signatures = Migration.Signatures(Decisions);
            MigratedSignature[] left = [.. signatures?.Where(s => !s.IsCalculated) ?? []];

            // One that was decided about is counted as a decision.
            int leftUndecided = left.Count(s => !s.Item.NeedsDecision);
            var tables = new List<ReportTable>
            {
                new("Result", ["Result", "Number"], Enum.GetValues<MigrationOutcome>()
                    .Select(o => (Text: o == MigrationOutcome.Recalculated && signatures is not null ? "Signature calculated anew" : OutcomeText(o), Count: Migration.Items.Count(i => i.Outcome == o) - (o == MigrationOutcome.Recalculated ? leftUndecided : 0)))
                    .Append((Text: "Signature that cannot be calculated", Count: leftUndecided)).Where(o => o.Count > 0)
                    .Select(o => new[] { o.Text, o.Count.ToString(CultureInfo.InvariantCulture) })),
            };
            Add("Decisions", ["Object", "Name", "Reason", "Old value", "Old default", "New default", "Decision", "New value"], decided, i =>
            {
                MigrationDecision? decision = Decisions.GetValueOrDefault(i.Source!.Value);
                return [i.Address, i.Name, ReasonText(i), Value(i.OldValue), Value(i.OldDefault), Value(i.NewDefault), DecisionText(decision), NewValueText(i, decision, signatures)];
            });
            Add("Changed by a rule", ["Object", "Name", "Old value", "New value", "Note"], Of(MigrationOutcome.ByRule),
                i => [i.Address, i.Name, Value(i.OldValue), Value(i.Kept), i.Rule?.Note ?? string.Empty]);
            if (signatures is null)
            {
                Add("Signatures to be calculated anew", ["Object", "Name", "Old value"], Of(MigrationOutcome.Recalculated), i => [i.Address, i.Name, Value(i.OldValue)]);
            }
            else
            {
                Add("Signatures calculated anew", ["Object", "Name", "Old value", "New value"], [.. signatures.Where(s => s.IsCalculated)], s => [s.Item.Address, s.Item.Name, Value(s.Item.OldValue), Value(s.Value)]);
                Add("Signatures that cannot be calculated", ["Object", "Name", "Old value", "New value", "Without a usable value"], left,
                    s => [s.Item.Address, s.Item.Name, Value(s.Item.OldValue), Value(s.Value), MissingText(s)]);
            }

            Add("Values that are lost", ["Object", "Name", "Reason", "Old value", "Old default"], Of(MigrationOutcome.Removed, MigrationOutcome.ReadOnly, MigrationOutcome.ConfirmationDropped),
                i => [i.Address, i.Name, OutcomeText(i.Outcome), Value(i.OldValue), Value(i.OldDefault)]);
            Add("New parameters", ["Object", "Name", "Default"], Of(MigrationOutcome.New), i => [i.Address, i.Name, Value(i.NewDefault)]);
            Add("Taken over unchanged", ["Object", "Name", "Value", "Configured"], Of(MigrationOutcome.Unchanged),
                i => [i.Address, i.Name, Value(i.Kept), i.IsConfigured ? "yes" : "no"]);
            return tables;

            void Add<T>(string title, string[] heads, T[] items, Func<T, string[]> row)
            {
                if (items.Length > 0)
                {
                    tables.Add(new ReportTable(title, heads, items.Select(row)));
                }
            }
        }
    }

    private MigrationItem[] Of(params MigrationOutcome[] outcomes) => [.. Migration.Items.Where(i => outcomes.Contains(i.Outcome))];

    internal static string NameOf(DeviceDescriptionFormat format) => format.ToString().ToUpperInvariant();

    internal static string Value(string? value) => value ?? None;

    // A signature that is chosen is calculated for the new parameters, which needs all other decisions.
    internal static string NewValueText(MigrationItem item, MigrationDecision? decision, IReadOnlyList<MigratedSignature>? signatures)
        => decision is null ? None
            : item.IsDefaultCalculated && decision.Choice == MigrationChoice.NewDefault ? signatures is null ? "to be calculated" : Value(signatures.First(s => s.Item == item).Value)
            : Value(item.NewValue(decision));

    internal static string MissingText(MigratedSignature signature) => signature.MissingValues.Count > 0 ? string.Join(", ", signature.MissingValues) : None;

    internal static string OutcomeText(MigrationOutcome outcome) => outcome switch
    {
        MigrationOutcome.Unchanged => "Taken over unchanged",
        MigrationOutcome.ByRule => "Changed by a rule",
        MigrationOutcome.Recalculated => "Signature to be calculated anew",
        MigrationOutcome.DefaultChanged => "Default value changed",
        MigrationOutcome.OutOfRange => "Outside the new limits",
        MigrationOutcome.DataTypeChanged => "Data type changed or does not fit",
        MigrationOutcome.MappingBroken => "Mapping does not fit the new version",
        MigrationOutcome.RuleFailed => "Rule cannot convert the value",
        MigrationOutcome.Removed => "Not in the new version",
        MigrationOutcome.ReadOnly => "Read-only in the new version",
        MigrationOutcome.ConfirmationDropped => "Confirmation of the old parameters; only the device confirms the new ones",
        _ => "New parameter",
    };

    internal static string ReasonText(MigrationItem item) => item switch
    {
        { Range: { } range } => $"{OutcomeText(item.Outcome)} ({range})",
        { Outcome: MigrationOutcome.DataTypeChanged } => $"{OutcomeText(item.Outcome)} ({ObjectDescriptions.DataType(item.OldType)} → {ObjectDescriptions.DataType(item.NewType)})",
        _ => OutcomeText(item.Outcome),
    };

    internal static string DecisionText(MigrationDecision? decision) => decision?.Choice switch
    {
        null => "open",
        MigrationChoice.Keep => "old value",
        MigrationChoice.NewDefault => "new default",
        _ => "other value",
    };

    internal static string NoteText(MigrationNote note, DeviceDescriptionFormat format)
    {
        string configuration = NameOf(format), sheet = format.IsIni() ? "EDS" : "XDD";
        return note.Kind switch
        {
            MigrationNoteKind.NoOldDataSheet => $"There is no old {sheet}; the default values in the {configuration} were used.",
            MigrationNoteKind.OldOfOtherDevice => $"The old {sheet} has another vendor or product number than the {configuration}.",
            MigrationNoteKind.NewOfOtherDevice => $"The new {sheet} has another vendor or product number than the {configuration}.",
            MigrationNoteKind.BitRateNotSupported => $"The new version does not support the bit rate of the node, {note.Detail} kbit/s.",
            MigrationNoteKind.ModulesDropped => "The new version does not have all modules of the node; the list of modules was not taken over.",
            MigrationNoteKind.ParameterValuesDropped => "Values the XDC gives parameters of its ApplicationProcess instead of objects were not taken over.",
            MigrationNoteKind.RuleWithoutSource => $"There is a rule for {note.Detail}, which the {configuration} does not have.",
            _ => $"A rule moves an object to {note.Detail}, which the new version does not have.",
        };
    }
}

/// <summary>Renders a <see cref="MigrationReport"/> in one of the formats it has.</summary>
public static class MigrationReportFormats
{
    /// <summary>The formats of a migration report, both for people.</summary>
    public static IReadOnlyList<ReportFormat> All { get; } = [ReportFormat.Html, ReportFormat.Markdown, ReportFormat.Pdf];

    /// <summary>Renders <paramref name="report"/> in <paramref name="format"/>: text with <c>\n</c> line endings.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is no text format of <see cref="All"/>.</exception>
    public static string Render(MigrationReport report, ReportFormat format)
    {
        ArgumentNullException.ThrowIfNull(report);
        return Render(report.Title, report.Facts, report.Tables, format);
    }

    /// <summary>Renders the overview of several configurations in <paramref name="format"/>, like the report about one.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is no text format of <see cref="All"/>.</exception>
    public static string Render(MigrationBatchReport report, ReportFormat format)
    {
        ArgumentNullException.ThrowIfNull(report);
        return Render(report.Title, report.Facts, report.Tables, format);
    }

    private static string Render(string title, IReadOnlyList<(string Name, string Value)> facts, IReadOnlyList<ReportTable> tables, ReportFormat format) => format switch
    {
        ReportFormat.Html => TableReportWriter.Html(title, facts, tables, string.Empty),
        ReportFormat.Markdown => TableReportWriter.Markdown(title, facts, tables, string.Empty),
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };

    /// <summary>The same report for the PDF, which is no text and has its writer in the application.</summary>
    public static ReportDocument Document(MigrationReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return ReportDocument.OfTables(report.Title, report.Facts, report.Tables, string.Empty);
    }

    /// <summary>The same report for the PDF, which is no text and has its writer in the application.</summary>
    public static ReportDocument Document(MigrationBatchReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return ReportDocument.OfTables(report.Title, report.Facts, report.Tables, string.Empty);
    }
}

using System.Globalization;
using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Reports;

/// <summary>One configuration among several that go to the same version of their device.</summary>
/// <param name="Configuration">The DCF or XDC.</param>
/// <param name="Migration">Its migration; <see langword="null"/> when it cannot be migrated.</param>
/// <param name="Decisions">What was decided so far, by the address in the old version.</param>
/// <param name="Problem">Why it cannot be migrated, or why the new file was not written; <see langword="null"/> without a problem.</param>
/// <param name="CreatedName">The name of the new file; <see langword="null"/> until it is written.</param>
public sealed record MigrationBatchFile(
    ComparedDocument Configuration,
    DcfMigration? Migration,
    IReadOnlyDictionary<ParameterAddress, MigrationDecision> Decisions,
    string? Problem = null,
    string? CreatedName = null)
{
    /// <summary>How many questions have no answer yet.</summary>
    public int OpenDecisions => Migration?.Items.Count(i => i.NeedsDecision && !Decisions.ContainsKey(i.Source!.Value)) ?? 0;

    internal string Progress => this switch
    {
        { Problem: { } problem } => problem,
        { Migration: null } => "Not migrated",
        { CreatedName: { } name } => $"Created as {name}",
        { OpenDecisions: > 0 } => "Decisions open",
        _ => "Ready",
    };
}

/// <summary>
/// What becomes of several configurations of one device in another version of it: one row for each file, then
/// what was decided and what is lost in all of them. English and without a culture, like <see cref="MigrationReport"/>.
/// </summary>
/// <param name="NewSheet">The EDS or XDD of the new version.</param>
/// <param name="RulesPath">The file with the rules; <see langword="null"/> without one.</param>
/// <param name="Files">The configurations.</param>
/// <param name="ToolName">The name of the tool that made the report.</param>
/// <param name="ToolVersion">The tool's version.</param>
/// <param name="GeneratedAt">When the report was made; passed in, so that a report is reproducible.</param>
public sealed record MigrationBatchReport(
    ComparedDocument NewSheet,
    string? RulesPath,
    IReadOnlyList<MigrationBatchFile> Files,
    string ToolName,
    string ToolVersion,
    DateTimeOffset GeneratedAt)
{
    internal string Title => $"Migration of {Files.Count.ToString(CultureInfo.InvariantCulture)} configurations to {NewSheet.FileName}";

    internal IReadOnlyList<(string Name, string Value)> Facts =>
    [
        ("New version", NewSheet.Description),
        ("Rules", RulesPath ?? MigrationReport.None),
        ("Tool", $"{ToolName} {ToolVersion}"),
        ("Generated", GeneratedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)),
    ];

    internal IReadOnlyList<ReportTable> Tables
    {
        get
        {
            // Every calculation makes the new configuration, so that there is one for each file.
            var signatures = new Dictionary<MigrationBatchFile, IReadOnlyList<MigratedSignature>?>(ReferenceEqualityComparer.Instance);
            foreach (MigrationBatchFile file in Files)
            {
                signatures[file] = file.Migration?.Signatures(file.Decisions);
            }

            var tables = new List<ReportTable>
            {
                new("Files", ["File", "Path", "Node-ID", "State", "Taken over", "By rule", "To decide", "Open", "Lost", "New"], Files.Select(f => Row(
                    f.Configuration.FileName,
                    f.Configuration.FilePath ?? MigrationReport.None,
                    f.Migration is { } migration ? Text(migration.NodeId) : MigrationReport.None,
                    Left(f).Any() ? $"{f.Progress}; signature cannot be calculated" : f.Progress,
                    Count(f, i => i.Outcome == MigrationOutcome.Unchanged),
                    Count(f, i => i.Outcome is MigrationOutcome.ByRule or MigrationOutcome.Recalculated),
                    Count(f, i => i.NeedsDecision),
                    f.Migration is null ? MigrationReport.None : Text(f.OpenDecisions),
                    Count(f, i => i.IsLost),
                    Count(f, i => i.Outcome == MigrationOutcome.New)))),
            };
            Add("Notes", ["File", "Note"], f => f.Migration!.Notes.Select(n => Row(MigrationReport.NoteText(n, f.Configuration.Format))));
            Add("Decisions", ["File", "Object", "Name", "Reason", "Old value", "Decision", "New value"], f => f.Migration!.Items.Where(i => i.NeedsDecision).Select(i =>
            {
                MigrationDecision? decision = f.Decisions.GetValueOrDefault(i.Source!.Value);
                return Row(i.Address, i.Name, MigrationReport.ReasonText(i), MigrationReport.Value(i.OldValue), MigrationReport.DecisionText(decision), MigrationReport.NewValueText(i, decision, signatures[f]));
            }));
            Add("Signatures that cannot be calculated", ["File", "Object", "Name", "Old value", "New value", "Without a usable value"], f => Left(f)
                .Select(s => Row(s.Item.Address, s.Item.Name, MigrationReport.Value(s.Item.OldValue), MigrationReport.Value(s.Value), MigrationReport.MissingText(s))));
            Add("Values that are lost", ["File", "Object", "Name", "Reason", "Old value"], f => f.Migration!.Items.Where(i => i.IsLost)
                .Select(i => Row(i.Address, i.Name, MigrationReport.OutcomeText(i.Outcome), MigrationReport.Value(i.OldValue))));
            return tables;

            // The signatures the new file has as the new version states them, because they cannot be calculated.
            IEnumerable<MigratedSignature> Left(MigrationBatchFile file) => signatures[file]?.Where(s => !s.IsCalculated) ?? [];

            void Add(string title, string[] heads, Func<MigrationBatchFile, IEnumerable<string[]>> rowsOf)
            {
                string[][] rows = [.. Files.Where(f => f.Migration is not null).SelectMany(f => rowsOf(f).Select(r => r.Prepend(f.Configuration.FileName).ToArray()))];
                if (rows.Length > 0)
                {
                    tables.Add(new ReportTable(title, heads, rows));
                }
            }
        }
    }

    private static string Count(MigrationBatchFile file, Func<MigrationItem, bool> of) => file.Migration is { } migration ? Text(migration.Items.Count(of)) : MigrationReport.None;

    private static string[] Row(params string[] cells) => cells;

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}

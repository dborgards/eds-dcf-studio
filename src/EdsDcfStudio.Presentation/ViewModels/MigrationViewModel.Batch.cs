using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// Several configurations that go to the same version with the same rules. The parameters and decisions
/// below are always those of one of them (docs/decisions/0043-migration-of-several-configurations.md).
/// </summary>
public sealed partial class MigrationViewModel
{
    // Whether the rows were analyzed with other files than those chosen now, or not at all.
    private bool _isBatchStale;

    // True while the row follows the configuration that shows.
    private bool _isFollowing;

    /// <summary>The configurations; empty while a single one is migrated.</summary>
    public ObservableCollection<MigrationBatchRowViewModel> BatchRows { get; } = [];

    /// <summary>The one whose parameters show; choosing another shows those of that one.</summary>
    [ObservableProperty]
    public partial MigrationBatchRowViewModel? SelectedBatchRow { get; set; }

    /// <summary>Whether there are several configurations.</summary>
    public bool HasBatch => BatchRows.Count > 0;

    /// <summary>Whether there is something to give an overview of.</summary>
    public bool CanExportBatch => HasBatch && NewSheet.Selected is not null;

    /// <summary>How many there are, and how far they are.</summary>
    [ObservableProperty]
    public partial string BatchText { get; private set; } = string.Empty;

    /// <summary>The new files are being written.</summary>
    [ObservableProperty]
    public partial bool IsCreatingBatch { get; private set; }

    /// <summary>The overview of all configurations, with the decisions so far.</summary>
    /// <param name="toolVersion">The version of the application.</param>
    /// <param name="generatedAt">The time to stamp the report with.</param>
    /// <returns>The report; <see langword="null"/> without several configurations or a version to go to.</returns>
    internal MigrationBatchReport? CreateBatchReport(string toolVersion, DateTimeOffset generatedAt)
        => HasBatch && NewSheet.Selected is { } next
            ? new MigrationBatchReport(
                Describe(next, FormatOf(next)),
                RulesPath,
                [.. BatchRows.Select(DescribeRow)],
                ValidationReport.DefaultToolName,
                toolVersion,
                generatedAt)
            : null;

    /// <summary>Asks for more configurations; the one that shows is the first of them.</summary>
    [RelayCommand]
    private async Task AddConfigurationsAsync()
    {
        string[] paths = [.. (await _filePicker.PickConfigurationsAsync()).Where(Configuration.Takes).Select(Path.GetFullPath)];
        if (paths.Length == 0)
        {
            return;
        }

        if (!HasBatch && Configuration.Selected is { Path: { Length: > 0 } shown })
        {
            Add(shown, _decisions);
        }

        foreach (string path in paths)
        {
            Add(path, []);
        }

        _isBatchStale = true;
        if (Configuration.Selected is null)
        {
            // Starts the analysis as well.
            Configuration.Selected = Configuration.For(BatchRows[0].Path);
        }
        else
        {
            SelectBatchRow(BatchRowOf(Configuration.Selected));
            _ = RunAsync();
        }

        await Running;

        void Add(string path, Dictionary<ParameterAddress, (MigrationItem, MigrationDecision)> decisions)
        {
            if (!BatchRows.Any(r => FilePaths.AreSameFile(r.Path, path)))
            {
                BatchRows.Add(new MigrationBatchRowViewModel(path, decisions, _localizer));
            }
        }
    }

    /// <summary>Goes back to a single configuration, the one that shows.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeBatch))]
    private void CloseBatch()
    {
        ClearBatch();
        OnPropertyChanged(nameof(HasAnySide));
    }

    /// <summary>
    /// Answers, in the other configurations, the open questions that were decided for the one that shows: the
    /// same parameter with the same values. What was decided there already stays.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanShareDecisions))]
    private void ShareDecisions()
    {
        MigrationBatchRowViewModel shown = SelectedBatchRow!;
        Dictionary<ParameterAddress, MigrationDecision> decided = Decided();
        int answers = 0, files = 0;
        foreach (MigrationBatchRowViewModel row in BatchRows.Where(r => r != shown && r.Migration is not null))
        {
            Dictionary<ParameterAddress, MigrationItem> items = row.Migration!.Items.Where(i => i.NeedsDecision).ToDictionary(i => i.Source!.Value);
            int before = row.Decisions.Count;

            // A mapping of which a part is decided already is left open: two answers would split it.
            KeyValuePair<ParameterAddress, MigrationDecision>[] fitting =
            [
                .. row.Migration.DecisionsLike(_migration!, decided)
                    .Where(d => !row.Migration.DecidedWith(items[d.Key]).Any(i => row.Decisions.ContainsKey(i.Source!.Value))),
            ];
            foreach ((ParameterAddress address, MigrationDecision decision) in fitting)
            {
                row.Decisions.Add(address, (items[address], decision));
            }

            if (row.Decisions.Count > before)
            {
                answers += row.Decisions.Count - before;
                files++;
                row.Refresh();
            }
        }

        OnBatchChanged();
        _report(l => l.Format("Migrate_Shared", answers, files));
    }

    /// <summary>
    /// Writes the new file of every configuration without an open decision, beside the old one. A file that
    /// is there already is not replaced.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCreateBatch))]
    private async Task CreateBatchAsync()
    {
        IsCreatingBatch = true;
        OnBatchChanged();
        try
        {
            // The files as they are now, not as they were when they were chosen.
            _isBatchStale = true;
            _ = RunAsync();
            while (_isBatchStale)
            {
                await Running;
            }

            // All at once: what shows can be changed while the files are written.
            (MigrationBatchRowViewModel Row, DeviceDocument Made)[] ready = [.. BatchRows.Where(r => r.IsReady).Select(r => (r, r.Migration!.Create(_documents, r.Decided())))];
            int written = 0;
            foreach ((MigrationBatchRowViewModel row, DeviceDocument made) in ready)
            {
                string name = made.FileName, target = Path.Join(Path.GetDirectoryName(row.Path), name);
                if (File.Exists(target))
                {
                    row.NotCreated(l => l.Format("Migrate_BatchExists", name), $"{name} exists already and was not replaced");
                    continue;
                }

                try
                {
                    await _documents.SaveAsync(made, target);
                    row.Created(name);
                    written++;
                }
                catch (DeviceDocumentException ex)
                {
                    string key = $"Status_Error_{ex.Error}", reason = ex.Message;
                    row.NotCreated(l => l.Format(key, name, reason), $"{name} was not written: {reason}");
                }
            }

            int all = BatchRows.Count;
            _report(l => l.Format("Migrate_BatchWritten", written, all));
        }
        finally
        {
            IsCreatingBatch = false;
            OnBatchChanged();
        }
    }

    private bool CanChangeBatch() => HasBatch && !IsCreatingBatch;

    private bool CanShareDecisions() => !IsCreatingBatch && !IsRunning && BatchRows.Count > 1 && SelectedBatchRow is not null && _migration is not null && _decisions.Count > 0;

    private bool CanCreateBatch() => !IsCreatingBatch && BatchRows.Any(r => r.IsReady);

    partial void OnSelectedBatchRowChanged(MigrationBatchRowViewModel? value)
    {
        if (!_isFollowing && value is not null)
        {
            Configuration.Selected = Configuration.For(value.Path);
        }
    }

    private void SelectBatchRow(MigrationBatchRowViewModel? row)
    {
        _isFollowing = true;
        SelectedBatchRow = row;
        _isFollowing = false;
    }

    private MigrationBatchRowViewModel? BatchRowOf(CompareSourceViewModel? source)
        => source is null ? null : BatchRows.FirstOrDefault(r => source.Path.Length > 0 && FilePaths.AreSameFile(r.Path, source.Path));

    private void ClearBatch()
    {
        SelectBatchRow(null);
        BatchRows.Clear();
        OnBatchChanged();
    }

    // After the configuration that shows, so that this one is not kept waiting for the others. A run that a
    // newer one overtook leaves the rest to that.
    private async Task RunBatchAsync(int run)
    {
        if (run != _runs || !_isBatchStale)
        {
            return;
        }

        DeviceDocument? next = null;
        IReadOnlyList<MigrationRule> rules = [];
        Func<ILocalizer, string>? problem = null;
        string? forReport = null;
        if (HasBatch && NewSheet.Selected is { } newSource)
        {
            try
            {
                next = await newSource.ReadAsync();
                if (run != _runs)
                {
                    return;
                }

                // The run before did not look for them when the configuration that shows cannot be migrated.
                RulesPath = _chosenRules ?? MigrationRuleFile.Find(next);
                rules = RulesPath is { } path ? MigrationRuleFile.Read(path) : [];
                _ruleCount = rules.Count;
                RenderTexts();
            }
            catch (DeviceDocumentException ex)
            {
                (problem, forReport) = Unreadable(newSource.Title, ex);
            }
            catch (MigrationRuleFileException ex)
            {
                string reason = ex.Message, name = Path.GetFileName(RulesPath)!;
                (next, problem, forReport) = (null, l => l.Format("Migrate_RulesFailed", name, reason), reason);
            }
        }

        // One old version for all when it was chosen, otherwise the one each configuration was made from.
        Dictionary<CompareSourceViewModel, DeviceDocument> read = [];
        foreach (MigrationBatchRowViewModel row in BatchRows.ToArray())
        {
            DcfMigration? migration = null;
            (Func<ILocalizer, string>? why, string? inReport) = (problem, forReport);
            if (next is not null)
            {
                (migration, why, inReport) = await AnalyzeAsync(row.Path, next, rules, read);
            }

            if (run != _runs)
            {
                return;
            }

            if (migration is not null)
            {
                DropOutdated(row.Decisions, migration);
            }

            row.Set(migration, why, inReport);
        }

        _isBatchStale = false;
        OnBatchChanged();
    }

    private async Task<(DcfMigration? Migration, Func<ILocalizer, string>? Problem, string? ForReport)> AnalyzeAsync(
        string path, DeviceDocument next, IReadOnlyList<MigrationRule> rules, Dictionary<CompareSourceViewModel, DeviceDocument> read)
    {
        CompareSourceViewModel source = Configuration.For(path), newSource = NewSheet.Selected!;
        string reading = source.Title;
        try
        {
            DeviceDocument configuration = await source.ReadAsync();
            CompareSourceViewModel? oldSource = _foundOld || OldSheet.Selected is null
                ? FindOldSheet(configuration, newSource) is { } found ? OldSheet.For(found) : null
                : OldSheet.Selected;
            DeviceDocument? old = null;
            if (oldSource is not null)
            {
                reading = oldSource.Title;
                if (!read.TryGetValue(oldSource, out old))
                {
                    read[oldSource] = old = await oldSource.ReadAsync();
                }
            }

            return Refusal(source.Title, configuration, old, next) is { } refusal
                ? (null, refusal, DcfMigration.HasNodeId(configuration) ? "The format does not go with that of the old or new version" : "No node-ID from 1 to 127")
                : (DcfMigration.Analyze(configuration, old, next, rules), null, null);
        }
        catch (DeviceDocumentException ex)
        {
            (Func<ILocalizer, string> problem, string forReport) = Unreadable(reading, ex);
            return (null, problem, forReport);
        }
    }

    private static (Func<ILocalizer, string> Problem, string ForReport) Unreadable(string name, DeviceDocumentException ex)
    {
        string key = $"Status_Error_{ex.Error}", reason = ex.Message;
        return (l => l.Format(key, name, reason), $"{name} cannot be read: {reason}");
    }

    private MigrationBatchFile DescribeRow(MigrationBatchRowViewModel row)
    {
        CompareSourceViewModel source = Configuration.For(row.Path);
        return new MigrationBatchFile(Describe(source, FormatOf(source)), row.Migration, row.Decided(), row.Problem, row.CreatedName);
    }

    // Only files with a known extension can be chosen.
    private static DeviceDescriptionFormat FormatOf(CompareSourceViewModel source)
    {
        _ = DeviceDescriptionFormats.TryFromPath(source.Title, out DeviceDescriptionFormat format);
        return format;
    }

    private void OnBatchChanged()
    {
        BatchText = RenderBatch();
        OnPropertyChanged(nameof(HasBatch));
        OnPropertyChanged(nameof(CanExportBatch));
        CloseBatchCommand.NotifyCanExecuteChanged();
        ShareDecisionsCommand.NotifyCanExecuteChanged();
        CreateBatchCommand.NotifyCanExecuteChanged();
    }

    private string RenderBatch()
        => !HasBatch ? string.Empty : _localizer.Format(
            "Migrate_BatchSummary", BatchRows.Count, BatchRows.Count(r => r.IsReady || r.IsCreated), BatchRows.Count(r => r.IsOpen), BatchRows.Count(r => r.HasProblem));
}

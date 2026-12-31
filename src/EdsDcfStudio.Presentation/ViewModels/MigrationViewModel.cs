using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The migration view: a configuration, the version of the device it was made for and the one to go to;
/// what becomes of each parameter, the decisions, the rules and the new configuration
/// (docs/decisions/0039-dcf-migration.md).
/// </summary>
public sealed partial class MigrationViewModel : ObservableObject
{
    private readonly ObservableCollection<DocumentViewModel> _open;
    private readonly IDeviceDocumentService _documents;
    private readonly IFilePickerService _filePicker;
    private readonly ILocalizer _localizer;
    private readonly Action<DeviceDocument, string> _created;
    private readonly Action<Func<ILocalizer, string>> _report;

    // About the configuration that shows; each one of several has its own.
    private Dictionary<ParameterAddress, (MigrationItem Item, MigrationDecision Decision)> _decisions = [];
    private DcfMigration? _migration;
    private (ComparedDocument Configuration, ComparedDocument? Old, ComparedDocument New)? _files;
    private Func<ILocalizer, string>? _error;

    // A file of rules that was opened stays; otherwise it is the one beside the new EDS or XDD.
    private string? _chosenRules;
    private int _ruleCount;

    // Whether the old EDS or XDD was found through the configuration; it then follows that.
    private bool _foundOld;

    // Counts the runs that were started: one that ends after a newer one began is dropped.
    private int _runs;

    /// <summary>Creates the view.</summary>
    /// <param name="open">The open documents.</param>
    /// <param name="documents">Reads files and creates the configuration.</param>
    /// <param name="filePicker">Asks for files.</param>
    /// <param name="localizer">Renders the texts.</param>
    /// <param name="created">Shows the new configuration, made from the file with the name given.</param>
    /// <param name="report">Says something in the status line.</param>
    public MigrationViewModel(
        ObservableCollection<DocumentViewModel> open,
        IDeviceDocumentService documents,
        IFilePickerService filePicker,
        ILocalizer localizer,
        Action<DeviceDocument, string> created,
        Action<Func<ILocalizer, string>> report)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(filePicker);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(created);
        ArgumentNullException.ThrowIfNull(report);
        (_open, _documents, _filePicker, _localizer, _created, _report) = (open, documents, filePicker, localizer, created, report);
        Configuration = Side(DeviceDescriptionFormat.Dcf, DeviceDescriptionFormat.Xdc);
        OldSheet = Side(DeviceDescriptionFormat.Eds, DeviceDescriptionFormat.Xdd);
        NewSheet = Side(DeviceDescriptionFormat.Eds, DeviceDescriptionFormat.Xdd);
        RenderTexts();

        MigrationSideViewModel Side(params DeviceDescriptionFormat[] formats)
            => new(formats, open, documents, filePicker, OnSideChanged, (name, wanted) => _report(l => l.Format("Migrate_WrongFormat", name, string.Join('/', wanted.Select(NameOf)))));
    }

    /// <summary>The configuration to migrate.</summary>
    public MigrationSideViewModel Configuration { get; }

    /// <summary>The EDS or XDD the configuration was made from; may be missing.</summary>
    public MigrationSideViewModel OldSheet { get; }

    /// <summary>The EDS or XDD of the version to go to.</summary>
    public MigrationSideViewModel NewSheet { get; }

    /// <summary>The analysis that runs, or the last one; ends when its result shows.</summary>
    public Task Running { get; private set; } = Task.CompletedTask;

    /// <summary>The parameters the filter lets through.</summary>
    public ReplaceableCollection<MigrationRowViewModel> Rows { get; } = [];

    /// <summary>The chosen row.</summary>
    [ObservableProperty]
    public partial MigrationRowViewModel? SelectedRow { get; set; }

    /// <summary>All chosen rows, in the order of the list; set by the view.</summary>
    public IReadOnlyList<MigrationRowViewModel> SelectedRows
    {
        get;
        set
        {
            field = value;
            OnSelectionChanged();
        }
    } = [];

    /// <summary>Show what is or was to be decided.</summary>
    [ObservableProperty]
    public partial bool ShowDecisions { get; set; } = true;

    /// <summary>Show the values that are lost.</summary>
    [ObservableProperty]
    public partial bool ShowLost { get; set; } = true;

    /// <summary>Show the parameters only the new version has.</summary>
    [ObservableProperty]
    public partial bool ShowNew { get; set; } = true;

    /// <summary>Show the values a rule changed.</summary>
    [ObservableProperty]
    public partial bool ShowByRule { get; set; } = true;

    /// <summary>Show the values that are taken over as they are; off at first, because they are the many.</summary>
    [ObservableProperty]
    public partial bool ShowUnchanged { get; set; }

    /// <summary>A result is there.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPrompt))]
    [NotifyPropertyChangedFor(nameof(ShowNoRows))]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    public partial bool HasResult { get; private set; }

    /// <summary>The files are being read; until that ends the result is the one before.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    [NotifyCanExecuteChangedFor(nameof(ShareDecisionsCommand))]
    [NotifyCanExecuteChangedFor(nameof(KeepCommand))]
    [NotifyCanExecuteChangedFor(nameof(TakeDefaultCommand))]
    [NotifyCanExecuteChangedFor(nameof(TakeOtherCommand))]
    public partial bool IsRunning { get; private set; }

    /// <summary>Why there is no result; empty when nothing failed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    [NotifyPropertyChangedFor(nameof(ShowPrompt))]
    public partial string ErrorText { get; private set; } = string.Empty;

    /// <summary>What is to be known beside the parameters; empty when nothing is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    public partial string NoteText { get; private set; } = string.Empty;

    /// <summary>How many decisions are open, or that the configuration can be created.</summary>
    [ObservableProperty]
    public partial string SummaryText { get; private set; } = string.Empty;

    /// <summary>The file with the rules and their number, or that there is none.</summary>
    [ObservableProperty]
    public partial string RulesText { get; private set; } = string.Empty;

    /// <summary>The file with the rules; <see langword="null"/> without one.</summary>
    [ObservableProperty]
    public partial string? RulesPath { get; private set; }

    /// <summary>The caption of the switch for <see cref="ShowDecisions"/>, with the number.</summary>
    public string DecisionsText => Counted("Migrate_FilterDecisions", i => i.NeedsDecision);

    /// <summary>The caption of the switch for <see cref="ShowLost"/>, with the number.</summary>
    public string LostText => Counted("Migrate_FilterLost", i => i.IsLost);

    /// <summary>The caption of the switch for <see cref="ShowNew"/>, with the number.</summary>
    public string NewText => Counted("Migrate_FilterNew", i => i.Outcome == MigrationOutcome.New);

    /// <summary>The caption of the switch for <see cref="ShowByRule"/>, with the number.</summary>
    public string ByRuleText => Counted("Migrate_FilterByRule", i => i.Outcome is MigrationOutcome.ByRule or MigrationOutcome.Recalculated);

    /// <summary>The caption of the switch for <see cref="ShowUnchanged"/>, with the number.</summary>
    public string UnchangedText => Counted("Migrate_FilterUnchanged", i => i.Outcome == MigrationOutcome.Unchanged);

    /// <summary><see langword="true"/> when the migration failed.</summary>
    public bool HasError => ErrorText.Length > 0;

    /// <summary><see langword="true"/> when <see cref="NoteText"/> says something.</summary>
    public bool HasNote => NoteText.Length > 0;

    /// <summary><see langword="true"/> when there is a file to clear.</summary>
    public bool HasAnySide => Configuration.Selected is not null || OldSheet.Selected is not null || NewSheet.Selected is not null || HasBatch;

    /// <summary><see langword="true"/> while a file is still to be chosen.</summary>
    public bool ShowPrompt => !HasResult && !HasError;

    /// <summary><see langword="true"/> when the filter leaves nothing to show.</summary>
    public bool ShowNoRows => HasResult && Rows.Count == 0;

    /// <summary>How many of the chosen rows can be decided about.</summary>
    [ObservableProperty]
    public partial string SelectionText { get; private set; } = string.Empty;

    /// <summary>Whether a chosen row can be decided about.</summary>
    public bool CanDecide => SelectedRows.Any(r => r.Item.NeedsDecision);

    /// <summary>Whether the old value of a chosen row can be kept.</summary>
    public bool CanKeep => SelectedRows.Any(r => r.Item.NeedsDecision && r.Item.CanKeep);

    /// <summary>Whether a row is chosen.</summary>
    public bool HasSelection => SelectedRows.Count > 0;

    /// <summary>Whether <see cref="SelectionText"/> says something.</summary>
    public bool HasSeveral => SelectionText.Length > 0;

    /// <summary>Whether a chosen row is a PDO mapping entry that is decided with others of its mapping.</summary>
    public bool IsMapping => SelectedRows.Any(r => r.Item.NeedsDecision && _migration!.DecidedWith(r.Item).Skip(1).Any());

    /// <summary>What keeping the old value writes for the chosen row.</summary>
    public string KeptValue => SelectedRows.Count == 1 ? SelectedRows[0].Item.Kept ?? string.Empty : string.Empty;

    /// <summary>Whether one row is chosen and can be decided about, so that its values can be shown.</summary>
    public bool CanDecideOne => SelectedRows is [{ Item.NeedsDecision: true }];

    /// <summary>Whether another value can be typed: for one row, but not for a part of a PDO mapping, or where only the new default fits.</summary>
    public bool CanTypeOther => CanDecideOne && !IsMapping && !SelectedRows[0].Item.IsDefaultOnly;

    /// <summary>Another value, as typed.</summary>
    [ObservableProperty]
    public partial string OtherText { get; set; } = string.Empty;

    /// <summary>Why <see cref="OtherText"/> was refused; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOtherError))]
    public partial string OtherError { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> while <see cref="OtherError"/> has something to show.</summary>
    public bool HasOtherError => OtherError.Length > 0;

    /// <summary>The rule for the chosen row; <see langword="null"/> when none or several are chosen, or the old version does not have it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRuleForm))]
    public partial MigrationRuleFormViewModel? RuleForm { get; private set; }

    /// <summary><see langword="true"/> when there is a <see cref="RuleForm"/>.</summary>
    public bool HasRuleForm => RuleForm is not null;

    /// <summary>
    /// The view came to the front. Without any file yet it starts with the document in front, and with
    /// the only open configuration. Then it looks at the files, again if it did before.
    /// </summary>
    /// <param name="inFront">The document in front in the documents view.</param>
    /// <returns>A task that ends when the result shows.</returns>
    internal Task EnterAsync(DocumentViewModel? inFront)
    {
        if (!HasAnySide)
        {
            NewSheet.Set(NewSheet.For(inFront));
            Configuration.Set(Configuration.For(inFront) ?? (Configuration.Sources.Count == 1 ? Configuration.Sources[0] : null));
        }

        _isBatchStale = true;
        return RunAsync();
    }

    /// <summary>Chooses the configuration to migrate.</summary>
    /// <param name="document">An open DCF or XDC.</param>
    internal void Start(DocumentViewModel document) => Configuration.Selected = Configuration.For(document);

    /// <summary>Gives up the files, the rules and the decisions.</summary>
    internal void Clear()
    {
        Configuration.Clear();
        OldSheet.Clear();
        NewSheet.Clear();
        ClearBatch();
        _decisions = [];
        _chosenRules = null;
        _ = RunAsync();
    }

    /// <summary>The report on what shows, with the decisions so far.</summary>
    /// <param name="toolVersion">The version of the application.</param>
    /// <param name="generatedAt">The time to stamp the report with.</param>
    /// <returns>The report; <see langword="null"/> without a result.</returns>
    internal MigrationReport? CreateReport(string toolVersion, DateTimeOffset generatedAt)
        => _migration is { } migration && _files is var (configuration, old, next)
            ? new MigrationReport(configuration, old, next, RulesPath, migration, Decided(), ValidationReport.DefaultToolName, toolVersion, generatedAt)
            : null;

    internal void Relocalize()
    {
        foreach (MigrationRowViewModel row in Rows)
        {
            row.Relocalize(_localizer);
        }

        foreach (MigrationBatchRowViewModel row in BatchRows)
        {
            row.Relocalize();
        }

        RuleForm?.Relocalize();
        OtherError = string.Empty;
        SelectionText = RenderSelection();
        RenderTexts();
    }

    /// <summary>Keeps the old value of the chosen rows, where that is possible.</summary>
    [RelayCommand(CanExecute = nameof(CanKeepNow))]
    private void Keep() => Decide(new MigrationDecision(MigrationChoice.Keep), r => r.Item.CanKeep);

    /// <summary>Takes the new default for the chosen rows.</summary>
    [RelayCommand(CanExecute = nameof(CanDecideNow))]
    private void TakeDefault() => Decide(new MigrationDecision(MigrationChoice.NewDefault), _ => true);

    /// <summary>Takes the typed value for the chosen row.</summary>
    [RelayCommand(CanExecute = nameof(CanTypeOtherNow))]
    private void TakeOther()
    {
        MigrationItem item = SelectedRows[0].Item;
        ValueInputResult typed = ValueInput.Check(OtherText, item.NewType);
        if (!typed.IsValid)
        {
            OtherError = ObjectFieldViewModel.Refusal(typed)(_localizer);
            return;
        }

        if (typed.Value is not { Length: > 0 } value)
        {
            OtherError = _localizer["Migrate_OtherEmpty"];
            return;
        }

        OtherError = string.Empty;
        Set(item, new MigrationDecision(MigrationChoice.Other, value));
        AfterDecision();
    }

    /// <summary>Makes the new configuration and shows it as an unsaved document.</summary>
    [RelayCommand(CanExecute = nameof(CanCreate))]
    private void Create()
    {
        string source = _files!.Value.Configuration.FileName;
        _created(_migration!.Create(_documents, Decided()), source);
    }

    // While the files are read, the rows are still those of the result before, and the decisions
    // already those of the configuration that was chosen last.
    private bool CanKeepNow() => CanKeep && !IsRunning;

    private bool CanDecideNow() => CanDecide && !IsRunning;

    private bool CanTypeOtherNow() => CanTypeOther && !IsRunning;

    private bool CanCreate() => HasResult && !IsRunning && OpenDecisions == 0;

    /// <summary>Asks for a file with rules.</summary>
    [RelayCommand]
    private async Task ChooseRulesAsync()
    {
        if (await _filePicker.PickMigrationRulesAsync() is { } path)
        {
            _chosenRules = Path.GetFullPath(path);
            _isBatchStale = true;
            await RunAsync();
        }
    }

    private IReadOnlyList<MigrationItem> Items => _migration?.Items ?? [];

    private int OpenDecisions => Items.Count(i => i.NeedsDecision && !_decisions.ContainsKey(i.Source!.Value));

    private Dictionary<ParameterAddress, MigrationDecision> Decided() => _decisions.ToDictionary(d => d.Key, d => d.Value.Decision);

    private void Decide(MigrationDecision decision, Func<MigrationRowViewModel, bool> applies)
    {
        foreach (MigrationRowViewModel row in SelectedRows.Where(r => r.Item.NeedsDecision && applies(r)))
        {
            foreach (MigrationItem item in _migration!.DecidedWith(row.Item))
            {
                Set(item, decision);
            }
        }

        AfterDecision();
    }

    private void Set(MigrationItem item, MigrationDecision decision)
    {
        _decisions[item.Source!.Value] = (item, decision);
        Rows.First(r => ReferenceEquals(r.Item, item)).Decide(decision, _localizer);
    }

    private void AfterDecision()
    {
        SummaryText = RenderSummary();
        CreateCommand.NotifyCanExecuteChanged();
        BatchRowOf(Configuration.Selected)?.Refresh();
        OnBatchChanged();
    }

    partial void OnShowDecisionsChanged(bool value) => ApplyFilter();

    partial void OnShowLostChanged(bool value) => ApplyFilter();

    partial void OnShowNewChanged(bool value) => ApplyFilter();

    partial void OnShowByRuleChanged(bool value) => ApplyFilter();

    partial void OnShowUnchangedChanged(bool value) => ApplyFilter();

    partial void OnSelectedRowChanged(MigrationRowViewModel? value) => SelectedRows = value is null ? [] : [value];

    private void OnSelectionChanged()
    {
        SelectionText = RenderSelection();
        OtherText = string.Empty;
        OtherError = string.Empty;
        RuleForm = SelectedRows is [{ Item: { Source: { } source } item }] ? new MigrationRuleFormViewModel(source, item.Rule?.Object == source ? item.Rule : null, _localizer, PutRuleAsync) : null;
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(HasSeveral));
        OnPropertyChanged(nameof(IsMapping));
        OnPropertyChanged(nameof(KeptValue));
        OnPropertyChanged(nameof(CanDecide));
        OnPropertyChanged(nameof(CanDecideOne));
        OnPropertyChanged(nameof(CanTypeOther));
        KeepCommand.NotifyCanExecuteChanged();
        TakeDefaultCommand.NotifyCanExecuteChanged();
        TakeOtherCommand.NotifyCanExecuteChanged();
    }

    private string RenderSelection()
        => SelectedRows.Count(r => r.Item.NeedsDecision) is > 1 and var count ? _localizer.Format("Compare_TakeSelected", count) : string.Empty;

    // Written at once, so that no rule is lost with the window.
    private async Task PutRuleAsync(MigrationRule rule)
    {
        string suggested = MigrationRuleFile.PathFor(NewSheet.Selected!.Path is { Length: > 0 } path ? path : NewSheet.Selected.Title);
        if ((RulesPath ?? await _filePicker.PickMigrationRulesLocationAsync(suggested)) is not { } target)
        {
            return;
        }

        try
        {
            await MigrationRuleFile.PutAsync(target, rule);
        }
        catch (MigrationRuleFileException ex)
        {
            string reason = ex.Message, name = Path.GetFileName(target);
            _report(l => l.Format("Migrate_RulesNotWritten", name, reason));
            return;
        }

        if (RulesPath is null)
        {
            _chosenRules = Path.GetFullPath(target);
        }

        _isBatchStale = true;
        await RunAsync();
    }

    private void OnSideChanged(MigrationSideViewModel side)
    {
        if (ReferenceEquals(side, Configuration))
        {
            // Decisions are about one node.
            MigrationBatchRowViewModel? row = BatchRowOf(side.Selected);
            _decisions = row?.Decisions ?? [];
            SelectBatchRow(row);
            if (_foundOld)
            {
                OldSheet.Set(null);
            }
        }
        else if (ReferenceEquals(side, OldSheet))
        {
            _foundOld = false;
            _isBatchStale = true;
        }
        else
        {
            _isBatchStale = true;
        }

        _ = RunAsync();
    }

    private Task RunAsync()
    {
        int run = ++_runs;
        return Running = RunAllAsync();

        async Task RunAllAsync()
        {
            await RunAsync(run);
            await RunBatchAsync(run);
        }
    }

    private async Task RunAsync(int run)
    {
        IsRunning = true;
        OnPropertyChanged(nameof(HasAnySide));
        if (Configuration.Selected is not { } configurationSource || NewSheet.Selected is not { } newSource)
        {
            // Several configurations keep the rules they were analyzed with.
            if (!HasBatch || NewSheet.Selected is null)
            {
                RulesPath = _chosenRules;
                _ruleCount = 0;
            }

            SetResult(null, null);
            return;
        }

        string reading = configurationSource.Title;
        try
        {
            DeviceDocument configuration = await configurationSource.ReadAsync();
            if (run == _runs && OldSheet.Selected is null && FindOldSheet(configuration, newSource) is { } found)
            {
                OldSheet.Set(OldSheet.For(found));
                _foundOld = true;
            }

            CompareSourceViewModel? oldSource = OldSheet.Selected;
            reading = oldSource?.Title ?? string.Empty;
            DeviceDocument? old = oldSource is null ? null : await oldSource.ReadAsync();
            reading = newSource.Title;
            DeviceDocument next = await newSource.ReadAsync();
            if (run != _runs)
            {
                return;
            }

            if (Refusal(configurationSource.Title, configuration, old, next) is { } refusal)
            {
                SetResult(null, refusal);
                return;
            }

            // Without the rules the result would be another one, so a file that cannot be read is an error.
            RulesPath = _chosenRules ?? MigrationRuleFile.Find(next);
            reading = Path.GetFileName(RulesPath) ?? string.Empty;
            IReadOnlyList<MigrationRule> rules = RulesPath is { } path ? MigrationRuleFile.Read(path) : [];
            _ruleCount = rules.Count;

            // On this thread: the model of an open document belongs to the editor.
            DcfMigration migration = DcfMigration.Analyze(configuration, old, next, rules);
            _files = (Describe(configurationSource, configuration.Format), oldSource is null ? null : Describe(oldSource, old!.Format), Describe(newSource, next.Format));
            SetResult(migration, null);
        }
        catch (DeviceDocumentException ex)
        {
            if (run == _runs)
            {
                string reason = ex.Message, file = reading, key = $"Status_Error_{ex.Error}";
                SetResult(null, l => l.Format(key, file, reason));
            }
        }
        catch (MigrationRuleFileException ex)
        {
            string reason = ex.Message, file = reading;
            SetResult(null, l => l.Format("Migrate_RulesFailed", file, reason));
        }
    }

    // An EDS or XDD that was replaced by the new version in its place says nothing about the old one.
    private static string? FindOldSheet(DeviceDocument configuration, CompareSourceViewModel newSheet)
        => DcfMigration.FindOldSheet(configuration) is { } found && !(newSheet.Path.Length > 0 && FilePaths.AreSameFile(found, newSheet.Path)) ? found : null;

    // Why a configuration that can be read cannot be migrated with these files.
    private static Func<ILocalizer, string>? Refusal(string name, DeviceDocument configuration, DeviceDocument? old, DeviceDocument next)
        => !DcfMigration.HasNodeId(configuration) ? l => l.Format("Migrate_NoNodeId", name)
            : !DcfMigration.IsVersionFor(configuration, next) || (old is not null && !DcfMigration.IsVersionFor(configuration, old)) ? l => l.Format("Migrate_MixedFormats", name)
            : null;

    private static string NameOf(DeviceDescriptionFormat format) => format.ToString().ToUpperInvariant();

    private static ComparedDocument Describe(CompareSourceViewModel source, DeviceDescriptionFormat format)
        => new(source.Title, source.Path.Length > 0 ? source.Path : null, format, source.IsModified);

    private void SetResult(DcfMigration? migration, Func<ILocalizer, string>? error)
    {
        _migration = migration;
        _error = error;

        if (migration is not null)
        {
            DropOutdated(_decisions, migration);
        }

        ApplyFilter();
        HasResult = migration is not null;
        IsRunning = false;
        RenderTexts();
        CreateCommand.NotifyCanExecuteChanged();
    }

    // A decision stands as long as the question is the same.
    private static void DropOutdated(Dictionary<ParameterAddress, (MigrationItem Item, MigrationDecision Decision)> decisions, DcfMigration migration)
    {
        Dictionary<ParameterAddress, MigrationItem> asked = migration.Items.Where(i => i.NeedsDecision).ToDictionary(i => i.Source!.Value);
        foreach ((ParameterAddress address, (MigrationItem before, MigrationDecision _)) in decisions.ToArray())
        {
            if (!(asked.TryGetValue(address, out MigrationItem? now) && now.AsksSameAs(before)))
            {
                decisions.Remove(address);
            }
        }
    }

    private void ApplyFilter()
    {
        MigrationItem? chosen = SelectedRow?.Item;
        Rows.ReplaceAll(Items.Where(IsShown)
            .Select(i => new MigrationRowViewModel(i, i.Source is { } source && _decisions.TryGetValue(source, out (MigrationItem, MigrationDecision Decision) made) ? made.Decision : null, _localizer)));
        SelectedRows = [];
        SelectedRow = chosen is null ? null : Rows.FirstOrDefault(r => Key(r.Item).Equals(Key(chosen)));
        OnPropertyChanged(nameof(ShowNoRows));
    }

    // By its place in the old version; one that is new has none there.
    private static (bool IsNew, ParameterAddress? Address) Key(MigrationItem item) => (item.Source is null, item.Source ?? item.Target);

    private bool IsShown(MigrationItem item) => item.Outcome switch
    {
        MigrationOutcome.Unchanged => ShowUnchanged,
        MigrationOutcome.ByRule or MigrationOutcome.Recalculated => ShowByRule,
        MigrationOutcome.New => ShowNew,
        MigrationOutcome.Removed or MigrationOutcome.ReadOnly or MigrationOutcome.ConfirmationDropped => ShowLost,
        _ => ShowDecisions,
    };

    private string Counted(string key, Func<MigrationItem, bool> of) => _localizer.Format(key, Items.Count(of));

    private string RenderSummary()
        => !HasResult ? string.Empty : OpenDecisions is > 0 and var open ? _localizer.Format("Migrate_OpenDecisions", open)
            : WithLeftSignatures(_localizer["Migrate_Ready"], _migration!, Decided(), _localizer);

    // A new file with a signature that is not the one of its parameters is no reason to stop, but to be told. Only for
    // a migration without an open decision.
    internal static string WithLeftSignatures(string text, DcfMigration migration, IReadOnlyDictionary<ParameterAddress, MigrationDecision> decisions, ILocalizer localizer)
        => migration.Signatures(decisions)!.Where(s => !s.IsCalculated).Select(s => s.Address).ToArray() is { Length: > 0 } left
            ? $"{text} {localizer.Format("Migrate_SignaturesLeft", string.Join(", ", left))}"
            : text;

    private void RenderTexts()
    {
        ErrorText = _error?.Invoke(_localizer) ?? string.Empty;
        NoteText = string.Join(' ', _migration?.Notes.Select(n => _localizer.Format($"Migrate_Note{n.Kind}", n.Detail)) ?? []);
        BatchText = RenderBatch();
        SummaryText = RenderSummary();
        RulesText = RulesPath is { } path ? _localizer.Format("Migrate_Rules", Path.GetFileName(path), _ruleCount) : _localizer["Migrate_NoRules"];
        OnPropertyChanged(nameof(DecisionsText));
        OnPropertyChanged(nameof(LostText));
        OnPropertyChanged(nameof(NewText));
        OnPropertyChanged(nameof(ByRuleText));
        OnPropertyChanged(nameof(UnchangedText));
    }
}

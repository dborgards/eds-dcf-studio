using System.Collections.ObjectModel;
using System.Collections.Specialized;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>Where the validation of a folder stands.</summary>
public enum FolderRunState
{
    /// <summary>The page exists, the run has not started.</summary>
    NotStarted,

    /// <summary>The folder is being read to find the device descriptions.</summary>
    Listing,

    /// <summary>The files are being validated.</summary>
    Validating,

    /// <summary>Every file was validated.</summary>
    Completed,

    /// <summary>The user cancelled; the rows are the files reached so far.</summary>
    Cancelled,

    /// <summary>The folder itself could not be read.</summary>
    Failed,
}

/// <summary>An observable list that can be replaced as a whole with one change notification.</summary>
/// <typeparam name="T">The type of the items.</typeparam>
public sealed class ReplaceableCollection<T> : ObservableCollection<T>
{
    /// <summary>Replaces all items and tells the view once.</summary>
    /// <param name="items">The new items.</param>
    public void ReplaceAll(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        Items.Clear();
        foreach (T item in items)
        {
            Items.Add(item);
        }

        OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}

/// <summary>One row of the folder summary: a file, and how it came out.</summary>
public sealed partial class FolderRowViewModel : ObservableObject
{
    /// <summary>Creates the row of <paramref name="result"/>.</summary>
    /// <param name="result">The file's result.</param>
    /// <param name="localizer">Renders the state and the profile note.</param>
    public FolderRowViewModel(FolderFileResult result, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(localizer);

        Result = result;
        StateText = string.Empty;
        ProfileCheckText = string.Empty;
        Reason = string.Empty;
        Relocalize(localizer);
    }

    /// <summary>The result the row shows.</summary>
    public FolderFileResult Result { get; }

    /// <summary>The path relative to the folder, with <c>/</c> as separator.</summary>
    public string RelativePath => Result.File.RelativePath;

    /// <summary>The full path of the file.</summary>
    public string FullPath => Result.File.FullPath;

    /// <summary><c>EDS</c>, <c>DCF</c>, <c>XDD</c> or <c>XDC</c>.</summary>
    public string FormatName => DocumentViewModel.NameOf(Result.Format);

    /// <summary>The device profile the file declares (<c>CiA 401</c>); empty when it declares none or could not be read. Not translated.</summary>
    public string ProfileText => Result.Report?.ProfileName ?? string.Empty;

    /// <summary>The number of errors.</summary>
    public int ErrorCount => Result.ErrorCount;

    /// <summary>The number of warnings.</summary>
    public int WarningCount => Result.WarningCount;

    /// <summary>How the file came out.</summary>
    public FolderFileStatus Status => Result.Status;

    /// <summary><see langword="true"/> for a file with errors, or one that could not be read.</summary>
    public bool IsErrorState => Status is FolderFileStatus.Errors or FolderFileStatus.Unreadable;

    /// <summary><see langword="true"/> for a file with warnings and no errors, or with nothing but a network conflict.</summary>
    public bool IsWarningState => Status == FolderFileStatus.WarningsOnly || (Status == FolderFileStatus.Clean && IsInConflict);

    /// <summary><see langword="true"/> for a file that conflicts with another device of its network, which is no finding of its own.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWarningState))]
    public partial bool IsInConflict { get; private set; }

    /// <summary><see langword="true"/> for a file there is something to say about: a finding, a failure or a conflict.</summary>
    public bool IsNoteworthy => HasFindings || IsInConflict;

    internal void SetInConflict(bool value, ILocalizer localizer)
    {
        if (IsInConflict != value)
        {
            IsInConflict = value;
            Relocalize(localizer);
        }
    }

    /// <summary><see langword="true"/> for a file that has findings or could not be read; an excluded file was not checked and has none.</summary>
    public bool HasFindings => Status is not (FolderFileStatus.Clean or FolderFileStatus.Excluded);

    /// <summary>Why the file could not be read (the parser's or the system's English text); empty for a file that was read.</summary>
    /// <remarks>For an excluded file: that the project configuration excludes it, and which.</remarks>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReason))]
    public partial string Reason { get; private set; }

    /// <summary><see langword="true"/> when <see cref="Reason"/> says something.</summary>
    public bool HasReason => Reason.Length > 0;

    /// <summary><see langword="true"/> for a file the project configuration excludes; it is shown muted.</summary>
    public bool IsExcludedState => Status == FolderFileStatus.Excluded;

    /// <summary>The state in words, in the current UI language.</summary>
    [ObservableProperty]
    public partial string StateText { get; private set; }

    /// <summary>
    /// Whether the declared profile was checked ("checked", "not checked"); empty for a file
    /// that declares no profile.
    /// </summary>
    [ObservableProperty]
    public partial string ProfileCheckText { get; private set; }

    // "2 errors, 1 warnings", for a file that has any.
    private string _counts = string.Empty;

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join(RelativePath, FormatName, ProfileText, ProfileCheckText, StateText, _counts, Reason);

    internal void Relocalize(ILocalizer localizer)
    {
        _counts = ErrorCount + WarningCount > 0 ? localizer.Format("Issues_Summary", ErrorCount, WarningCount) : string.Empty;
        StateText = localizer[Status switch
        {
            FolderFileStatus.Clean => IsInConflict ? "Folder_StateConflict" : "Folder_FilesClean",
            FolderFileStatus.WarningsOnly => "Problems_Warnings",
            FolderFileStatus.Errors => "Problems_Errors",
            FolderFileStatus.Excluded => "Folder_FilesExcluded",
            _ => "Folder_FilesUnreadable",
        }];

        Reason = Result.IsExcluded
            ? localizer.Format("Folder_ExcludedBy", Result.ProjectRules.ConfigurationPath ?? string.Empty)
            : Result.FailureMessage ?? string.Empty;

        ProfileCheckText = Result.Report is { DeviceProfile: not null } report
            ? localizer[report.ProfileCheckRan && report.ProfileHasRules ? "Folder_ProfileChecked" : "Folder_ProfileNotChecked"]
            : string.Empty;
    }
}

/// <summary>A device that takes part in a conflict; its command opens the file.</summary>
/// <param name="Text">The file and, for a CAN-ID, the parameter that has it. Not translated.</param>
/// <param name="FullPath">The full path of the file.</param>
public sealed record NetworkPlaceViewModel(string Text, string FullPath);

/// <summary>A node-ID or CAN-ID that several devices of a network use.</summary>
public sealed partial class NetworkConflictViewModel : ObservableObject
{
    /// <summary>How many devices a row names; the reports name all.</summary>
    public const int MaxPlaces = 20;

    private readonly NetworkConflict _conflict;

    /// <summary>Creates the row of <paramref name="conflict"/>.</summary>
    /// <param name="conflict">The conflict.</param>
    /// <param name="localizer">Renders the text.</param>
    public NetworkConflictViewModel(NetworkConflict conflict, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(conflict);
        ArgumentNullException.ThrowIfNull(localizer);

        _conflict = conflict;
        Places = [.. conflict.Places.Take(MaxPlaces).Select(p => new NetworkPlaceViewModel(
            p.Detail(conflict.Kind) is { } detail ? $"{p.Node.File.RelativePath} · {detail}" : p.Node.File.RelativePath,
            p.Node.File.FullPath))];
        Text = string.Empty;
        MoreText = string.Empty;
        Relocalize(localizer);
    }

    /// <summary>What is shared, in the current UI language.</summary>
    [ObservableProperty]
    public partial string Text { get; private set; }

    /// <summary>How many devices are not named; empty when all are.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMore))]
    public partial string MoreText { get; private set; }

    /// <summary><see langword="true"/> when not all devices are named.</summary>
    public bool HasMore => MoreText.Length > 0;

    /// <summary>The devices that share it, up to <see cref="MaxPlaces"/>.</summary>
    public IReadOnlyList<NetworkPlaceViewModel> Places { get; }

    internal void Relocalize(ILocalizer localizer)
    {
        Text = localizer.Format(_conflict.Kind switch
        {
            NetworkConflictKind.NodeId => "Network_SameNodeId",
            NetworkConflictKind.BitRate => "Network_Rates",
            NetworkConflictKind.Variants => "Network_Variants",
            _ => "Network_SameIdentifier",
        }, _conflict.Number);
        int more = _conflict.Places.Count - Places.Count;
        MoreText = more > 0 ? localizer.Format("Network_More", more) : string.Empty;
    }
}

/// <summary>
/// The folder summary page: validates every device description of a folder, shows one row per
/// file, and keeps the results for the export. The files are never opened as tabs; a row's
/// command opens the one file the user asks for.
/// </summary>
public sealed partial class FolderSummaryViewModel : ObservableObject
{
    private readonly FolderValidator _validator;
    private readonly ILocalizer _localizer;
    private readonly Func<SourceValidationOptions> _options;
    private readonly string _toolVersion;
    private readonly TimeProvider _time;
    private readonly Func<string, Task<bool>> _openFile;
    private readonly Action<Func<ILocalizer, string>> _setStatus;
    private readonly List<FolderRowViewModel> _all = [];
    private SourceValidationOptions _ranWith = SourceValidationOptions.BaseRules;
    private CancellationTokenSource? _running;
    private Func<ILocalizer, string> _progress = l => l["Folder_Listing"];
    private int _skippedFolders;
    private IReadOnlyList<ProjectConfigurationUse> _configurations = [];
    private int _devices;

    /// <summary>Creates the page for <paramref name="folderPath"/>; call <see cref="RunAsync"/> to fill it.</summary>
    /// <param name="folderPath">The folder to validate.</param>
    /// <param name="documents">Opens and validates the files.</param>
    /// <param name="localizer">Renders the texts of the page.</param>
    /// <param name="options">The validation options in force when a run starts, as a document tab would use them.</param>
    /// <param name="toolVersion">The application's version, for the reports.</param>
    /// <param name="time">The clock; reports carry its time.</param>
    /// <param name="openFile">Opens a file as a document tab; <see langword="true"/> when it is open afterwards.</param>
    /// <param name="setStatus">Tells the status line what happened, as a recipe that can be rendered again.</param>
    /// <param name="rulesLoader">Finds and reads the project configurations; <see langword="null"/> means EdsDcfNet's own.</param>
    public FolderSummaryViewModel(
        string folderPath,
        IDeviceDocumentService documents,
        ILocalizer localizer,
        Func<SourceValidationOptions> options,
        string toolVersion,
        TimeProvider time,
        Func<string, Task<bool>> openFile,
        Action<Func<ILocalizer, string>> setStatus,
        IProjectRulesLoader? rulesLoader = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(toolVersion);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(openFile);
        ArgumentNullException.ThrowIfNull(setStatus);

        FolderPath = Path.GetFullPath(folderPath);
        _validator = new FolderValidator(documents, rulesLoader);
        _localizer = localizer;
        _options = options;
        _toolVersion = toolVersion;
        _time = time;
        _openFile = openFile;
        _setStatus = setStatus;
        ProgressText = _progress(localizer);
        SkippedText = string.Empty;
        ConfigurationText = string.Empty;
        NetworkText = string.Empty;
        Rows.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ShowNoMatches));
    }

    /// <summary>The full path of the folder.</summary>
    public string FolderPath { get; }

    /// <summary>The name of the folder, without its parents; "folder" for a root.</summary>
    public string FolderName
        => Path.GetFileName(Path.TrimEndingDirectorySeparator(FolderPath)) is { Length: > 0 } name ? name : "folder";

    /// <summary>The rows the filter lets through, in the order of the scan.</summary>
    public ReplaceableCollection<FolderRowViewModel> Rows { get; } = [];

    /// <summary>Where the run stands.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRunning))]
    [NotifyPropertyChangedFor(nameof(IsIndeterminate))]
    [NotifyPropertyChangedFor(nameof(CanExport))]
    [NotifyPropertyChangedFor(nameof(ShowEmpty))]
    [NotifyPropertyChangedFor(nameof(ShowNoMatches))]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    [NotifyCanExecuteChangedFor(nameof(ValidateAgainCommand))]
    public partial FolderRunState State { get; private set; }

    /// <summary><see langword="true"/> while the folder is read or the files are validated.</summary>
    public bool IsRunning => State is FolderRunState.Listing or FolderRunState.Validating;

    /// <summary><see langword="true"/> while the number of files is not known yet.</summary>
    public bool IsIndeterminate => State == FolderRunState.Listing;

    /// <summary>The number of files found in the folder; 0 until the listing is done.</summary>
    [ObservableProperty]
    public partial int Total { get; private set; }

    /// <summary>The number of files validated so far.</summary>
    [ObservableProperty]
    public partial int Done { get; private set; }

    /// <summary>The upper end of the progress bar; never 0.</summary>
    public int ProgressMaximum => Math.Max(Total, 1);

    /// <summary>The sums over the files validated so far.</summary>
    [ObservableProperty]
    public partial FolderTotals Totals { get; private set; } = FolderTotals.None;

    /// <summary>What the run is doing, or how it ended, in the current UI language.</summary>
    [ObservableProperty]
    public partial string ProgressText { get; private set; }

    /// <summary>"Skipped folders: 2"; empty when none were skipped.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSkipped))]
    public partial string SkippedText { get; private set; }

    /// <summary>
    /// The project configuration files that judged the files so far, one line each (path, files
    /// covered; for an invalid one the library's message); empty when none was found.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasConfiguration))]
    public partial string ConfigurationText { get; private set; }

    /// <summary><see langword="true"/> when a project configuration judged any file of the run.</summary>
    public bool HasConfiguration => ConfigurationText.Length > 0;

    /// <summary>
    /// How many devices were compared with the others of their network, and that none is in conflict
    /// when that is so; empty until the run has ended, and when no network has two devices.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNetworks))]
    public partial string NetworkText { get; private set; }

    /// <summary>The networks of two devices or more; empty until the run has ended.</summary>
    internal IReadOnlyList<FolderNetwork> Networks { get; private set; } = [];

    /// <summary>The DCF and XDC files of the run, those that are no node of a network included. What the project configuration excludes is not among them.</summary>
    internal IReadOnlyList<FolderFileResult> Configurations
        => [.. _all.Select(r => r.Result).Where(r => !r.IsExcluded && r.Format is (DeviceDescriptionFormat.Dcf or DeviceDescriptionFormat.Xdc))];

    /// <summary><see langword="true"/> when devices of one network were compared.</summary>
    public bool HasNetworks => NetworkText.Length > 0;

    /// <summary>The node-IDs and CAN-IDs that several devices of a network use.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<NetworkConflictViewModel> Conflicts { get; private set; } = [];

    /// <summary><see langword="true"/> when subfolders were not entered.</summary>
    public bool HasSkipped => _skippedFolders > 0;

    /// <summary>Show only the files that have findings, could not be read or are part of a network conflict.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNoMatches))]
    public partial bool OnlyWithFindings { get; set; }

    /// <summary>The row that is chosen; Enter in the view opens it.</summary>
    [ObservableProperty]
    public partial FolderRowViewModel? SelectedRow { get; set; }

    /// <summary><see langword="true"/> when the run ended and its results can be written as a report.</summary>
    public bool CanExport => State is FolderRunState.Completed or FolderRunState.Cancelled;

    /// <summary><see langword="true"/> when the run found no device description at all.</summary>
    public bool ShowEmpty => State == FolderRunState.Completed && _all.Count == 0;

    /// <summary><see langword="true"/> when files were found but the filter leaves none.</summary>
    public bool ShowNoMatches => OnlyWithFindings && _all.Count > 0 && Rows.Count == 0 && !IsRunning;

    /// <summary>Validates the folder: lists the files, then checks them one after the other off the UI thread, adding a row for each as it is ready. A second run replaces the rows of the first.</summary>
    /// <returns>A task that ends when the run has ended: completed, cancelled or failed. It never throws for those.</returns>
    public async Task RunAsync()
    {
        if (IsRunning)
        {
            return;
        }

        _all.Clear();
        Rows.ReplaceAll([]);
        SelectedRow = null;
        Done = 0;
        Total = 0;
        OnPropertyChanged(nameof(ProgressMaximum));
        Totals = FolderTotals.None;
        SetConfigurations([]);
        SetNetworks([]);
        SetSkipped(0);
        SetProgress(l => l["Folder_Listing"]);
        State = FolderRunState.Listing;
        _setStatus(l => l.Format("Status_FolderValidating", FolderName));

        // Before the listing: a run cancelled while it lists must still report its own options.
        _ranWith = _options();
        using var cancellation = new CancellationTokenSource();
        _running = cancellation;
        Func<ILocalizer, string> status;
        try
        {
            FolderListing listing = await _validator.ListAsync(FolderPath, cancellation.Token);
            SetSkipped(listing.SkippedFolders);
            Total = listing.Files.Count;
            OnPropertyChanged(nameof(ProgressMaximum));
            SetProgress(ValidatingText);
            State = FolderRunState.Validating;

            await foreach (FolderFileResult result in _validator.ValidateAsync(listing, _ranWith, _toolVersion, _time.GetUtcNow(), cancellation.Token))
            {
                Add(result);
            }

            SetNetworks(FolderNetwork.Of(_all.Select(r => r.Result)));
            State = FolderRunState.Completed;
            SetProgress(l => l.Format("Folder_Done", _all.Count));
            FolderTotals totals = Totals;
            int conflicts = Conflicts.Count;
            status = l => conflicts == 0
                ? l.Format("Status_FolderValidated", FolderName, totals.Files, totals.Errors, totals.Warnings)
                : l.Format("Status_FolderValidatedNetwork", FolderName, totals.Files, totals.Errors, totals.Warnings, conflicts);
        }
        catch (OperationCanceledException)
        {
            // The user asked for it (or the page was replaced): what was found so far stays.
            SetNetworks(FolderNetwork.Of(_all.Select(r => r.Result)));
            State = FolderRunState.Cancelled;
            int done = Done;
            int total = Total;
            SetProgress(l => l.Format("Folder_Cancelled", done, total));
            status = l => l.Format("Status_FolderCancelled", FolderName, done, total);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The folder itself cannot be read (gone, no permission): say so on the page and in the status line.
            State = FolderRunState.Failed;
            string reason = ex.Message;
            SetProgress(l => l.Format("Folder_Failed", reason));
            status = l => l.Format("Status_FolderFailed", FolderName, reason);
        }
        finally
        {
            _running = null;
        }

        OnPropertyChanged(nameof(ShowEmpty));
        OnPropertyChanged(nameof(ShowNoMatches));
        _setStatus(status);
    }

    /// <summary>Stops the run between two files; the rows found so far stay. Does nothing when no run is going.</summary>
    [RelayCommand(CanExecute = nameof(IsRunning))]
    public void Cancel() => _running?.Cancel();

    /// <summary>Scans the folder again; the rows of the last run are replaced.</summary>
    [RelayCommand(CanExecute = nameof(CanValidateAgain))]
    private Task ValidateAgainAsync() => RunAsync();

    private bool CanValidateAgain() => !IsRunning;

    /// <summary>Opens the file of <paramref name="row"/> (the chosen row when none is given) as a normal document tab.</summary>
    [RelayCommand]
    private async Task OpenRowAsync(FolderRowViewModel? row)
    {
        if ((row ?? SelectedRow) is { } chosen)
        {
            await _openFile(chosen.FullPath);
        }
    }

    /// <summary>Opens the file of <paramref name="place"/> as a normal document tab.</summary>
    [RelayCommand]
    private Task OpenPlaceAsync(NetworkPlaceViewModel place) => _openFile(place.FullPath);

    /// <summary>Whether <paramref name="fullPath"/> is one of the device descriptions the run has read; a report must never be written over one.</summary>
    /// <param name="fullPath">A full path.</param>
    public bool IsScannedFile(string fullPath)
    {
        ArgumentNullException.ThrowIfNull(fullPath);

        // By the file, not the spelling of its path: a link to a scanned file is that file.
        string target = FilePaths.Resolve(fullPath);
        return _all.Any(r => RecentFileList.PathComparer.Equals(FilePaths.Resolve(r.FullPath), target));
    }

    /// <summary>
    /// Describes the run for a report: every file reached, whatever the filter shows, and whether
    /// the run was cancelled.
    /// </summary>
    /// <param name="toolVersion">The version of the application, for the report's tool entry.</param>
    /// <param name="generatedAt">The time to stamp the report with.</param>
    public FolderReport CreateReport(string toolVersion, DateTimeOffset generatedAt)
    {
        ArgumentNullException.ThrowIfNull(toolVersion);

        return new FolderReport(
            FolderPath,
            ValidationReport.DefaultToolName,
            toolVersion,
            generatedAt,
            _ranWith.CheckProfile,
            _ranWith.IncludeReaderDiagnostics,
            State != FolderRunState.Cancelled,
            _skippedFolders,
            [.. _all.Select(r => r.Result)],
            _ranWith.CheckDataSheet);
    }

    partial void OnOnlyWithFindingsChanged(bool value) => ApplyFilter();

    private void Add(FolderFileResult result)
    {
        var row = new FolderRowViewModel(result, _localizer);
        _all.Add(row);
        Done = _all.Count;
        Totals = FolderTotals.Of(_all.Select(r => r.Result));
        SetConfigurations(ProjectConfigurationUse.Of(_all.Select(r => r.Result)));
        SetProgress(ValidatingText);
        if (!OnlyWithFindings || row.IsNoteworthy)
        {
            Rows.Add(row);
        }
    }

    private string ValidatingText(ILocalizer localizer) => localizer.Format("Folder_Validating", Done, Total);

    private void ApplyFilter()
    {
        Rows.ReplaceAll(OnlyWithFindings ? _all.Where(r => r.IsNoteworthy) : _all);
        if (SelectedRow is { } chosen && !Rows.Contains(chosen))
        {
            SelectedRow = null;
        }

        OnPropertyChanged(nameof(ShowNoMatches));
    }

    private void SetProgress(Func<ILocalizer, string> recipe)
    {
        _progress = recipe;
        ProgressText = recipe(_localizer);
    }

    private void SetConfigurations(IReadOnlyList<ProjectConfigurationUse> uses)
    {
        _configurations = uses;
        ConfigurationText = RenderConfigurations();
    }

    private string RenderConfigurations()
        => string.Join('\n', _configurations.Select(use => use.Status == ProjectRulesStatus.Invalid
            ? _localizer.Format("Folder_RulesInvalid", use.Path, use.Files, use.Error ?? string.Empty)
            : _localizer.Format("Folder_RulesApplied", use.Path, use.Files)));

    private void SetNetworks(IReadOnlyList<FolderNetwork> networks)
    {
        HasAssignments = _all.Any(r => r.Result.Assignments.Count != 0);
        Networks = networks;
        _devices = networks.Sum(n => n.Nodes.Count);
        Conflicts = [.. networks.SelectMany(n => n.Conflicts).Select(c => new NetworkConflictViewModel(c, _localizer))];
        NetworkText = RenderNetworks();
        HashSet<string> involved = [.. networks.SelectMany(n => n.Conflicts).SelectMany(c => c.Places).Select(p => p.Node.File.FullPath)];
        foreach (FolderRowViewModel row in _all)
        {
            row.SetInConflict(involved.Contains(row.Result.File.FullPath), _localizer);
        }

        // Known only at the end, when the rows stand already.
        if (OnlyWithFindings && involved.Count > 0)
        {
            ApplyFilter();
        }
    }

    private string RenderNetworks()
        => _devices == 0 ? string.Empty : _localizer.Format(Conflicts.Count == 0 ? "Network_NoConflicts" : "Network_Conflicts", _devices, Conflicts.Count);

    private void SetSkipped(int count)
    {
        _skippedFolders = count;
        SkippedText = count > 0 ? _localizer.Format("Folder_Skipped", count) : string.Empty;
    }

    internal void Relocalize()
    {
        foreach (FolderRowViewModel row in _all)
        {
            row.Relocalize(_localizer);
        }

        ProgressText = _progress(_localizer);
        SkippedText = _skippedFolders > 0 ? _localizer.Format("Folder_Skipped", _skippedFolders) : string.Empty;
        ConfigurationText = RenderConfigurations();
        foreach (NetworkConflictViewModel conflict in Conflicts)
        {
            conflict.Relocalize(_localizer);
        }

        NetworkText = RenderNetworks();
    }
}

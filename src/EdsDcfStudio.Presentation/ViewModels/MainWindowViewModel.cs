using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Examples;
using EdsDcfStudio.Core.Files;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The main window: the open device descriptions — one per tab, opened from a file or newly
/// created — and the commands that work on the one in front.
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly IDeviceDocumentService _documents;
    private readonly IFilePickerService _filePicker;
    private readonly IConfirmationService _confirmation;
    private readonly IClipboardService _clipboard;
    private readonly IReportPdf _pdf;
    private readonly ISettingsStore _settingsStore;
    private readonly ILocalizer _localizer;
    private readonly AboutViewModel _about;
    private readonly TimeProvider _time;

    // True while the last session is being reopened: the session on disk stays as it was until
    // that is done, so a half-restored one is never stored.
    private bool _restoringSession;

    // True when this run is one comparison (--diff): it does not change what the application
    // remembers of its files, which belongs to the user's other window.
    private bool _isDiffRun;

    // Files asked for from outside (command line, the file manager) open one batch after the
    // other, the session restore first; this is the end of that queue.
    private Task _externalOpens = Task.CompletedTask;
    private bool _startupOver;

    // Save and "Save as" are two commands; one that starts while the other writes would let the
    // slower one point the tab at the wrong file.
    private bool _isSaving;
    private bool _isClosingWindow;

    // The file a "Save as" or a first save is writing: opening it has to wait, or a second tab
    // could read what is about to be replaced.
    private (string Path, Task Done)? _writing;

    // Counts the writes that ended: an open that read while one of them ran cannot trust what it read.
    private int _writesEnded;
    private int _sessionSkipped;
    private Func<ILocalizer, string>? _startupFailure;

    /// <summary>
    /// Produces the status text. Kept as a function so the text can be rendered again when the
    /// language changes instead of staying in the language it was first shown in.
    /// </summary>
    private Func<ILocalizer, string> _status = l => l["Status_Ready"];

    private readonly IProjectRulesLoader? _rulesLoader;

    public MainWindowViewModel(
        IDeviceDocumentService documents,
        IFilePickerService filePicker,
        IConfirmationService confirmation,
        IClipboardService clipboard,
        IReportPdf pdf,
        ISettingsStore settingsStore,
        ILocalizer localizer,
        SettingsViewModel settings,
        AboutViewModel about,
        TimeProvider? timeProvider = null,
        IProjectRulesLoader? rulesLoader = null)
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(filePicker);
        ArgumentNullException.ThrowIfNull(confirmation);
        ArgumentNullException.ThrowIfNull(clipboard);
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(about);

        _documents = documents;
        _filePicker = filePicker;
        _confirmation = confirmation;
        _clipboard = clipboard;
        _pdf = pdf;
        _settingsStore = settingsStore;
        _localizer = localizer;
        Settings = settings;
        About = about;
        _about = about;
        _time = timeProvider ?? TimeProvider.System;
        _rulesLoader = rulesLoader;
        NewDevice = new NewDeviceViewModel(localizer, CreateFromTemplate, () => IsCreating = false, ChooseNewDeviceSourceAsync);
        Compare = CreateCompare();
        Migration = CreateMigration();
        Palette = new CommandPaletteViewModel(localizer, () => ShowDocument ? ActiveDocument : null, PaletteCommands);

        StatusText = _status(_localizer);
        ShowRecentFiles(_settingsStore.Load().RecentFiles);

        Documents.CollectionChanged += (_, _) =>
        {
            SaveSession();
            OnPropertyChanged(nameof(HasDocuments));
            OnPropertyChanged(nameof(ShowWelcome));
            OnPropertyChanged(nameof(ShowTabs));
        };
        _localizer.LanguageChanged += (_, _) => Relocalize();
        About.ManualNotOpened += (_, _) => SetStatus(l => l["Status_ManualNotOpened"]);
        About.ReleasesNotOpened += (_, _) => SetStatus(l => l["Status_ReleasesNotOpened"]);
        Settings.ValidationOptionsChanged += (_, _) =>
        {
            foreach (DocumentViewModel document in Documents)
            {
                document.ValidationOptions = Settings.ValidationOptions;
            }
        };
    }

    /// <summary>Language and theme.</summary>
    public SettingsViewModel Settings { get; }

    /// <summary>Version and project information.</summary>
    public AboutViewModel About { get; }

    /// <summary>The command palette: go to index, and every command by name.</summary>
    public CommandPaletteViewModel Palette { get; }

    /// <summary>
    /// Completes when the view has shown what changed; set by the view. An opened file is checked
    /// after that, because the check would compete with the drawing for the processor.
    /// </summary>
    public Func<Task>? ViewUpdated { get; set; }

    /// <summary>
    /// Raised when the search box should take the focus (Ctrl/⌘ F). The view moves the focus; the
    /// view model has no controls.
    /// </summary>
    public event EventHandler? FocusSearchRequested;

    /// <summary>
    /// Raised when an object was selected on purpose (go to index, next finding), so that the view
    /// can scroll it into sight.
    /// </summary>
    public event EventHandler<ObjectEntryViewModel>? RevealRequested;

    /// <summary>
    /// Raised when the source pane of a document should scroll a line into sight; the sender is
    /// the <see cref="DocumentViewModel"/>, the argument the 1-based line number.
    /// </summary>
    public event EventHandler<int>? SourceRevealRequested;

    /// <summary>The form of the New page.</summary>
    public NewDeviceViewModel NewDevice { get; }

    /// <summary>
    /// The form of the "Create DCF" page, for the document in front; <see langword="null"/> while the
    /// page is not open. Like the New page it covers the document.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDocument))]
    [NotifyPropertyChangedFor(nameof(ShowDcfPage))]
    [NotifyPropertyChangedFor(nameof(SelectedTab))]
    [NotifyCanExecuteChangedFor(nameof(CloseDocumentCommand))]
    public partial DcfFormViewModel? DcfForm { get; private set; }

    /// <summary>The open documents, in the order of their tabs.</summary>
    public ObservableCollection<DocumentViewModel> Documents { get; } = [];

    /// <summary>The document in front, or <see langword="null"/> while none is open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDocument))]
    [NotifyPropertyChangedFor(nameof(IsDocumentNew))]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    [NotifyPropertyChangedFor(nameof(CanWorkOnDocument))]
    [NotifyPropertyChangedFor(nameof(ShowDocument))]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    [NotifyPropertyChangedFor(nameof(SelectedTab))]
    [NotifyCanExecuteChangedFor(nameof(ValidateCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportReportCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportPdoTableCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportDbcCommand))]
    [NotifyCanExecuteChangedFor(nameof(CompareDbcCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportSafetyReportCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportConversionReportCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportDictionaryCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveAsCommand))]
    [NotifyCanExecuteChangedFor(nameof(CloseDocumentCommand))]
    public partial DocumentViewModel? ActiveDocument { get; set; }

    /// <summary>
    /// The view in front: the documents, the folder validation, the comparison or the migration. It is the one fact the window's
    /// layout follows — <see cref="IsShowingDocuments"/>, <see cref="IsShowingFolder"/>,
    /// <see cref="ShowWelcome"/>, <see cref="ShowDocument"/> and the rest are derived from it, so
    /// they cannot contradict each other. Change it with <see cref="SwitchViewCommand"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShowingDocuments))]
    [NotifyPropertyChangedFor(nameof(IsShowingFolder))]
    [NotifyPropertyChangedFor(nameof(ShowWelcome))]
    [NotifyPropertyChangedFor(nameof(ShowDocument))]
    [NotifyPropertyChangedFor(nameof(ShowNewPage))]
    [NotifyPropertyChangedFor(nameof(ShowDcfPage))]
    [NotifyPropertyChangedFor(nameof(ShowInsertPage))]
    [NotifyPropertyChangedFor(nameof(ShowTabs))]
    [NotifyPropertyChangedFor(nameof(ShowFolderPage))]
    [NotifyPropertyChangedFor(nameof(ShowFolderEmpty))]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    [NotifyPropertyChangedFor(nameof(CanWorkOnDocument))]
    [NotifyPropertyChangedFor(nameof(FolderMark))]
    [NotifyPropertyChangedFor(nameof(ShowFolderActivityMark))]
    [NotifyPropertyChangedFor(nameof(ShowFolderErrorMark))]
    [NotifyPropertyChangedFor(nameof(FolderRailTooltip))]
    [NotifyCanExecuteChangedFor(nameof(ValidateCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportReportCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportPdoTableCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportDbcCommand))]
    [NotifyCanExecuteChangedFor(nameof(CompareDbcCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportSafetyReportCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportConversionReportCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportDictionaryCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveAsCommand))]
    [NotifyCanExecuteChangedFor(nameof(CloseDocumentCommand))]
    public partial ShellView ActiveView { get; private set; }

    /// <summary>The folder summary: the result of the last "Validate folder", or <see langword="null"/> when there is none. There is at most one; validating another folder replaces it.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportFolderReportCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportNetworkDbcCommand))]
    [NotifyCanExecuteChangedFor(nameof(CloseDocumentCommand))]
    public partial FolderSummaryViewModel? FolderSummary { get; private set; }

    /// <summary><see langword="true"/> while the documents are in front.</summary>
    public bool IsShowingDocuments => ActiveView == ShellView.Documents;

    /// <summary><see langword="true"/> while the folder validation is in front.</summary>
    public bool IsShowingFolder => ActiveView == ShellView.Folder;

    /// <summary>
    /// <see langword="true"/> while the New page is in progress. The page belongs to the documents
    /// view: it stays as it is while the folder validation is in front.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowWelcome))]
    [NotifyPropertyChangedFor(nameof(ShowDocument))]
    [NotifyPropertyChangedFor(nameof(ShowNewPage))]
    [NotifyPropertyChangedFor(nameof(SelectedTab))]
    [NotifyCanExecuteChangedFor(nameof(CloseDocumentCommand))]
    public partial bool IsCreating { get; set; }

    /// <summary>
    /// The highlighted tab: the document in front, or none while the New page covers it, so that
    /// choosing that same tab again is a change and leaves the New page. It does not depend on
    /// the view: the tab strip is only hidden while the folder validation is in front.
    /// </summary>
    public DocumentViewModel? SelectedTab
    {
        get => IsPageOpen ? null : ActiveDocument;
        set
        {
            if (value is not null)
            {
                Activate(value);
            }
        }
    }

    public bool HasDocument => ActiveDocument is not null;

    /// <summary><see langword="true"/> while at least one document is open; the tabs show then.</summary>
    public bool HasDocuments => Documents.Count > 0;

    /// <summary><see langword="true"/> when the document in front was created and not saved yet.</summary>
    public bool IsDocumentNew => ActiveDocument?.IsNew == true;

    /// <summary>The welcome page shows while the documents are in front and there is nothing else to show.</summary>
    public bool ShowWelcome => IsShowingDocuments && !HasDocuments && !IsCreating;

    /// <summary>The document in front shows: the documents are in front and no page (New, Create DCF, Insert objects, Find and replace) covers it.</summary>
    public bool ShowDocument => IsShowingDocuments && HasDocument && !IsPageOpen;

    /// <summary>The New page shows.</summary>
    public bool ShowNewPage => IsShowingDocuments && IsCreating;

    /// <summary>The "Create DCF" page shows.</summary>
    public bool ShowDcfPage => IsShowingDocuments && DcfForm is not null;

    // A page that covers the document in front is in progress.
    private bool IsPageOpen => IsCreating || DcfForm is not null || InsertForm is not null || ReplaceForm is not null;

    /// <summary>The tab strip shows: it belongs to the documents view and needs a document.</summary>
    public bool ShowTabs => IsShowingDocuments && HasDocuments;

    /// <summary>The folder summary page shows.</summary>
    public bool ShowFolderPage => IsShowingFolder && FolderSummary is not null;

    /// <summary>The folder view shows its empty state: nothing has been validated yet, or the summary was closed.</summary>
    public bool ShowFolderEmpty => IsShowingFolder && FolderSummary is null;

    /// <summary>
    /// <see langword="true"/> when the document in front can be worked on — validated, exported,
    /// saved: it shows (see <see cref="ShowDocument"/>). Nothing acts on a document that the New
    /// page or the folder validation covers.
    /// </summary>
    public bool CanWorkOnDocument => ShowDocument;

    /// <summary>
    /// <see langword="true"/> when the document in front can be saved now: it shows (see
    /// <see cref="ShowDocument"/>) and is new, or an opened EDS or DCF that was changed since it was
    /// opened or last saved.
    /// </summary>
    public bool CanSave => ShowDocument && ActiveDocument is { IsReview: false } active && (active.IsNew || active.IsModified || active.IsEditingValue);

    /// <summary>
    /// <see langword="true"/> when the document in front can be saved under another name: it shows
    /// (see <see cref="ShowDocument"/>) and is new or an opened EDS or DCF, changed or not.
    /// </summary>
    public bool CanSaveAs => ShowDocument && ActiveDocument is { IsReview: false };

    /// <summary>The Undo and Redo buttons show: over a document, and over the comparison once something was taken over there.</summary>
    public bool ShowUndoRedo => ShowDocument || (IsShowingCompare && (Compare.CanUndo || Compare.CanRedo));

    /// <summary>
    /// The title of the Undo command: "Undo", or "Undo: Change DefaultValue of 0x1017" while there
    /// is a change to take back.
    /// </summary>
    public string UndoText => (IsShowingCompare ? Compare.UndoDescription : ActiveDocument?.History.UndoDescription) is { } describe
        ? _localizer.Format("Edit_UndoWith", describe(_localizer))
        : _localizer["Action_Undo"];

    /// <summary>The title of the Redo command; see <see cref="UndoText"/>.</summary>
    public string RedoText => (IsShowingCompare ? Compare.RedoDescription : ActiveDocument?.History.RedoDescription) is { } describe
        ? _localizer.Format("Edit_RedoWith", describe(_localizer))
        : _localizer["Action_Redo"];

    /// <summary>
    /// Set by the window: takes the undo (<see langword="false"/>) or redo (<see langword="true"/>)
    /// to the text box that has the keyboard focus, if there is one, and says whether it did. While
    /// the user types, the text box's own history wins over the document's.
    /// </summary>
    public Func<bool, bool>? TextEditorUndoRedo { get; set; }

    /// <summary>
    /// Set by the window while a text box that can be edited has the keyboard focus: Undo and Redo
    /// are available then, for the text box (<see cref="TextEditorUndoRedo"/>).
    /// </summary>
    public bool IsTextEditorFocused
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                UndoCommand.NotifyCanExecuteChanged();
                RedoCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>
    /// What the rail's folder button shows while another view is in front: an activity mark while
    /// a folder is validated, an error mark when the last run found files with errors or files
    /// that could not be read. No numbers: the page has them.
    /// </summary>
    public RailMark FolderMark
    {
        get
        {
            if (IsShowingFolder || FolderSummary is not { } summary)
            {
                return RailMark.None;
            }

            if (summary.IsRunning)
            {
                return RailMark.Activity;
            }

            return summary.Totals.FilesWithErrors + summary.Totals.UnreadableFiles + summary.Conflicts.Count > 0 ? RailMark.Errors : RailMark.None;
        }
    }

    /// <summary>The activity mark shows on the rail's folder button.</summary>
    public bool ShowFolderActivityMark => FolderMark == RailMark.Activity;

    /// <summary>The error dot shows on the rail's folder button.</summary>
    public bool ShowFolderErrorMark => FolderMark == RailMark.Errors;

    /// <summary>Tooltip of the rail's documents button: its name and the shortcut.</summary>
    public string DocumentsRailTooltip => $"{_localizer["Rail_Documents"]} ({ShortcutText.Command("1")})";

    /// <summary>Tooltip of the rail's folder button: its name and the shortcut.</summary>
    public string FolderRailTooltip
    {
        get
        {
            string tip = $"{_localizer["Rail_Folder"]} ({ShortcutText.Command("2")})";

            // The error mark is too small to carry a tooltip of its own; the button explains it.
            return ShowFolderErrorMark ? tip + Environment.NewLine + _localizer["Rail_FolderErrors"] : tip;
        }
    }

    /// <summary>The window's title: the document in front, with a dot while it has changes that are not saved, and the application.</summary>
    public string WindowTitle => ActiveDocument is null
        ? _localizer["App_Title"]
        : (ActiveDocument.IsReview ? _localizer["Review_Badge"] + " · " : string.Empty) + $"{(ActiveDocument.IsModified ? "● " : string.Empty)}{ActiveDocument.Title} – {_localizer["App_Title"]}";

    /// <summary>The files opened or saved last, most recent first.</summary>
    public ObservableCollection<RecentFileViewModel> RecentFiles { get; } = [];

    [ObservableProperty]
    public partial bool HasRecentFiles { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>The keys that open the search, as the search field shows them.</summary>
    public string PaletteShortcut { get; } = ShortcutText.Command("K");

    /// <summary>Opens the search for objects and functions.</summary>
    [RelayCommand]
    private void OpenPalette()
    {
        // Already open: what was typed stays.
        if (!Palette.IsOpen)
        {
            Palette.Open();
        }
    }

    /// <summary>Asks the view to focus the filter above the object list; there is one while a document shows.</summary>
    [RelayCommand]
    private void FocusSearch()
    {
        if (ShowDocument && !Palette.IsOpen)
        {
            FocusSearchRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Selects the next finding of the document in front, and the object it belongs to.</summary>
    [RelayCommand]
    private void NextFinding()
    {
        if (ShowDocument && !Palette.IsOpen)
        {
            ActiveDocument?.SelectNextIssue();
        }
    }

    /// <summary>Selects the previous finding of the document in front, and the object it belongs to.</summary>
    [RelayCommand]
    private void PreviousFinding()
    {
        if (ShowDocument && !Palette.IsOpen)
        {
            ActiveDocument?.SelectPreviousIssue();
        }
    }

    /// <summary>Shows the New page.</summary>
    [RelayCommand]
    private void New()
    {
        NewDevice.Reset();
        DcfForm = null;
        InsertForm = null;
        ReplaceForm = null;
        ActiveView = ShellView.Documents;
        IsCreating = true;
    }

    /// <summary>
    /// Shows the New page with the EDS in front as the starting point of its successor. Text that
    /// is typed but not applied is applied first, so the new device holds it.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCreateDcf))]
    private void NewFromDevice()
    {
        if (!CanCreateDcf() || ActiveDocument is not { } source || !source.CommitEditing())
        {
            return;
        }

        source.CloseStructureForm();
        New();
        UseAsNewDeviceSource(source.Document);
    }

    // A file that is open counts as it is on screen, like everywhere else.
    private async Task ChooseNewDeviceSourceAsync()
    {
        if (await _filePicker.PickDeviceDescriptionAsync() is not { } path)
        {
            return;
        }

        string fileName = Path.GetFileName(path);
        try
        {
            if (FindOpen(Path.GetFullPath(path)) is not { } open)
            {
                UseAsNewDeviceSource(await _documents.OpenAsync(path));
            }
            else if (open.CommitEditing())
            {
                UseAsNewDeviceSource(open.Document);
            }
            else
            {
                NewDevice.RefuseSource(l => l.Format("New_SourceBeingEdited", fileName));
            }
        }
        catch (DeviceDocumentException ex)
        {
            string key = $"Status_Error_{ex.Error}", reason = ex.Message;
            NewDevice.RefuseSource(l => l.Format(key, fileName, reason));
        }
    }

    private void UseAsNewDeviceSource(DeviceDocument source)
    {
        string fileName = source.FileName;
        if (source.Format != DeviceDescriptionFormat.Eds)
        {
            NewDevice.RefuseSource(l => l.Format("New_SourceNotEds", fileName));
            return;
        }

        PendingText pending = _documents.GetPendingText(source);
        if (pending.Text is not { } text)
        {
            string key = $"Status_Error_{pending.Error ?? DeviceDocumentError.Unwritable}", reason = pending.Reason ?? string.Empty;
            NewDevice.RefuseSource(l => l.Format(key, fileName, reason));
            return;
        }

        NewDevice.UseSource(DeviceTemplate.FromDataSheet(source, text), fileName, source.DeviceInfo);
    }

    /// <summary>
    /// Shows the page that derives a DCF from the EDS in front. Text that is typed but not applied
    /// is applied first, so the DCF holds it.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCreateDcf))]
    private void CreateDcf()
    {
        if (!CanCreateDcf() || ActiveDocument is not { } source || !source.CommitEditing())
        {
            return;
        }

        source.CloseStructureForm();
        DcfForm = new DcfFormViewModel(
            _localizer,
            source.Document,
            source.IsModified,
            options => CreateConfiguration(source, options),
            () => DcfForm = null);
    }

    private bool CanCreateDcf() => ShowDocument && ActiveDocument is { CanCreateDcf: true };

    private void CreateConfiguration(DocumentViewModel source, DcfOptions options)
    {
        DeviceDocument document = _documents.CreateConfiguration(source.Document, options);
        string sourceName = source.Title;

        Show(document);

        // The signature of the EDS is mostly that of node-ID 1. One that was right there was calculated for this node.
        Dictionary<int, string?> before = SrdoReader.Read(source.Document).ToDictionary(s => s.Number, s => s.StoredSignature?.Raw);
        IReadOnlyList<Srdo> srdos = SrdoReader.Read(document);
        string written = Titles(srdos.Where(s => s.SignatureState == SrdoSignatureState.Matches && s.StoredSignature!.Raw != before[s.Number]));
        string open = Titles(srdos.Where(s => s.Direction != SrdoDirection.Off && s.SignatureState is not (SrdoSignatureState.Matches or SrdoSignatureState.Missing)));
        SetStatus(l => string.Join(' ', new[]
        {
            l.Format("Status_DcfCreated", document.FileName, sourceName),
            written.Length > 0 ? l.Format("Status_SignaturesWritten", written) : string.Empty,
            open.Length > 0 ? l.Format("Status_SignaturesToCheck", open) : string.Empty,
        }.Where(t => t.Length > 0)));

        static string Titles(IEnumerable<Srdo> of) => string.Join(", ", of.Select(s => SrdoViewModel.TitleOf(s.Number)));
    }

    /// <summary>"Convert to XDD…", naming the counterpart of the document in front.</summary>
    public string ConvertText => ShowDocument && ActiveDocument is { } active ? active.ConvertText : _localizer["Action_ConvertNone"];

    /// <summary>
    /// Converts the document in front into the counterpart format, as a new, unsaved document in
    /// its own tab, which shows what could not be carried over. Text that is typed but not applied
    /// is applied first.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanWorkOnDocument))]
    private void ConvertFormat()
    {
        if (!CanWorkOnDocument || ActiveDocument is not { } source || !source.CommitEditing())
        {
            return;
        }

        source.CloseStructureForm();
        if (Converted(source) is not { } result)
        {
            return;
        }

        string sourceName = source.Title;
        ShowConverted(source, result);
        SetStatus(l => l.Format("Status_Converted", result.Document.FileName, sourceName));
    }

    // The document in the counterpart format; null when it cannot be converted, which the status line says then.
    private ConversionResult? Converted(DocumentViewModel source)
    {
        try
        {
            return _documents.Convert(source.Document);
        }
        catch (DeviceDocumentException ex)
        {
            string name = source.Title, reason = ex.Message;
            SetStatus(l => l.Format("Status_ConvertFailed", name, reason));
            return null;
        }
    }

    private static ComparedDocument ComparedAs(DocumentViewModel document)
        => new(document.Document.FileName, document.Document.FilePath, document.Document.Format, document.HasUnsavedChanges);

    // In a tab of its own, in front, with the card of what differs from the source.
    private DocumentViewModel ShowConverted(DocumentViewModel source, ConversionResult result)
    {
        Show(result.Document);
        DocumentViewModel converted = ActiveDocument!;
        converted.Conversion = new ConversionReportViewModel(_localizer, ComparedAs(source), ConversionReport.NameLosses(result.Losses, source.Document, result.Document), loss =>
        {
            // A sub-object that is gone leaves its object to go to.
            if (loss.Index is { } index && !converted.GoTo(index, loss.SubIndex))
            {
                converted.GoTo(index, null);
            }
        });
        ExportConversionReportCommand.NotifyCanExecuteChanged();
        ExportReviewCommand.NotifyCanExecuteChanged();
        CompareWithCommand.NotifyCanExecuteChanged();
        return converted;
    }

    /// <summary>Asks for a file and opens it.</summary>
    [RelayCommand]
    private async Task OpenAsync()
    {
        if (await _filePicker.PickDeviceDescriptionAsync() is { } path)
        {
            await OpenFileAsync(path);
        }
    }

    /// <summary>Asks for the EDS or XDD the configuration in front is checked against, for one whose file is not found by itself.</summary>
    [RelayCommand]
    private async Task ChooseDataSheetAsync()
    {
        if (ActiveDocument is not { DataSheetState.IsVisible: true } document || await _filePicker.PickDeviceDescriptionAsync() is not { } path)
        {
            return;
        }

        if (!DeviceDescriptionFormats.TryFromPath(path, out DeviceDescriptionFormat format) || format != document.DataSheetState.Format)
        {
            string name = Path.GetFileName(path);
            string key = document.DataSheetState.Format == DeviceDescriptionFormat.Xdd ? "Status_NotAnXdd" : "Status_NotAnEds";
            SetStatus(l => l.Format(key, name));
            return;
        }

        // Asking for a check against this file is asking for the check.
        Settings.CheckDataSheet = true;
        document.CheckAgainst(Path.GetFullPath(path));
    }

    /// <summary>Checks the configuration in front against the file that is found by itself again, instead of the one that was chosen.</summary>
    [RelayCommand]
    private void UseNamedDataSheet() => ActiveDocument?.CheckAgainst(null);

    /// <summary>Opens a file from the list of recent files; one that is gone leaves the list.</summary>
    [RelayCommand]
    private async Task OpenRecentAsync(RecentFileViewModel? recent)
    {
        if (recent is null)
        {
            return;
        }

        if (!await OpenFileAsync(recent.FilePath) && !File.Exists(recent.FilePath))
        {
            StoreRecentFiles(RecentFileList.Remove(CurrentRecentFiles(), recent.FilePath));
        }
    }

    /// <summary>
    /// Opens <paramref name="filePath"/> in a new tab, or brings its tab to the front when it is
    /// open already. Also the entry point for drag and drop.
    /// </summary>
    /// <returns><see langword="true"/> when the file is open afterwards.</returns>
    public Task<bool> OpenFileAsync(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        return OpenCoreAsync(filePath, restoring: false);
    }

    // A file whose tab is open already was checked when that was opened: what lies beside it may have
    // changed, and the tab must not contradict the result it was chosen from.
    private async Task<bool> OpenFromFolderAsync(string filePath)
    {
        bool wasOpen = FindOpen(Path.GetFullPath(filePath)) is not null;
        bool opened = await OpenFileAsync(filePath);
        if (opened && wasOpen)
        {
            ActiveDocument?.Validate();
        }

        return opened;
    }

    /// <summary>
    /// Opens the files of the last session again, in their tabs' order, each in the view it had,
    /// and puts the one that was in front in front. A file that is gone or cannot be read is left
    /// out without a message of its own; one status line says how many were. The recent files stay
    /// as they are. Call it once, at start-up.
    /// </summary>
    /// <param name="startupFiles">
    /// The files named on the command line: opened after the session in the order given, so that
    /// the last one is in front. One the session held already is just brought to front; empty
    /// entries are ignored.
    /// </param>
    public Task RestoreSessionAsync(IReadOnlyList<string>? startupFiles = null)
        => _externalOpens = RestoreSessionCoreAsync(startupFiles ?? []);

    /// <summary>
    /// Opens files the user asked for from outside the window: the file manager's "open with", a
    /// double click on an associated file. Batches open one after the other and after the session
    /// restore, each file in the order given, so that the last one asked for ends in front. A file
    /// that fails keeps its message in the status line even when a later one opens.
    /// </summary>
    /// <param name="filePaths">The files; empty entries are ignored.</param>
    public Task OpenFilesAsync(IReadOnlyList<string> filePaths)
    {
        ArgumentNullException.ThrowIfNull(filePaths);

        // Asked for while the session was still coming back: start-up files like those of the
        // command line, which must not hide what the restore has to report.
        bool atStartup = !_startupOver;
        Task previous = _externalOpens;
        return _externalOpens = RunAsync();

        async Task RunAsync()
        {
            await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            await OpenBatchAsync(filePaths, atStartup);
        }
    }

    private async Task OpenBatchAsync(IReadOnlyList<string> filePaths, bool atStartup)
    {
        Func<ILocalizer, string>? failure = null;
        foreach (string filePath in filePaths.Where(path => !string.IsNullOrWhiteSpace(path)))
        {
            bool opened = await OpenFileAsync(filePath);
            failure = opened ? failure : _status;
        }

        // Start-up can be several batches (command line, then what the file manager handed over
        // meanwhile); a failure in one of them outlasts the ones that follow.
        if (atStartup)
        {
            failure = _startupFailure = failure ?? _startupFailure;
        }

        // Last, so that a file that opened afterwards does not replace it. A failure matters more
        // than the files the session left out: it is a file the user asked for.
        if (failure is not null)
        {
            SetStatus(failure);
        }
        else if (atStartup && About.HasCrashReport)
        {
            SetStatus(l => l["Status_CrashReport"]);
        }
        else if (atStartup && _sessionSkipped > 0)
        {
            int skipped = _sessionSkipped;
            SetStatus(l => l.Format("Status_SessionSkipped", skipped));
        }
        else if (atStartup && ActiveDocument?.Document.FilePath is { } inFront)
        {
            SayWhatIsOutOfReach(Path.GetFullPath(inFront));
        }
    }

    private async Task RestoreSessionCoreAsync(IReadOnlyList<string> startupFiles)
    {
        SessionState? session = _settingsStore.Load().Session;
        int skipped = 0;

        if (session is { Documents.Count: > 0 })
        {
            _restoringSession = true;
            try
            {
                DocumentViewModel? lastRestored = null;
                foreach (SessionDocument entry in session.Documents)
                {
                    if (FullPathOrNull(entry.FilePath) is { } stored)
                    {
                        FileGrants.Current?.Reopen(stored);
                    }

                    if (FullPathOrNull(entry.FilePath) is not { } path
                        || !File.Exists(path)
                        || !await OpenCoreAsync(path, restoring: true)
                        || FindOpen(path) is not { } restored)
                    {
                        skipped++;
                        continue;
                    }

                    restored.IsTableView = entry.IsTableView;
                    lastRestored = restored;
                }

                // Only when the front tab is still the one the restore put there: the window is
                // usable meanwhile, and what the user chose in that time wins.
                if (!IsCreating
                    && (ActiveDocument is null || ReferenceEquals(ActiveDocument, lastRestored))
                    && FullPathOrNull(session.ActiveFile) is { } active
                    && FindOpen(active) is { } inFront)
                {
                    Activate(inFront);
                }
            }
            finally
            {
                _restoringSession = false;
            }

            SaveSession();
        }

        _sessionSkipped = skipped;
        try
        {
            await OpenBatchAsync(startupFiles, atStartup: true);
        }
        finally
        {
            _startupOver = true;
        }
    }

    // A session file can be edited by hand; a path the platform rejects is a file that is gone.
    private static string? FullPathOrNull(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>
    /// Stores which files are open, which one is in front and how each is shown, so that the next
    /// start can reopen them. Documents that were never saved are left out. Called whenever that
    /// changes and when the application closes.
    /// </summary>
    public void SaveSession()
    {
        if (_restoringSession || _isDiffRun)
        {
            return;
        }

        SessionDocument[] open =
        [
            .. Documents
                .Where(d => !d.IsNew && !d.IsReview && !d.IsExample && d.Document.FilePath is not null)
                .Select(d => new SessionDocument { FilePath = Path.GetFullPath(d.Document.FilePath!), IsTableView = d.IsTableView }),
        ];
        string? active = ActiveDocument is { IsNew: false, IsReview: false, IsExample: false } front && front.Document.FilePath is { } path
            ? Path.GetFullPath(path)
            : null;
        SessionState? session = open.Length == 0 ? null : new SessionState { Documents = open, ActiveFile = active };

        AppSettings stored = _settingsStore.Load();
        if (!Equals(stored.Session, session))
        {
            _settingsStore.Save(stored with { Session = session });
        }
    }

    private bool ActivateForOpen(DocumentViewModel tab, bool review)
    {
        if (review && !tab.IsReview)
        {
            SetStatus(l => l["Review_Close"]);
            return false;
        }

        Activate(tab);
        return true;
    }

    [RelayCommand]
    private async Task OpenReviewAsync()
    {
        if (await _filePicker.PickDeviceDescriptionAsync() is { } path)
        {
            await OpenCoreAsync(path, restoring: false, review: true);
        }
    }

    private async Task<bool> OpenCoreAsync(string filePath, bool restoring, bool review = false)
    {

        string fullPath = Path.GetFullPath(filePath);
        while (IsBeingWritten(fullPath))
        {
            await _writing!.Value.Done;
        }

        if (FindOpen(fullPath) is { } open)
        {
            return ActivateForOpen(open, review);
        }

        string fileName = Path.GetFileName(filePath);
        SetStatus(l => l.Format("Status_Loading", fileName));
        IsBusy = true;
        FileGrants.Current?.Reopen(fullPath);

        int writesEnded = _writesEnded;
        try
        {
            DeviceDocument document = await _documents.OpenAsync(filePath);

            // A save may have begun, or begun and ended, while the file was read: read it again.
            if (IsBeingWritten(fullPath) || _writesEnded != writesEnded)
            {
                return await OpenCoreAsync(filePath, restoring, review);
            }

            // Another open of the same file may have finished while this one was loading.
            if (FindOpen(fullPath) is { } openMeanwhile)
            {
                return ActivateForOpen(openMeanwhile, review);
            }

            // The file is shown before its findings are known; a large one takes a while to check.
            DocumentViewModel opened = Show(document, checksLater: true, review: review);
            FileGrants.Current?.Remember(fullPath);
            if (!restoring)
            {
                Remember(fullPath);
                SayWhatIsOutOfReach(fullPath);
            }

            await (ViewUpdated?.Invoke() ?? Task.CompletedTask);
            await opened.CheckAsync();
            return true;
        }
        catch (DeviceDocumentException) when (IsBeingWritten(fullPath) || _writesEnded != writesEnded)
        {
            // The read met a file that was being replaced: what it failed on may be gone.
            return await OpenCoreAsync(filePath, restoring, review);
        }
        catch (DeviceDocumentException ex)
        {
            // The documents that are open stay as they are: a failed open must not cost the user
            // what they were looking at. A file of the last session that fails is only counted.
            if (!restoring)
            {
                ReportFailure(ex, fileName);
            }

            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Saves the document in front. A new document is saved for the first time, to a place the user
    /// chooses; an opened EDS or DCF that was changed is saved to its own file, losslessly and with
    /// a <c>.bak</c> of the previous content. See <see cref="SaveAsCommand"/> for another file.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        // Text that is typed but not applied belongs into the file; an invalid one stops the save, with its message.
        if (_isSaving || !ShowDocument || ActiveDocument is not { IsReview: false } active || !active.CommitEditing())
        {
            return;
        }

        await SaveDocumentAsync(active);
    }

    // To its own file, or, for a document without one and for an example, to a place the user chooses.
    private async Task SaveDocumentAsync(DocumentViewModel document)
    {
        _isSaving = true;
        try
        {
            if (document.IsNew || document is { IsExample: true, IsModified: true })
            {
                await SaveToChosenFileAsync(document);
            }
            else if (document is { IsModified: true } && document.Document.FilePath is { } path)
            {
                await SaveOpenedAsync(document, path);
            }
        }
        finally
        {
            _isSaving = false;
        }
    }

    /// <summary>
    /// Saves the document in front to a file the user chooses; the tab belongs to that file
    /// afterwards. In its own format an opened file is written losslessly, and the file it was read
    /// from stays as it is; choosing that very file is a plain save. A name of the counterpart format
    /// saves a conversion, in a tab of its own.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSaveAs))]
    private async Task SaveAsAsync()
    {
        if (_isSaving || ActiveDocument is not { IsReview: false } active || !active.CommitEditing())
        {
            return;
        }

        _isSaving = true;
        try
        {
            await SaveToChosenFileAsync(active);
        }
        finally
        {
            _isSaving = false;
        }
    }

    // A new document's first save and "Save as": the user chooses the file.
    private async Task SaveToChosenFileAsync(DocumentViewModel active, string? suggestedName = null)
    {
        // A new EDS may become either; the dialog offers both alike.
        DeviceDescriptionFormat? format = active.IsNew && active.Document.Format == DeviceDescriptionFormat.Eds ? null : active.Document.Format;
        if (await _filePicker.PickSaveLocationAsync(suggestedName ?? active.Title, format, orCounterpart: true) is not { } path)
        {
            return;
        }

        if (active.Document.FilePath is { } ownPath
            && FilePaths.AreSameFile(ownPath, path))
        {
            await SaveOpenedAsync(active, ownPath);
            return;
        }

        // Said before anything is asked about the file that would be overwritten.
        if (format is { } own && !(DeviceDescriptionFormats.TryFromPath(path, out DeviceDescriptionFormat chosen) && chosen == own))
        {
            DeviceDescriptionFormat counterpart = FormatConversion.CounterpartOf(own);
            if (DeviceDescriptionFormats.TryFromPath(path, out chosen) && chosen == counterpart)
            {
                await SaveConvertedAsync(active, path);
                return;
            }

            SetStatus(l => l.Format("Status_SaveAsFormats", ExtensionOf(own), ExtensionOf(counterpart)));
            return;
        }

        // A new EDS that says something an XDD has no place for is a source like any other. Without
        // such a thing the draft itself becomes the XDD.
        if (format is null && DeviceDescriptionFormats.TryFromPath(path, out DeviceDescriptionFormat first)
            && first == DeviceDescriptionFormat.Xdd && Converted(active) is { Losses.Count: > 0 })
        {
            await SaveConvertedAsync(active, path);
            return;
        }

        await SaveToAsync(active, path);

        static string ExtensionOf(DeviceDescriptionFormat format) => "." + format.ToString().ToLowerInvariant();
    }

    // The source stays as it is, in its tab and with changes that are not saved: the converted document
    // is another one, without its history. What it does not carry is said before anything is written.
    private async Task SaveConvertedAsync(DocumentViewModel source, string path)
    {
        if (IsTargetInUse(OtherTabsOf(Path.GetFullPath(path), source)) || Converted(source) is not { } result)
        {
            return;
        }

        if (result.Losses.Count > 0)
        {
            var report = new ConversionReportViewModel(
                _localizer, ComparedAs(source), ConversionReport.NameLosses(result.Losses, source.Document, result.Document), _ => { });
            if (!await _confirmation.ConfirmConversionAsync(
                source.Title, result.Document.Format.ToString().ToUpperInvariant(), [.. report.Entries.Select(e => e.ToString())]))
            {
                return;
            }
        }

        await SaveToAsync(ShowConverted(source, result), path);
    }

    // Another tab shows the file that is about to be overwritten. With changes of its own, applied or
    // only typed, it stops the save; without them it is kept as it is until the file is written.
    private bool IsTargetInUse(IEnumerable<DocumentViewModel> targets)
    {
        DocumentViewModel[] open = [.. targets];
        if (open.FirstOrDefault(d => d.IsReview) is { } reviewed)
        {
            SetStatus(l => l.Format("Review_Protected", reviewed.Title));
            return true;
        }

        if (open.FirstOrDefault(d => d.HasUnsavedChanges || d.HasTypedText) is { } unsaved)
        {
            SetStatus(l => l.Format("Status_SaveAsTargetUnsaved", unsaved.Title));
            return true;
        }

        return false;
    }

    private async Task SaveToAsync(DocumentViewModel active, string path)
    {
        string fullPath = Path.GetFullPath(path);
        DocumentViewModel[] targets = [.. OtherTabsOf(fullPath, active)];
        if (IsTargetInUse(targets))
        {
            return;
        }

        var written = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _writing = (fullPath, written.Task);
        foreach (DocumentViewModel target in targets)
        {
            target.SetLocked(true);
        }

        // The text written is the model as it is now; edits made while the file is written are not in it.
        EditPoint point = active.History.Snapshot();
        try
        {
            DeviceDocument saved = await _documents.SaveAsync(active.Document, path);

            // A tab that showed the overwritten file shows content that is gone; this one replaces it.
            foreach (DocumentViewModel replaced in OtherTabsOf(fullPath, active).ToArray())
            {
                if (ReferenceEquals(replaced, ActiveDocument) && Documents.Contains(active))
                {
                    // It came to the front while the file was written; the saved document takes
                    // over, behind the New page if that is showing.
                    bool creating = IsCreating;
                    ActiveDocument = active;
                    IsCreating = creating;
                }

                Remove(replaced);
            }

            active.Saved(saved, point);
            OnPropertyChanged(nameof(IsDocumentNew));
            RaiseEditStateChanged();
            Remember(fullPath);
            FileGrants.Current?.Remember(fullPath);
            SetStatus(l => l.Format("Status_Saved", saved.FileName));
            SaveSession();
        }
        catch (DeviceDocumentException ex)
        {
            active.SaveFailed();
            ReportFailure(ex, Path.GetFileName(path));
        }
        catch (InvalidOperationException ex)
        {
            active.SaveFailed();
            ReportNoText(ex, path);
        }
        finally
        {
            foreach (DocumentViewModel target in targets.Where(Documents.Contains))
            {
                target.SetLocked(false);
            }

            _writing = null;
            _writesEnded++;
            written.SetResult();
            RaiseEditStateChanged();
        }
    }

    private IEnumerable<DocumentViewModel> OtherTabsOf(string fullPath, DocumentViewModel active)
        => Documents.Where(d => !ReferenceEquals(d, active) && IsAt(d, fullPath));

    private async Task SaveOpenedAsync(DocumentViewModel active, string path)
    {
        // The text is made from the model synchronously, before the first await of the save; the user may edit while it is written.
        EditPoint point = active.History.Snapshot();
        try
        {
            DeviceDocument saved = await _documents.SaveAsync(active.Document, path);
            active.Saved(saved, point);
            RaiseEditStateChanged();

            // The file was replaced by a new one.
            FileGrants.Current?.Remember(path);
            SetStatus(l => l.Format("Status_Saved", saved.FileName));
        }
        catch (DeviceDocumentException ex)
        {
            active.SaveFailed();
            ReportFailure(ex, Path.GetFileName(path));

            // Both versions are worth keeping: the file stays as the other program left it, and this
            // document, with its changes, can go to a file of its own.
            if (ex.Error == DeviceDocumentError.ChangedOnDisk
                && await _confirmation.OfferSaveAsAfterConflictAsync(Path.GetFileName(path))
                && Documents.Contains(active))
            {
                string otherName = $"{Path.GetFileNameWithoutExtension(path)}-2{Path.GetExtension(path)}";
                await SaveToChosenFileAsync(active, otherName);
            }
        }
        catch (InvalidOperationException ex)
        {
            active.SaveFailed();
            ReportNoText(ex, path);
        }
    }

    // The document carries no text to update (a file that could not be read back after it was created).
    private void ReportNoText(InvalidOperationException exception, string path)
        => ReportFailure(new DeviceDocumentException(DeviceDocumentError.Unwritable, exception.Message, exception), Path.GetFileName(path));

    /// <summary>
    /// Takes back the last change of the document in front, or, while a text box has the keyboard
    /// focus, that text box's last change.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (TextEditorUndoRedo?.Invoke(false) != true)
        {
            UndoInFront();
        }
    }

    // The history of a document that does not show is left alone; the comparison takes back what
    // was taken over in it.
    private void UndoInFront()
    {
        if (IsShowingCompare)
        {
            Compare.Undo();
        }
        else if (ShowDocument)
        {
            ActiveDocument?.Undo();
        }
    }

    private void RedoInFront()
    {
        if (IsShowingCompare)
        {
            Compare.Redo();
        }
        else if (ShowDocument)
        {
            ActiveDocument?.Redo();
        }
    }

    /// <summary>Makes the last change that was taken back again; see <see cref="UndoCommand"/>.</summary>
    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        if (TextEditorUndoRedo?.Invoke(true) != true)
        {
            RedoInFront();
        }
    }

    /// <summary>
    /// Opens the text box of the selected object's default value (its name where there is none), or
    /// for several selected objects the form for their names; F2.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    private void EditSelected()
    {
        if (CanEditSelected() && !Palette.IsOpen)
        {
            DocumentViewModel document = ActiveDocument!;
            if (document.HasMultiSelection)
            {
                document.Run(StructureAction.Rename);
            }
            else
            {
                document.BeginEditSelected();
            }
        }
    }

    private bool CanEditSelected() => ShowDocument && (!ActiveDocument!.HasMultiSelection || Allowed(StructureAction.Rename));

    /// <summary>Opens the form for a new object of the document in front.</summary>
    [RelayCommand(CanExecute = nameof(CanAddObject))]
    private void AddObject() => ActiveDocument?.BeginAddObject();

    /// <summary>Opens the form for a sub-object of the selected ARRAY or RECORD.</summary>
    [RelayCommand(CanExecute = nameof(CanAddSubObject))]
    private void AddSubObject() => ActiveDocument?.Run(StructureAction.AddSubObject);

    /// <summary>Opens the form that copies the selected object to another index; a sub-object is copied at once.</summary>
    [RelayCommand(CanExecute = nameof(CanDuplicateObject))]
    private void DuplicateObject() => ActiveDocument?.Run(StructureAction.Duplicate);

    /// <summary>Opens the form that moves the selected object or sub-object.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveEntry))]
    private void MoveEntry() => ActiveDocument?.Run(StructureAction.Move);

    /// <summary>Removes the selected object or sub-object; it can be taken back with Undo.</summary>
    [RelayCommand(CanExecute = nameof(CanRemoveEntry))]
    private void RemoveEntry() => ActiveDocument?.Run(StructureAction.Remove);

    /// <summary>Writes the selected compact object as single sub-objects; it can be taken back with Undo.</summary>
    [RelayCommand(CanExecute = nameof(CanExpandObject))]
    private void ExpandObject() => ActiveDocument?.Run(StructureAction.Expand);

    private bool CanExpandObject() => Allowed(StructureAction.Expand);

    private bool CanAddObject() => ShowDocument && ActiveDocument is { CanAddObject: true };

    private bool CanAddSubObject() => Allowed(StructureAction.AddSubObject);

    private bool CanDuplicateObject() => Allowed(StructureAction.Duplicate);

    private bool CanMoveEntry() => Allowed(StructureAction.Move);

    private bool CanRemoveEntry() => Allowed(StructureAction.Remove);

    private bool Allowed(StructureAction action)
        => ShowDocument && ActiveDocument is { } document && document.Allows(document.SelectedEntry, action);

    private void RaiseStructureStateChanged()
    {
        AddObjectCommand.NotifyCanExecuteChanged();
        InsertObjectsCommand.NotifyCanExecuteChanged();
        SaveObjectGroupCommand.NotifyCanExecuteChanged();
        CopyObjectsCommand.NotifyCanExecuteChanged();
        PasteObjectsCommand.NotifyCanExecuteChanged();
        ReplaceCommand.NotifyCanExecuteChanged();
        AddSubObjectCommand.NotifyCanExecuteChanged();
        DuplicateObjectCommand.NotifyCanExecuteChanged();
        MoveEntryCommand.NotifyCanExecuteChanged();
        RemoveEntryCommand.NotifyCanExecuteChanged();
        ExpandObjectCommand.NotifyCanExecuteChanged();
        EditSelectedCommand.NotifyCanExecuteChanged();
    }

    // A text box with the focus takes undo and redo itself, whatever the document's history holds.
    private bool CanUndo() => IsTextEditorFocused || CanUndoInFront();

    private bool CanRedo() => IsTextEditorFocused || CanRedoInFront();

    private bool CanUndoInFront() => IsShowingCompare ? Compare.CanUndo : ShowDocument && ActiveDocument is { CanUndo: true };

    private bool CanRedoInFront() => IsShowingCompare ? Compare.CanRedo : ShowDocument && ActiveDocument is { CanRedo: true };

    // What depends on the document in front and on whether it has changes: the save and undo commands, their texts, the window title.
    private void RaiseEditStateChanged()
    {
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(CanSaveAs));
        OnPropertyChanged(nameof(CanWorkOnDocument));
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(ShowUndoRedo));
        OnPropertyChanged(nameof(UndoText));
        OnPropertyChanged(nameof(RedoText));
        SaveCommand.NotifyCanExecuteChanged();
        SaveAsCommand.NotifyCanExecuteChanged();
        CreateDcfCommand.NotifyCanExecuteChanged();
        MigrateDcfCommand.NotifyCanExecuteChanged();
        NewFromDeviceCommand.NotifyCanExecuteChanged();
        ConvertFormatCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ConvertText));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        ValidateCommand.NotifyCanExecuteChanged();
        ExportReportCommand.NotifyCanExecuteChanged();
        ExportPdoTableCommand.NotifyCanExecuteChanged();
        ExportDbcCommand.NotifyCanExecuteChanged();
        CompareDbcCommand.NotifyCanExecuteChanged();
        ExportSafetyReportCommand.NotifyCanExecuteChanged();
        ExportConversionReportCommand.NotifyCanExecuteChanged();
        ExportReviewCommand.NotifyCanExecuteChanged();
        CompareWithCommand.NotifyCanExecuteChanged();
        ExportDictionaryCommand.NotifyCanExecuteChanged();
        RaiseStructureStateChanged();
    }

    /// <summary>
    /// Asks, for each document with changes that are not saved (new, or changed since it was
    /// opened or saved), whether it may be lost. The window calls this before it closes.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when the window may close; <see langword="false"/> as soon as the user keeps a document,
    /// and while an earlier call is still asking or saving.
    /// </returns>
    public async Task<bool> ConfirmCloseWindowAsync()
    {
        if (_isClosingWindow)
        {
            return false;
        }

        _isClosingWindow = true;
        (DocumentViewModel? inFront, DcfFormViewModel? dcfForm, InsertObjectsViewModel? insertForm, ReplaceViewModel? replaceForm) = (ActiveDocument, DcfForm, InsertForm, ReplaceForm);
        try
        {
            // While a document is saved the window can be used: one that was looked at before can be changed, and
            // another one opened. The last pass over all of them asks nothing, so that nothing can come in between.
            Dictionary<DocumentViewModel, (EditPoint At, int Saves)> givenUp = [];
            int saves = 0;
            while (NextToAskAbout() is var (document, isPending))
            {
                // The document the question is about is in front, so that the user sees what they are asked about.
                Activate(document);
                switch (await AskAndSaveAsync(document, canSave: !isPending))
                {
                    case UnsavedAnswer.Discard:
                        givenUp[document] = (document.History.Snapshot(), saves);
                        break;
                    case UnsavedAnswer.Save:
                        saves++;
                        break;
                    default:
                        // The page that covered the document made way for the question only.
                        if (ReferenceEquals(ActiveDocument, inFront))
                        {
                            (DcfForm, InsertForm, ReplaceForm) = (dcfForm, insertForm, replaceForm);
                        }

                        return false;
                }
            }

            return true;

            (DocumentViewModel Document, bool IsPending)? NextToAskAbout()
            {
                foreach (DocumentViewModel document in Documents.ToArray())
                {
                    // Typed text that is valid becomes a change; one that is invalid, or in an open form, would be lost as well.
                    bool pending = !document.CommitBeforeClosing();
                    if (!pending && !document.HasUnsavedChanges)
                    {
                        continue;
                    }

                    // Given up is what the document said then. Invalid text is no point in the history: it may be
                    // another one once the window could be used again.
                    if (givenUp.TryGetValue(document, out (EditPoint At, int Saves) answer)
                        && answer.At == document.History.Snapshot() && (!pending || answer.Saves == saves))
                    {
                        continue;
                    }

                    return (document, pending);
                }

                return null;
            }
        }
        finally
        {
            _isClosingWindow = false;
        }
    }

    /// <summary>
    /// Writes the findings of the document in front as a report, in the format the chosen file's
    /// extension names (<c>.html</c>, <c>.md</c>, <c>.pdf</c>, <c>.sarif</c>, <c>.json</c>). All findings are
    /// exported, not only those the problems panel's filter shows. Text that is typed but not applied is applied
    /// first, and one that is invalid stops the export. The device description itself
    /// is never the target, and a failure is reported in the status line, not thrown.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanWorkOnDocument))]
    private async Task ExportReportAsync()
    {
        if (ActiveDocument is not { } active || !active.CommitEditing()
            || await _filePicker.PickReportLocationAsync(Path.GetFileNameWithoutExtension(active.Title) + "-report", ReportFormats.All) is not { } path)
        {
            return;
        }

        await WriteReportAsync(
            path,
            ReportFormats.All,
            "Status_ReportFormatUnknown",
            () =>
            {
                active.Validate();
                return active.CreateReport(_about.Version, _time.GetUtcNow());
            },
            ReportFormats.Render,
            ReportFormats.Document,
            r => r.Findings.Count);
    }

    /// <summary>
    /// Writes the PDO mapping of the document in front as tables for a documentation, in HTML,
    /// Markdown or PDF as the chosen file's extension says.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanWorkOnDocument))]
    private async Task ExportPdoTableAsync()
    {
        if (ActiveDocument is not { } active || !active.CommitEditing())
        {
            return;
        }

        // Made before the dialog opens: what is written is what the user saw.
        PdoReport report = new(active.Document, active.HasUnsavedChanges, ValidationReport.DefaultToolName, _about.Version, _time.GetUtcNow());
        if (await _filePicker.PickReportLocationAsync(Path.GetFileNameWithoutExtension(active.Title) + "-pdo-mapping", PdoReportFormats.All) is { } path)
        {
            await WriteReportAsync(
                path,
                PdoReportFormats.All,
                "Status_CompareReportFormatUnknown",
                () => report,
                PdoReportFormats.Render,
                PdoReportFormats.Document,
                r => r.Pdos.Count);
        }
    }

    /// <summary>
    /// Writes the safety-relevant parameters of the document in front for a documentation, in HTML,
    /// Markdown or PDF as the chosen file's extension says.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExportSafetyReport))]
    private async Task ExportSafetyReportAsync()
    {
        if (ActiveDocument is not { } active || !active.CommitEditing())
        {
            return;
        }

        // Made before the dialog opens: what is written is what the user saw.
        SrdoReport report = new(active.Document, active.HasUnsavedChanges, ValidationReport.DefaultToolName, _about.Version, _time.GetUtcNow());
        if (await _filePicker.PickReportLocationAsync(Path.GetFileNameWithoutExtension(active.Title) + "-safety", SrdoReportFormats.All) is { } path)
        {
            await WriteReportAsync(
                path,
                SrdoReportFormats.All,
                "Status_CompareReportFormatUnknown",
                () => report,
                SrdoReportFormats.Render,
                SrdoReportFormats.Document,
                r => r.Srdos.Count);
        }
    }

    /// <summary>
    /// Writes what the conversion that made the document in front did not carry as the source had it,
    /// in HTML, Markdown or PDF as the chosen file's extension says.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExportConversionReport))]
    private async Task ExportConversionReportAsync()
    {
        DocumentViewModel active = ActiveDocument!;
        ComparedDocument target = new(active.Document.FileName, active.Document.FilePath, active.Document.Format, active.HasUnsavedChanges);
        ConversionReport report = active.Conversion!.CreateReport(target, _about.Version, _time.GetUtcNow());
        if (await _filePicker.PickReportLocationAsync(Path.GetFileNameWithoutExtension(active.Title) + "-conversion", ConversionReportFormats.All) is { } path)
        {
            await WriteReportAsync(
                path,
                ConversionReportFormats.All,
                "Status_CompareReportFormatUnknown",
                () => report,
                ConversionReportFormats.Render,
                ConversionReportFormats.Document,
                r => r.Losses.Count);
        }
    }

    private bool CanExportConversionReport() => CanWorkOnDocument && ActiveDocument!.Conversion is not null;

    private bool CanExportSafetyReport() => CanWorkOnDocument && ActiveDocument!.HasSrdos;

    /// <summary>
    /// Writes the object dictionary of the document in front for a documentation, in HTML, Markdown,
    /// PDF or CSV as the chosen file's extension says. All objects are in it, whatever the search and
    /// the filter show.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanWorkOnDocument))]
    private async Task ExportDictionaryAsync()
    {
        if (ActiveDocument is not { } active || !active.CommitEditing())
        {
            return;
        }

        // Made before the dialog opens, like the PDO table.
        DictionaryReport report = new(active.Document, active.HasUnsavedChanges, ValidationReport.DefaultToolName, _about.Version, _time.GetUtcNow());
        if (await _filePicker.PickReportLocationAsync(Path.GetFileNameWithoutExtension(active.Title) + "-object-dictionary", DictionaryReportFormats.All) is { } path)
        {
            await WriteReportAsync(
                path,
                DictionaryReportFormats.All,
                "Status_DictionaryFormatUnknown",
                () => report,
                DictionaryReportFormats.Render,
                DictionaryReportFormats.Document,
                r => r.ObjectCount);
        }
    }

    // Writes a report to the file the user chose: never over an open document or one of the device
    // files the report is about, only in a format the extension names, and a failure is reported in
    // the status line, not thrown. The report is rendered after the checks, so that nothing is built for a refused target.
    private async Task WriteReportAsync<TReport>(
        string path,
        IReadOnlyList<ReportFormat> formats,
        string unknownFormatKey,
        Func<TReport> create,
        Func<TReport, ReportFormat, string> render,
        Func<TReport, ReportDocument> document,
        Func<TReport, int> count,
        Func<string, bool>? isScannedFile = null)
        => await WriteExportAsync(
            path,
            formats,
            unknownFormatKey,
            async (fullPath, format) =>
            {
                TReport report = create();
                int findings = count(report);
                if (format == ReportFormat.Pdf)
                {
                    await ReportFile.WriteBytesAsync(fullPath, _pdf.Write(document(report)));
                }
                else
                {
                    await ReportFile.WriteAsync(fullPath, render(report, format));
                }

                return l => l.Format("Status_ReportExported", Path.GetFileName(path), findings);
            },
            isScannedFile);

    // The same for a file of any kind: write puts it there and gives the text of the status line.
    private async Task WriteExportAsync(
        string path,
        IReadOnlyList<ReportFormat> formats,
        string unknownFormatKey,
        Func<string, ReportFormat, Task<Func<ILocalizer, string>>> write,
        Func<string, bool>? isScannedFile = null)
    {
        string fileName = Path.GetFileName(path);
        try
        {
            string fullPath = Path.GetFullPath(path);

            // A report is a new file; whatever is open as a device description stays untouched.
            if (Documents.Any(d => d.Document.FilePath is { } open && FilePaths.AreSameFile(open, fullPath)))
            {
                SetStatus(l => l.Format("Status_ReportIsDocument", fileName));
                return;
            }

            if (isScannedFile?.Invoke(fullPath) == true)
            {
                SetStatus(l => l.Format("Status_ReportIsScannedFile", fileName));
                return;
            }

            if (!ReportFormats.TryFromPath(fullPath, out ReportFormat format) || !formats.Contains(format))
            {
                SetStatus(l => l.Format(unknownFormatKey, fileName));
                return;
            }

            SetStatus(await write(fullPath, format));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // The target cannot be written (read-only, no such folder, invalid name): say so, keep going.
            string reason = ex.Message;
            SetStatus(l => l.Format("Status_ReportFailed", fileName, reason));
        }
    }

    /// <summary>
    /// Asks for a folder and validates every device description in it, with the options a document
    /// tab uses. The result is the folder summary page; no file is opened as a tab. Asking again
    /// replaces the summary. The command ends when the run has.
    /// </summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ValidateFolderAsync()
    {
        if (await _filePicker.PickFolderAsync() is { } path)
        {
            await ValidateFolderAsync(path);
        }
    }

    /// <summary>
    /// Validates the device descriptions in <paramref name="folderPath"/> and shows the summary. A
    /// summary that is still running is cancelled and replaced.
    /// </summary>
    /// <param name="folderPath">The folder.</param>
    /// <returns>A task that ends when the run has ended: completed, cancelled or failed.</returns>
    public Task ValidateFolderAsync(string folderPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

        FileGrants.Current?.Remember(folderPath);
        FolderSummary?.Cancel();
        FolderSummaryViewModel? created = null;
        created = new FolderSummaryViewModel(
            folderPath,
            _documents,
            _localizer,
            () => Settings.ValidationOptions,
            _about.Version,
            _time,
            OpenFromFolderAsync,
            status =>
            {
                // A summary that was replaced meanwhile must not speak any more.
                if (ReferenceEquals(FolderSummary, created))
                {
                    SetStatus(status);
                }
            },
            _rulesLoader);
        created.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FolderSummaryViewModel.CanExport))
            {
                ExportFolderReportCommand.NotifyCanExecuteChanged();
            }
            else if (e.PropertyName == nameof(FolderSummaryViewModel.HasNetworks))
            {
                ExportNetworkDbcCommand.NotifyCanExecuteChanged();
            }
            else if (e.PropertyName is nameof(FolderSummaryViewModel.State) or nameof(FolderSummaryViewModel.Totals))
            {
                RaiseFolderMarkChanged();
            }
        };

        // The New page in progress stays as it is, behind the documents view.
        FolderSummary = created;
        ActiveView = ShellView.Folder;
        return created.RunAsync();
    }

    /// <summary>
    /// Brings <paramref name="view"/> in front: what the rail's buttons, Ctrl/⌘ 1 to 4 and the
    /// palette do. Nothing is lost by it — the tabs, the tab in front, the New page in progress,
    /// the folder summary and the sides of the comparison stay as they are.
    /// </summary>
    /// <param name="view">The view to show.</param>
    [RelayCommand]
    private void SwitchView(ShellView view) => ActiveView = view;

    /// <summary>
    /// Writes the folder summary as one report file, in the format the chosen file's extension names,
    /// with every file the run reached, whatever the page's filter shows. The target must be neither
    /// an open document nor one of the device descriptions of the folder.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExportFolderReport))]
    private async Task ExportFolderReportAsync()
    {
        if (FolderSummary is not { } summary
            || await _filePicker.PickReportLocationAsync(summary.FolderName + "-report", ReportFormats.All) is not { } path)
        {
            return;
        }

        await WriteReportAsync(
            path,
            ReportFormats.All,
            "Status_ReportFormatUnknown",
            () => summary.CreateReport(_about.Version, _time.GetUtcNow()),
            FolderReportFormats.Render,
            FolderReportFormats.Document,
            r => r.Totals.Errors + r.Totals.Warnings,
            summary.IsScannedFile);
    }

    private bool CanExportFolderReport() => FolderSummary is { CanExport: true };

    /// <summary>Runs the CiA 306 / CiA 311 model validation on the document in front.</summary>
    [RelayCommand(CanExecute = nameof(CanWorkOnDocument))]
    private void Validate() => ActiveDocument?.Validate();

    /// <summary>
    /// Closes <paramref name="document"/>, or what is in front when none is given: in the folder
    /// view the folder summary (which stays in front and shows its empty state), in the comparison
    /// its two sides, in the migration its files, in the documents view the New page or the document in front. A document that was never saved, or was changed
    /// since it was opened or saved, is closed only after the user agreed to lose that.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCloseDocument))]
    private async Task CloseDocumentAsync(DocumentViewModel? document)
    {
        if (document is null && IsShowingFolder)
        {
            CloseFolderSummary();
            return;
        }

        if (document is null && IsShowingCompare)
        {
            Compare.Clear();
            return;
        }

        if (document is null && IsShowingMigration)
        {
            Migration.Clear();
            return;
        }

        if (document is null && IsPageOpen)
        {
            IsCreating = false;
            DcfForm = null;
            InsertForm = null;
            ReplaceForm = null;
            return;
        }

        document ??= ActiveDocument;
        if (document is null || !Documents.Contains(document))
        {
            return;
        }

        // Typed text that is valid becomes a change; one that is invalid, or in an open form, would be lost as well.
        bool pending = !document.CommitBeforeClosing();
        if ((pending || document.HasUnsavedChanges) && await AskAndSaveAsync(document, canSave: !pending) == UnsavedAnswer.KeepOpen)
        {
            return;
        }

        Remove(document);
    }

    // Asks what is to become of the changes, and saves them. A save that fails, or that the user breaks off,
    // keeps the document open; the status line says why.
    private async Task<UnsavedAnswer> AskAndSaveAsync(DocumentViewModel document, bool canSave)
    {
        UnsavedAnswer answer = await _confirmation.ConfirmCloseUnsavedAsync(document.Title, canSave && !_isSaving);
        if (answer != UnsavedAnswer.Save)
        {
            return answer;
        }

        if (_isSaving)
        {
            return UnsavedAnswer.KeepOpen;
        }

        await SaveDocumentAsync(document);
        return document.HasUnsavedChanges || document.HasTypedText ? UnsavedAnswer.KeepOpen : UnsavedAnswer.Save;
    }

    // Closing the page ends the summary: a run that is still going is stopped, the results are gone.
    private void CloseFolderSummary()
    {
        if (FolderSummary is not { } closed)
        {
            return;
        }

        bool wasRunning = closed.IsRunning;
        closed.Cancel();
        FolderSummary = null;
        if (wasRunning)
        {
            // The summary is gone and no longer speaks; without this the status line would
            // go on saying that the folder is being validated.
            string name = closed.FolderName;
            int done = closed.Done;
            int total = closed.Total;
            SetStatus(l => l.Format("Status_FolderCancelled", name, done, total));
        }
    }

    private void Remove(DocumentViewModel document)
    {
        int index = Documents.IndexOf(document);
        bool wasActive = ReferenceEquals(document, ActiveDocument);
        Documents.RemoveAt(index);
        document.Pdos?.CloseSimulator();

        if (Documents.Count == 0)
        {
            ActiveDocument = null;
            SetStatus(l => l["Status_Ready"]);
        }
        else if (wasActive || ActiveDocument is null)
        {
            // The neighbour takes its place: the tab to the right, or the last one.
            Activate(Documents[Math.Min(index, Documents.Count - 1)]);
        }
    }

    // A document given as the parameter (the tab's close button) can always be closed; without
    // one the command needs what is in front: a folder summary in the folder view, a side in the
    // comparison, the New page or a document in the documents view.
    private bool CanCloseDocument(DocumentViewModel? document)
        => document is not null || ActiveView switch
        {
            ShellView.Folder => FolderSummary is not null,
            ShellView.Compare => Compare.HasAnySide,
            ShellView.Migration => Migration.HasAnySide,
            _ => IsPageOpen || HasDocument,
        };

    private DocumentViewModel? FindOpen(string fullPath)
        => Documents.FirstOrDefault(d => IsAt(d, fullPath));

    // By the file, not the spelling of its path: a link to an open file is that file.
    private static bool IsAt(DocumentViewModel document, string fullPath)
        => document.Document.FilePath is { } path && FilePaths.AreSameFile(path, fullPath);

    private bool IsBeingWritten(string fullPath)
        => _writing is { } writing && FilePaths.AreSameFile(writing.Path, fullPath);

    partial void OnActiveViewChanged(ShellView value)
    {
        RaiseEditStateChanged();
        OnCompareViewChanged();
        OnMigrationViewChanged();
    }

    partial void OnIsCreatingChanged(bool value) => RaiseEditStateChanged();

    partial void OnDcfFormChanged(DcfFormViewModel? value) => RaiseEditStateChanged();

    partial void OnActiveDocumentChanged(DocumentViewModel? value)
    {
        RaiseEditStateChanged();
        SaveSession();

        // The page was about the document that was in front.
        DcfForm = null;
        InsertForm = null;
        ReplaceForm = null;
        if (value is null)
        {
            return;
        }

        // A document that comes to the front shows in the documents view and leaves the New page;
        // the folder summary stays as it is. The status line describes what is in front.
        if (!_restoringSession)
        {
            // The session comes back while the window is already usable; the page and the view the
            // user chose meanwhile stay in front.
            IsCreating = false;
            ActiveView = ShellView.Documents;
        }

        SetStatus(l => l.Format("Status_Loaded", value.Title, value.ObjectCount));
    }

    private void CreateFromTemplate(DeviceTemplateViewModel template, NewDeviceOptions options)
    {
        DeviceDocument document = _documents.CreateFromTemplate(template.Template, options);

        Show(document);
        string? source = template.FileName;
        SetStatus(l => l.Format("Status_Created", document.FileName, source ?? l[$"Template_{template.Template.Id}_Title"]));
    }

    private DocumentViewModel Show(DeviceDocument document, bool checksLater = false, bool review = false)
    {
        var opened = new DocumentViewModel(document, _documents, _localizer, _clipboard, Settings.ValidationOptions, _rulesLoader, checksLater)
        {
            IsReview = review,
            ValidationSettings = Settings,
            SimulatorTools = new PdoSimulatorTools(Documents, _documents, _filePicker),
        };
        if (review)
        {
            opened.SetLocked(true);
        }

        opened.RevealRequested += (_, entry) => RevealRequested?.Invoke(this, entry);
        opened.Reported += (_, report) => SetStatus(report);
        opened.SourceRevealRequested += (sender, line) => SourceRevealRequested?.Invoke(sender, line);
        opened.PropertyChanged += (sender, e) =>
        {
            if (e.PropertyName == nameof(DocumentViewModel.IsTableView))
            {
                SaveSession();
            }
            else if (ReferenceEquals(sender, ActiveDocument) && e.PropertyName is nameof(DocumentViewModel.SelectedNode) or nameof(DocumentViewModel.SelectedRows))
            {
                RaiseStructureStateChanged();
            }
            else if (ReferenceEquals(sender, ActiveDocument)
                && e.PropertyName is nameof(DocumentViewModel.IsModified) or nameof(DocumentViewModel.IsEditingValue) or nameof(DocumentViewModel.CanUndo) or nameof(DocumentViewModel.CanRedo) or nameof(DocumentViewModel.IsNew))
            {
                RaiseEditStateChanged();
            }
        };
        Documents.Add(opened);
        Activate(opened);
        return opened;
    }

    private void Activate(DocumentViewModel document)
    {
        if (ReferenceEquals(ActiveDocument, document))
        {
            // Already in front, but possibly behind the New page.
            OnActiveDocumentChanged(document);
        }
        else
        {
            ActiveDocument = document;
        }
    }

    private void ReportFailure(DeviceDocumentException exception, string fileName)
    {
        string reason = exception.Message;
        string key = $"Status_Error_{exception.Error}";
        SetStatus(l => l.Format(key, fileName, reason));
    }

    // The folder of an example is temporary: its files would be gone at the next start.
    private void Remember(string fullPath)
    {
        if (!ExampleProject.IsExample(fullPath))
        {
            StoreRecentFiles(RecentFileList.Add(CurrentRecentFiles(), fullPath));
        }
    }

    private IReadOnlyList<string> CurrentRecentFiles() => [.. RecentFiles.Select(r => r.FilePath)];

    private void StoreRecentFiles(IReadOnlyList<string> files)
    {
        // Language and theme belong to SettingsViewModel; read what is stored and change only this.
        if (!_isDiffRun)
        {
            _settingsStore.Save(_settingsStore.Load() with { RecentFiles = files });
        }

        ShowRecentFiles(files);
    }

    private void ShowRecentFiles(IReadOnlyList<string> files)
    {
        RecentFiles.Clear();
        foreach (string file in files)
        {
            RecentFiles.Add(new RecentFileViewModel(file));
        }

        HasRecentFiles = RecentFiles.Count > 0;
    }

    private void SetStatus(Func<ILocalizer, string> status)
    {
        _status = status;
        StatusText = status(_localizer);
    }

    private void Relocalize()
    {
        foreach (DocumentViewModel document in Documents)
        {
            document.Relocalize();
        }

        FolderSummary?.Relocalize();
        Compare.Relocalize();
        Migration.Relocalize();
        DcfForm?.Relocalize();
        InsertForm?.Relocalize();
        ReplaceForm?.Relocalize();
        StatusText = _status(_localizer);
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(UndoText));
        OnPropertyChanged(nameof(RedoText));
        OnPropertyChanged(nameof(ConvertText));
        OnPropertyChanged(nameof(DocumentsRailTooltip));
        OnPropertyChanged(nameof(FolderRailTooltip));
        OnPropertyChanged(nameof(CompareRailTooltip));
        OnPropertyChanged(nameof(MigrationRailTooltip));
    }

    partial void OnFolderSummaryChanged(FolderSummaryViewModel? value)
    {
        OnPropertyChanged(nameof(ShowFolderPage));
        OnPropertyChanged(nameof(ShowFolderEmpty));
        RaiseFolderMarkChanged();
    }

    private void RaiseFolderMarkChanged()
    {
        OnPropertyChanged(nameof(FolderMark));
        OnPropertyChanged(nameof(ShowFolderActivityMark));
        OnPropertyChanged(nameof(ShowFolderErrorMark));
        OnPropertyChanged(nameof(FolderRailTooltip));
    }
}

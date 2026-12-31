using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Examples;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// One open device description: its object tree, the selection, the search and the validation
/// result. Each document tab has one, so switching tabs loses none of them.
/// </summary>
public sealed partial class DocumentViewModel : ObservableObject
{
    private readonly IDeviceDocumentService _documents;
    private readonly ILocalizer _localizer;

    // Built once: the tree and the table show the same entries, so a selection made in one is the
    // selection in the other.
    // Changed in place when objects are added or removed; the filter holds the list of entries.
    private readonly List<ObjectEntryViewModel> _objects = [];
    private readonly List<ObjectEntryViewModel> _entries = [];
    private readonly IClipboardService _clipboard;
    private readonly Dictionary<(ushort Index, byte? SubIndex), ObjectEntryViewModel> _byAddress = [];

    // Guards against the two directions of the source link calling each other.
    private bool _applyingToSource;
    private bool _navigatingFromSource;
    private bool _refreshing;

    // The editors of [FileInfo], [DeviceInfo] and [DeviceComissioning]; the cards that show them are built from these.
    private readonly CardFields _cardFields;

    // Set while the problems panel gets new rows: the list drops its selection then, which is not a choice.
    private bool _rebuildingProblems;

    // The text of the file, its map and the raw-text findings; computed with each validation.
    private SourceAnalysis _analysis = SourceAnalysis.Empty;

    // What a save would write; computed once for each change of the model, null until asked for.
    private PendingText? _pending;

    // The last text that could be shown: what stays on screen when the current one cannot be produced.
    private string? _lastText;
    private bool _isTextStale;

    // The findings of the saved state, to tell which the unsaved changes brought.
    private (string Judgement, DeviceDocument? DataSheet, IReadOnlyList<DocumentFinding> Findings)? _saved;

    // Set until the first validation of a document that was shown before it, and from an edit of a
    // large document until its check: the findings and the text are those of before.
    private bool _isUnchecked;

    // Set while the check after an edit runs on another thread.
    private bool _isCheckingEdits;

    // Counts the validations, so that a check that ran meanwhile knows whether it is the latest.
    private int _validations;

    // Why the changes cannot be written; kept so it follows a language change.
    private Func<ILocalizer, string> _saveNotice = _ => string.Empty;

    // What the raw-text validation reports beyond its base rules; follows the user's settings.
    private SourceValidationOptions _validationOptions;

    // The options of the last validation with the project configuration it found; the source pane validates with them.
    private SourceValidationOptions _effectiveOptions;

    // Looks the project configuration up anew at every validation, so that an edited file takes effect.
    private readonly ProjectRulesResolver _rulesResolver;

    // The configuration of the last validation; the report names it.
    private ProjectRules _projectRules = ProjectRules.None;

    // Finds the EDS a DCF is based on; keeps it, so that an edit does not read it again.
    private readonly DataSheetResolver _dataSheets = new();

    // The EDS the user chose instead of the one LastEDS names.
    private string? _chosenDataSheet;

    // What the last validation checked the DCF against; the report names it.
    private DataSheetReference _dataSheet = DataSheetReference.NotApplicable;

    // How the profile chip's tooltip is written; kept so it follows a language change.
    private Func<ILocalizer, string> _profileTip = _ => string.Empty;

    /// <summary>Creates the view model of an open document.</summary>
    /// <param name="document">The document.</param>
    /// <param name="documents">Validates and renders the document.</param>
    /// <param name="localizer">Renders the translated texts.</param>
    /// <param name="clipboard">Copies text.</param>
    /// <param name="validationOptions">What the validation reports beyond the base rules; <see langword="null"/> means the base rules only.</param>
    /// <param name="rulesLoader">Finds and reads the project configuration (<c>edsdcf-check.json</c>); <see langword="null"/> means EdsDcfNet's own.</param>
    /// <param name="checksLater">
    /// <see langword="true"/> to leave the first validation to <see cref="CheckAsync"/>, so that a
    /// large file can be shown before its findings are known.
    /// </param>
    public DocumentViewModel(
        DeviceDocument document,
        IDeviceDocumentService documents,
        ILocalizer localizer,
        IClipboardService clipboard,
        SourceValidationOptions? validationOptions = null,
        IProjectRulesLoader? rulesLoader = null,
        bool checksLater = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(clipboard);

        _documents = documents;
        _localizer = localizer;
        _clipboard = clipboard;
        _validationOptions = validationOptions ?? SourceValidationOptions.BaseRules;
        _effectiveOptions = _validationOptions;
        _rulesResolver = new ProjectRulesResolver(rulesLoader);
        ProjectRulesState = new ProjectRulesViewModel(localizer);
        DataSheetState = new DataSheetViewModel(localizer);
        Document = document;
        ProfileText = string.Empty;
        ProfileTooltip = string.Empty;
        IssueSummary = string.Empty;
        SaveNotice = string.Empty;
        RowSummary = string.Empty;
        Rows = [];
        Issues = [];
        Problems = [];
        VisibleIssues = [];
        GroupingChoices =
        [
            new ProblemGroupingOptionViewModel(ProblemGrouping.None, "Problems_GroupNone", localizer),
            new ProblemGroupingOptionViewModel(ProblemGrouping.Severity, "Problems_GroupSeverity", localizer),
            new ProblemGroupingOptionViewModel(ProblemGrouping.Rule, "Problems_GroupRule", localizer),
            new ProblemGroupingOptionViewModel(ProblemGrouping.Object, "Problems_GroupObject", localizer),
        ];

        History = new EditHistory { Signatures = FollowSignatures };
        History.Applied += OnEditApplied;
        History.Changed += (_, _) => RaiseHistoryChanged();
        var context = new ObjectEntryContext(localizer, clipboard, CommissionedNodeId, History, document.Configuration is not null)
        {
            Rules = () => EditRules.For(Document.Format),
            EditingChanged = () => OnPropertyChanged(nameof(IsEditingValue)),
            NameOf = NameOf,
            CommitOtherEditing = CommitBeforeOpeningAField,
            HasSrdos = () => HasSrdos,
            CanEditLinks = holder => ObjectLinkList.CanEdit(Document, holder),
            ChangeLinks = (holder, links) => ObjectLinkList.Change(Document, holder, links),
            Allows = Allows,
            Structure = Run,
            CopyObjects = CopyObjectsAsync,
            PasteObjects = PasteObjectsAsync,
            ObjectTypeChoices = ObjectTypeChoices,
            DataTypeChoices = entry => ObjectRetyping.DataTypeChoices(entry.Model, entry.SubIndex),
            MemberTypeChoices = MemberTypeChoices,
            ChangeObjectType = ChangeObjectType,
            ChangeDataType = ChangeDataType,
            ChangeMemberType = ChangeMemberType,
            IsOneOfSeveral = IsOneOfSeveral,
            SelectedAddresses = SelectedAddressesFor,
        };
        _entryContext = context;
        _cardFields = new CardFields(() => Document.FileInfo, () => Document.DeviceInfo, () => Document.Configuration, () => EditRules.For(Document.Format), History, localizer)
        {
            CommitOtherEditing = CommitBeforeOpeningAField,
            SourceEncoding = () => Document.SourceEncoding,
            EditingChanged = () => OnPropertyChanged(nameof(IsEditingValue)),
        };
        _offeredSafety = HasSrdos;
        SyncEntries(changed: null);
        Filter = new ObjectFilterViewModel(_entries, localizer);
        Filter.Changed += (_, _) =>
        {
            Refresh();
            ExpandAddressed();
        };
        Columns = [.. Enum.GetValues<ObjectTableColumn>().Select(c => new ObjectTableColumnViewModel(c, SortBy))];
        foreach (ObjectTableColumnViewModel column in Columns)
        {
            column.Relocalize(localizer);
        }

        Sections = FileSectionBuilder.Build(document, _cardFields, localizer);
        SelectedStructure = StructureOfSelection();
        MultiSelection = new MultiSelectionViewModel(this, localizer);
        SelectedGrouping = GroupingChoices[0];
        UpdateSortMarks();
        Refresh();
        UpdateNodeIdWarning();
        if (checksLater)
        {
            _isUnchecked = true;
            UpdateIssueSummary();
        }
        else
        {
            Validate();
        }
    }

    /// <summary>Raised with what the status line should say about a change that was made, taken back or made again.</summary>
    public event EventHandler<Func<ILocalizer, string>>? Reported;

    /// <summary>The device description. Replaced by <see cref="Saved"/> when it gets a file.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    [NotifyPropertyChangedFor(nameof(IsNew))]
    [NotifyPropertyChangedFor(nameof(FormatName))]
    [NotifyPropertyChangedFor(nameof(HasUnsavedChanges))]
    [NotifyPropertyChangedFor(nameof(ShowModifiedMark))]
    [NotifyPropertyChangedFor(nameof(CanCreateDcf))]
    [NotifyPropertyChangedFor(nameof(ConvertText))]
    [NotifyPropertyChangedFor(nameof(IsExample))]
    public partial DeviceDocument Document { get; private set; }

    /// <summary>
    /// The changes made to the document and the position of the last save. Every edit goes
    /// through it, so it can be taken back.
    /// </summary>
    public EditHistory History { get; }


    // A node-ID of 0 stands for "not commissioned" (CiA 306); only a real one resolves $NODEID.
    private byte? CommissionedNodeId() => Document.Commissioning is { NodeId: > 0 and var id } ? id : null;

    /// <summary>"Convert to XDD…": the command, naming the format this document converts to.</summary>
    public string ConvertText => _localizer.Format("Action_Convert", NameOf(FormatConversion.CounterpartOf(Document.Format)));

    /// <summary>What a converted document does not carry as its source had it; <see langword="null"/> otherwise.</summary>
    [ObservableProperty]
    public partial ConversionReportViewModel? Conversion { get; internal set; }

    /// <summary><see langword="true"/> for an EDS, from which a DCF can be derived.</summary>
    public bool CanCreateDcf => Document is { Format: DeviceDescriptionFormat.Eds, DataSheet: not null };

    /// <summary>
    /// <see langword="true"/> when the document differs from the last saved (or opened) state. Undoing
    /// back to that state clears it; a document that is new and was not changed is not modified.
    /// </summary>
    public bool IsModified => History.IsModified;

    /// <summary>
    /// <see langword="true"/> when closing the document would lose something: it was never saved,
    /// or it was changed since.
    /// </summary>
    public bool HasUnsavedChanges => IsNew || IsModified;

    /// <summary>
    /// <see langword="true"/> when the tab shows the mark of changes that are not saved: the file was
    /// opened or saved before and has changed since. A new document has its own mark.
    /// </summary>
    public bool ShowModifiedMark => IsModified && !IsNew;

    /// <summary><see langword="true"/> when there is a change to take back.</summary>
    public bool CanUndo => History.CanUndo;

    /// <summary><see langword="true"/> when there is a change to make again.</summary>
    public bool CanRedo => History.CanRedo;

    /// <summary>Takes back the last change; an open text box is closed first. Does nothing without a change.</summary>
    public void Undo()
    {
        CancelEditing();
        History.Undo();
    }

    /// <summary>Makes the last change that was taken back again; an open text box is closed first.</summary>
    public void Redo()
    {
        CancelEditing();
        History.Redo();
    }

    /// <summary>
    /// Opens the text box of the selected entry: its default value where it has one to edit, its
    /// name otherwise. Does nothing without a selection or in a read-only document.
    /// </summary>
    /// <returns>The field whose text box was opened; <see langword="null"/> when none was.</returns>
    public ObjectFieldViewModel? BeginEditSelected()
    {
        // With several rows selected no details are shown; editing one of them would single it out.
        if (HasMultiSelection || SelectedEntry is not { } entry || !IsInSight(entry))
        {
            return null;
        }

        ObjectFieldViewModel field = entry.DefaultValueField.CanEdit ? entry.DefaultValueField : entry.NameField;
        field.BeginEdit();
        return field.IsEditing ? field : null;
    }

    /// <summary>
    /// <see langword="true"/> while a text box of the selected entry or of the overview is open:
    /// there is typed text that is not applied yet.
    /// </summary>
    public bool IsEditingValue => SelectedEntry?.IsEditing == true || MultiSelection.IsEditing || _cardFields.IsEditing;

    internal void RaiseIsEditingValue() => OnPropertyChanged(nameof(IsEditingValue));

    /// <summary>
    /// Applies what an open text box holds, as Enter would; saving and closing do this first, so
    /// that typed text is neither left out of the file nor lost without a question.
    /// </summary>
    /// <returns><see langword="false"/> when a text box stays open because its text is invalid.</returns>
    public bool CommitEditing()
    {
        bool entryClosed = SelectedEntry?.CommitEditing() != false;
        bool selectionClosed = MultiSelection.Commit();
        bool cardsClosed = _cardFields.Commit();
        if (!cardsClosed)
        {
            // The message must be in sight: the table or the source may stand where the cards are.
            IsTableView = false;
            Pane = DocumentPane.Overview;
        }

        return entryClosed && selectionClosed && cardsClosed;
    }

    /// <summary>
    /// What closing would lose without being a change: a text box is open, or something was typed into the
    /// form of the object dictionary.
    /// </summary>
    public bool HasOpenInput => IsEditingValue || StructureForm?.HasTypedText == true;

    // Applies the text boxes before the document closes. The form adds nothing by itself: what was typed
    // there may be half of an object. False when something is left that closing would lose.
    internal bool CommitBeforeClosing() => CommitEditing() && StructureForm?.HasTypedText != true;

    // Something was typed, into a text box or the form of the object dictionary, that is not applied.
    internal bool HasTypedText
        => _cardFields.HasTypedText || MultiSelection.HasTypedText || StructureForm?.HasTypedText == true || _entries.Any(e => e.HasTypedText);

    /// <summary>
    /// Keeps the document as it is while its file is overwritten from another tab, and releases it
    /// again. Call it only for a document without typed text: open text boxes are closed.
    /// </summary>
    internal void SetLocked(bool locked)
    {
        History.IsEditable = !locked && !IsReview;
        CancelEditing();
        CloseStructureForm();
        ReloadEditors();
        RefreshSections();
        RaiseHistoryChanged();
        ProfileObjects?.Render();
        foreach (ValidationIssueViewModel issue in Issues)
        {
            issue.ForgetFix();
        }
    }

    // Reads everything that can be edited again, with whether it can be.
    private void ReloadEditors()
    {
        OnPropertyChanged(nameof(CanAddObject));
        foreach (ObjectEntryViewModel entry in _entries)
        {
            entry.Reload();
        }

        ReloadSelection();
        _cardFields.Reload();
    }

    /// <summary>Closes the text boxes without applying what was typed.</summary>
    public void CancelEditing()
    {
        _cardFields.Cancel();
        MultiSelection.Cancel();
        foreach (ObjectEntryViewModel entry in _entries)
        {
            entry.CancelEditing();
        }
    }

    private void RaiseHistoryChanged()
    {
        RefreshTargetCheck();
        OnPropertyChanged(nameof(IsModified));
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(ShowModifiedMark));
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        Pdos?.Reload();
        ReloadSrdos();
        ReloadCanIds();
        ReloadIdentity();
    }

    // The model changed: show the new values everywhere and validate again, against the text a
    // save would write now.
    private void OnEditApplied(object? sender, EditAppliedEventArgs e)
    {
        // The form was filled in for the dictionary as it was.
        CloseStructureForm();

        e.Command.Entry?.Reload();
        foreach (ObjectEntryViewModel changed in e.Command.ReloadsEntries ? _entries : e.Command.Entries)
        {
            changed.Reload();
        }

        IReadOnlyList<EntryAddress> gone = [];
        if (e.Command.Structure is { } structure)
        {
            IsUpdatingEntries = true;
            (ushort, byte?)[] before = [.. _byAddress.Keys];
            SyncEntries(structure);
            gone = e.Kind == EditKind.Undo ? [] : GoneSince(before);
            ReloadReferringEntries();
            OnPropertyChanged(nameof(ObjectCount));
        }

        ReloadSafety(e.Command);
        _cardFields.Reload();
        UpdateNodeIdWarning();

        if (e.Command.RebuildsSections)
        {
            Sections = FileSectionBuilder.Build(Document, _cardFields, _localizer);
        }
        else
        {
            // In place: rebuilding the cards would take the keyboard focus away from them.
            RefreshSections();
        }

        Filter.UpdateOffers();
        if (e.Command.Structure is null)
        {
            RefreshAfterEdit();
        }
        else
        {
            Refresh(keepCollapsedAreas: true);
            IsUpdatingEntries = false;
        }

        // A mapping entry names another object, which may be the one that changed.
        SelectedEntry?.RefreshMapping();

        // A member of a DEFSTRUCT is offered the DEFTYPE objects by name, and one of them may be new, renamed or gone.
        foreach (ObjectEntryViewModel entry in _entries)
        {
            entry.ReloadMemberTypes();
        }

        // Before anything is selected: the views offer the selected entry to the PDOs and SRDOs they
        // show, and those of the dictionary as it was may name an object that is another one now.
        if (e.Command.Structure is not null)
        {
            Pdos?.Reload();
            ReloadSrdos();
        }

        _pending = null;
        ValidateAfterEdit();
        ReloadSelection();

        Watch(e.Command, e.Kind, gone);
        UpdateLeftBehind();
        if (ReportOf(e.Command, e.Kind, gone) is { } report)
        {
            Reported?.Invoke(this, report);
        }

        if (e.Command.Structure is { } selection)
        {
            bool undone = e.Kind == EditKind.Undo;
            SelectAfterStructureChange(
                undone ? selection.AfterRevert : selection.AfterApply,
                undone ? selection.RowsAfterRevert : selection.RowsAfterApply);
        }

        // Taking a change back or making it again shows where it happened.
        else if (e.Kind != EditKind.Do && e.Command.Entry is { } entry)
        {
            GoTo(entry);
        }
        else if (e.Kind != EditKind.Do && e.Command.Entries.Count > 0)
        {
            ShowChanged(e.Command.Entries);
        }

        UpdateReferences(changed: true);
    }

    /// <summary>
    /// Shows the cards as the model has them again after a save that did not write the file:
    /// the save had set the modification date and, for another path, the file name, and took them
    /// back; an edit applied in between may have rendered them.
    /// </summary>
    internal void SaveFailed()
    {
        _cardFields.Reload();
        RefreshSections();

        // A check of the last edit that has not ended may have read the date of the failed save: it starts again.
        if (_isCheckingEdits)
        {
            _validations++;
        }

        // A change made while the file was written was checked with the date of the failed save in it.
        if (_pending is { } shown && _documents.GetPendingText(Document) is var now && now != shown)
        {
            _pending = now;
            Validate();
        }
    }

    private void RefreshSections()
    {
        foreach (FileSectionViewModel section in Sections)
        {
            section.Relocalize(_localizer);
        }
    }

    // The table is sorted and the tree and table are filtered by attributes that an edit changes.
    // The name a reference to an object shows: the object's, and for one of its sub-objects both.
    private string? NameOf(ushort index, byte subIndex)
    {
        if (!Document.ObjectDictionary.Objects.TryGetValue(index, out EdsDcfNet.Models.CanOpenObject? found))
        {
            return null;
        }

        if (found.SubObjects.Count == 0)
        {
            return subIndex == 0 ? found.ParameterName : null;
        }

        return found.SubObjects.TryGetValue(subIndex, out EdsDcfNet.Models.CanOpenSubObject? sub)
            ? $"{found.ParameterName}: {sub.ParameterName}"
            : null;
    }

    private void RefreshAfterEdit()
    {
        if (Filter.IsActive || !string.IsNullOrWhiteSpace(SearchText))
        {
            Refresh();
            return;
        }

        IReadOnlyList<ObjectEntryViewModel> sorted = Sorted(Rows);
        if (!sorted.SequenceEqual(Rows))
        {
            Rows = sorted;
            KeepSelectedRows();
            OnPropertyChanged(nameof(SelectedRow));
        }
    }

    /// <summary>The file name, as shown on the tab.</summary>
    public string Title => Document.FileName;

    /// <summary><see langword="true"/> for a document that was created and not saved yet.</summary>
    public bool IsNew => Document.IsNew;

    /// <summary>
    /// <see langword="true"/> for a file of one of the examples. It lies in a temporary folder, so that saving
    /// asks for a place of its own, and neither the session nor the recent files name it.
    /// </summary>
    public bool IsExample => ExampleProject.IsExample(Document.FilePath);

    /// <summary>Review tabs stay read-only for their lifetime.</summary>
    public bool IsReview { get; internal init; }

    /// <summary><c>EDS</c>, <c>DCF</c>, <c>XDD</c> or <c>XDC</c>.</summary>
    public string FormatName => NameOf(Document.Format);

    /// <summary>What a screen reader says for the tab: also what its dot stands for.</summary>
    public override string ToString()
        => SpokenText.Join(Title, FormatName, IsNew ? _localizer["Document_Unsaved"] : IsModified ? _localizer["Document_Modified"] : null);

    public int ObjectCount => Document.ObjectDictionary.Objects.Count;

    /// <summary><c>ProductName</c> as the device card shows and edits it.</summary>
    public DeviceFieldViewModel ProductNameField => _cardFields.Device(DeviceField.ProductName);

    /// <summary><c>VendorName</c> as the device card shows and edits it.</summary>
    public DeviceFieldViewModel VendorNameField => _cardFields.Device(DeviceField.VendorName);

    /// <summary><c>RevisionNumber</c> as the device card shows and edits it.</summary>
    public DeviceFieldViewModel RevisionNumberField => _cardFields.Device(DeviceField.RevisionNumber);

    /// <summary><c>OrderCode</c> as the device card shows and edits it.</summary>
    public DeviceFieldViewModel OrderCodeField => _cardFields.Device(DeviceField.OrderCode);

    /// <summary><c>NodeID</c> of a DCF as the device card shows and edits it.</summary>
    public CommissioningFieldViewModel NodeIdField => _cardFields.Commissioning(CommissioningField.NodeId);

    /// <summary><c>Baudrate</c> of a DCF as the device card shows and chooses it.</summary>
    public ChoiceFieldViewModel BitRateField => _cardFields.BitRate;

    /// <summary><c>NodeName</c> of a DCF as the device card shows and edits it.</summary>
    public CommissioningFieldViewModel NodeNameField => _cardFields.Commissioning(CommissioningField.NodeName);

    /// <summary>
    /// The cards of the file overview: one for each section the file contains and has something
    /// to show for. Built again when the document is saved, which changes what the file says
    /// about itself.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<FileSectionViewModel> Sections { get; private set; }

    /// <summary>The PDOs of the file; <see langword="null"/> until they were shown for the first time.</summary>
    [ObservableProperty]
    public partial PdoMapViewModel? Pdos { get; private set; }

    /// <summary>
    /// The text of the file and its findings; <see langword="null"/> until the source was shown
    /// for the first time, so that a document that never shows it does not pay for it.
    /// </summary>
    [ObservableProperty]
    public partial SourceViewModel? Source { get; private set; }

    /// <summary>Narrows the tree and the table by attribute.</summary>
    public ObjectFilterViewModel Filter { get; }

    /// <summary>
    /// <see langword="true"/> while the object dictionary is shown as a table instead of a tree.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTreeView))]
    [NotifyPropertyChangedFor(nameof(PaneInCentre))]
    [NotifyPropertyChangedFor(nameof(PaneBesideTable))]
    public partial bool IsTableView { get; set; }

    /// <summary>The opposite of <see cref="IsTableView"/>, for the control that switches between the two.</summary>
    public bool IsTreeView
    {
        get => !IsTableView;
        set => IsTableView = !value;
    }

    /// <summary>
    /// The object dictionary, grouped by area and narrowed by <see cref="SearchText"/> and
    /// <see cref="Filter"/>.
    /// </summary>
    public ObservableCollection<ObjectTreeNodeViewModel> Areas { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedEntry))]
    [NotifyPropertyChangedFor(nameof(SelectedRow))]
    [NotifyPropertyChangedFor(nameof(SelectedEntryIssues))]
    [NotifyPropertyChangedFor(nameof(HasSelectedEntryIssues))]
    [NotifyPropertyChangedFor(nameof(ShowDetails))]
    [NotifyPropertyChangedFor(nameof(ShowEntryFindings))]
    [NotifyPropertyChangedFor(nameof(ShowReferences))]
    public partial ObjectTreeNodeViewModel? SelectedNode { get; set; }

    /// <summary>
    /// The selected object or sub-object; <see langword="null"/> while an area or nothing is
    /// selected. It is always one the view in front shows, see <see cref="IsInSight"/>: what the
    /// search, the filter, a change of view or a folded node hides is given up, so that no command
    /// acts on an entry the user cannot see.
    /// </summary>
    public ObjectEntryViewModel? SelectedEntry => SelectedNode as ObjectEntryViewModel;

    /// <summary>
    /// The findings of the selected object (its own and its sub-objects') or sub-object, whatever
    /// the problems panel's filter shows. Empty while an area or nothing is selected.
    /// </summary>
    public IReadOnlyList<ValidationIssueViewModel> SelectedEntryIssues => SelectedEntry?.Findings ?? [];

    /// <summary><see langword="true"/> when <see cref="SelectedEntryIssues"/> has findings.</summary>
    public bool HasSelectedEntryIssues => SelectedEntryIssues.Count > 0;

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary><see langword="true"/> when the search and the filter hide every object.</summary>
    [ObservableProperty]
    public partial bool IsTreeEmpty { get; set; }

    /// <summary>
    /// The table: one row per object and sub-object that passes the search and the filter, in the
    /// order of <see cref="SortColumn"/>.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<ObjectEntryViewModel> Rows { get; private set; }

    /// <summary>The headers of the table.</summary>
    public IReadOnlyList<ObjectTableColumnViewModel> Columns { get; }

    /// <summary>The column the table is sorted by.</summary>
    [ObservableProperty]
    public partial ObjectTableColumn SortColumn { get; private set; }

    [ObservableProperty]
    public partial bool SortDescending { get; private set; }

    /// <summary>
    /// The selected row. The same entry as <see cref="SelectedEntry"/>. The table cannot take the
    /// selection away (a list that gets new rows drops it); a row the table no longer lists is given
    /// up by the document itself.
    /// </summary>
    public ObjectEntryViewModel? SelectedRow
    {
        get => SelectedEntry;
        set
        {
            if (value is not null)
            {
                SelectedNode = value;
            }
        }
    }

    /// <summary>"12 of 48 entries".</summary>
    [ObservableProperty]
    public partial string RowSummary { get; set; }

    /// <summary>
    /// All findings of the last validation — those of the model and those of the raw text, merged —
    /// errors first, then in the order of their location. What the panel shows is
    /// <see cref="Problems"/>, after the filter and the grouping.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIssues))]
    public partial IReadOnlyList<ValidationIssueViewModel> Issues { get; private set; }

    /// <summary><see langword="true"/> when the last validation found anything.</summary>
    public bool HasIssues => Issues.Count > 0;

    /// <summary>
    /// The rows of the problems panel: the findings that pass the filter, with a header before each
    /// group when they are grouped.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblemRows))]
    [NotifyPropertyChangedFor(nameof(NoProblemMatches))]
    public partial IReadOnlyList<ProblemRowViewModel> Problems { get; private set; }

    /// <summary><see langword="true"/> when the panel has rows to show.</summary>
    public bool HasProblemRows => Problems.Count > 0;

    /// <summary><see langword="true"/> when there are findings and the filter hides all of them.</summary>
    public bool NoProblemMatches => HasIssues && Problems.Count == 0;

    /// <summary>
    /// The findings the panel shows, in the order it shows them and without group headers. F8 and
    /// Shift+F8 step through these.
    /// </summary>
    public IReadOnlyList<ValidationIssueViewModel> VisibleIssues { get; private set; }

    /// <summary>The ways to group the findings, for the choice in the panel.</summary>
    public IReadOnlyList<ProblemGroupingOptionViewModel> GroupingChoices { get; }

    /// <summary>The way the findings are grouped now.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Grouping))]
    public partial ProblemGroupingOptionViewModel SelectedGrouping { get; set; }

    /// <summary>The way the findings are grouped now.</summary>
    public ProblemGrouping Grouping
    {
        get => SelectedGrouping.Grouping;
        set => SelectedGrouping = GroupingChoices.First(c => c.Grouping == value);
    }

    /// <summary>Whether findings of severity error are listed.</summary>
    [ObservableProperty]
    public partial bool ShowErrors { get; set; } = true;

    /// <summary>Whether findings of severity warning are listed.</summary>
    [ObservableProperty]
    public partial bool ShowWarnings { get; set; } = true;

    /// <summary>Narrows the findings to those whose code, location or message contains this text, ignoring case.</summary>
    [ObservableProperty]
    public partial string ProblemFilterText { get; set; } = string.Empty;

    /// <summary><see langword="true"/> when a severity is switched off or the filter text is not empty.</summary>
    public bool IsProblemFilterActive => !ShowErrors || !ShowWarnings || !string.IsNullOrWhiteSpace(ProblemFilterText);

    /// <summary>
    /// The finding last chosen, by a click or by F8; <see langword="null"/> before one was and
    /// after a new validation. Choosing one selects the object it belongs to, if it names one, and
    /// shows its line when the source is shown.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PanelSelectedIssue))]
    public partial ValidationIssueViewModel? SelectedIssue { get; set; }

    /// <summary>
    /// The selection of the problems panel: the chosen finding while the panel lists it, otherwise
    /// none. A finding set here is chosen; <see langword="null"/> is ignored, because a list
    /// reports it whenever the chosen row leaves it through a filter or a new grouping, which is
    /// not a choice of the user. The choice is given up with <see cref="DismissIssue"/>.
    /// </summary>
    public ValidationIssueViewModel? PanelSelectedIssue
    {
        get => SelectedIssue is { } chosen && IndexOf(VisibleIssues, chosen) >= 0 ? chosen : null;
        set
        {
            if (value is not null)
            {
                SelectedIssue = value;
            }
        }
    }

    /// <summary>Every object and sub-object of the document, in the order of the object dictionary.</summary>
    public IReadOnlyList<ObjectEntryViewModel> Entries => _entries;

    /// <summary>
    /// Raised when an entry was selected on purpose (go to index, next finding), so that the view
    /// can scroll it into sight.
    /// </summary>
    public event EventHandler<ObjectEntryViewModel>? RevealRequested;

    /// <summary>Raised with a 1-based line number when the source pane should scroll that line into sight.</summary>
    public event EventHandler<int>? SourceRevealRequested;

    /// <summary>
    /// Raised when the user goes to a finding: by choosing it, by choosing it again or with F8.
    /// Not raised when the list is rebuilt around a finding that stays chosen.
    /// </summary>
    public event EventHandler<ValidationIssueViewModel>? IssueChosen;

    /// <summary>
    /// What the validation reports beyond its base rules. Setting a different value validates the
    /// document again, so that the panel shows what the user's settings ask for.
    /// </summary>
    public SourceValidationOptions ValidationOptions
    {
        get => _validationOptions;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (_validationOptions == value)
            {
                return;
            }

            _validationOptions = value;
            OnPropertyChanged();
            Validate();
        }
    }

    /// <summary>
    /// The settings that choose <see cref="ValidationOptions"/>, for the options flyout of the
    /// problems panel; <see langword="null"/> when the document is shown without them.
    /// </summary>
    public SettingsViewModel? ValidationSettings { get; init; }

    /// <summary>
    /// What the problems panel says about the project configuration (<c>edsdcf-check.json</c>) of
    /// this document: the chip, the flyout and the notice. Nothing is visible when none was found.
    /// </summary>
    public ProjectRulesViewModel ProjectRulesState { get; }

    /// <summary>What the problems panel says about the EDS this DCF is checked against: the chip and its flyout.</summary>
    public DataSheetViewModel DataSheetState { get; }

    /// <summary>
    /// Checks the document against the EDS at <paramref name="path"/> from now on, or against the one
    /// <c>LastEDS</c> names again when it is <see langword="null"/>. The choice is not written into the
    /// DCF and ends with the tab.
    /// </summary>
    /// <param name="path">The full path of an EDS file.</param>
    public void CheckAgainst(string? path)
    {
        _chosenDataSheet = path;
        Validate();
    }

    /// <summary>"CiA 401": the device profile the document declares, a protocol term. Empty when there is none.</summary>
    [ObservableProperty]
    public partial string ProfileText { get; private set; }

    /// <summary>"Checked against device profile CiA 401", or the note that the profile is not checked.</summary>
    [ObservableProperty]
    public partial string ProfileTooltip { get; private set; }

    /// <summary><see langword="true"/> when the document declares a profile and profile checking is on.</summary>
    [ObservableProperty]
    public partial bool ShowProfileChip { get; private set; }

    /// <summary><see langword="true"/> when the chip names a profile EdsDcfNet has no rule set for; it is shown muted.</summary>
    [ObservableProperty]
    public partial bool IsProfileUnchecked { get; private set; }

    /// <summary>
    /// Why the changes cannot be saved as they are: the library refuses to produce the text, or
    /// the file's character set cannot hold it. Empty otherwise.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSaveNotice))]
    public partial string SaveNotice { get; private set; }

    /// <summary><see langword="true"/> when <see cref="SaveNotice"/> says something.</summary>
    public bool HasSaveNotice => SaveNotice.Length > 0;

    /// <summary>"n errors, m warnings", or "No issues found."; "x of y shown" while a filter is active.</summary>
    [ObservableProperty]
    public partial string IssueSummary { get; set; }

    /// <summary>The format's name as the standards write it; a protocol term, never translated.</summary>
    public static string NameOf(DeviceDescriptionFormat format) => format.ToString().ToUpperInvariant();

    /// <summary>
    /// Sorts the table by <paramref name="column"/>, smallest first; choosing the column it is
    /// sorted by already turns the order round.
    /// </summary>
    public void SortBy(ObjectTableColumn column)
    {
        SortDescending = column == SortColumn && !SortDescending;
        SortColumn = column;
        UpdateSortMarks();
        Rows = Sorted(Rows);
        KeepSelectedRows();
        OnPropertyChanged(nameof(SelectedRow));
    }

    /// <summary>
    /// Runs the CiA 306 / CiA 311 model validation and, for an EDS or DCF, the raw-text validator,
    /// and merges the findings into one list.
    /// </summary>
    public void Validate()
    {
        CheckRequest request = RequestCheck();
        Adopt(request, RunCheck(request));
    }

    // The configuration is looked up and read here, at every validation: an edited file takes effect at the next "Validate".
    private CheckRequest RequestCheck()
    {
        // While there are unsaved changes, the text is what a save would write, not the file.
        bool modified = History.IsModified;
        // A saved document that lost the text it was read from has no file text to show either, and
        // says so whether it is changed or not.
        bool lostText = !Document.IsNew && Document.SourceText is null;
        return new CheckRequest(
            Document,
            NeedsPending: Document.IsNew || modified || lostText,
            IsPreview: (Document.IsNew || modified) && !lostText,
            _pending,
            _lastText,
            _validationOptions,
            _rulesResolver.Resolve(Document.FilePath),
            _chosenDataSheet);
    }

    // The same path the folder summary takes: model validation, text analysis, one merged list.
    // The text is read and checked once; the panel and the source pane share the result. Changes
    // nothing here, so that it can run on another thread.
    private CheckResult RunCheck(CheckRequest request)
    {
        PendingText? pending = request.NeedsPending ? request.Pending ?? _documents.GetPendingText(request.Document) : null;
        string? text = pending is null ? _documents.GetSourceText(request.Document) : pending.Text ?? request.LastText;
        bool stale = pending is { Text: null, Error: not null };
        DocumentCheck check = DocumentChecker.CheckText(
            request.Document, _documents, text, request.Options, request.Rules, textIsCurrent: !stale, ResolveDataSheet(request.Document, request.Options, request.ChosenDataSheet));
        return new CheckResult(pending, text, stale, check);
    }

    private void Adopt(CheckRequest request, CheckResult result)
    {
        if (request.NeedsPending)
        {
            _pending = result.Pending;
        }

        _lastText = result.Text;
        _isTextStale = result.IsStale;
        UpdateSaveNotice(result.Pending);
        Apply(result.Check, isPreview: request.IsPreview && !result.IsStale);
    }

    // What a check needs to know, as it was when the check was asked for.
    private sealed record CheckRequest(
        DeviceDocument Document, bool NeedsPending, bool IsPreview, PendingText? Pending, string? LastText, SourceValidationOptions Options, ProjectRules Rules, string? ChosenDataSheet);

    private sealed record CheckResult(PendingText? Pending, string? Text, bool IsStale, DocumentCheck Check);

    /// <summary>
    /// From this many objects and sub-objects on, the check after an edit runs on another thread
    /// (ADR 0031). Below, it takes a few hundredths of a second.
    /// </summary>
    internal int BackgroundCheckFrom { get; set; } = 2000;

    /// <summary>Ends when the check after the last edit has.</summary>
    internal Task EditsChecked { get; private set; } = Task.CompletedTask;

    // The findings of a small file come with the edit. Those of a large one follow, so that the edit is not
    // held up. No task is returned: what fails here must reach the crash report, as from any other edit.
    private async void ValidateAfterEdit()
    {
        if (_entries.Count < BackgroundCheckFrom || Document.IsNew || !Document.LeavesModelAlone)
        {
            Validate();
            return;
        }

        // A check that runs already is of the model before this edit: it notices, and starts again.
        _validations++;
        _isUnchecked = true;
        UpdateIssueSummary();
        if (!_isCheckingEdits)
        {
            await (EditsChecked = CheckEditsAsync());
        }
    }

    private async Task CheckEditsAsync()
    {
        _isCheckingEdits = true;
        try
        {
            // Whatever validated the document meanwhile counts instead.
            while (_isUnchecked)
            {
                CheckRequest request = RequestCheck();
                int validations = _validations;
                int trials = request.Document.Trials;
                CheckResult result;
                try
                {
                    result = await Task.Run(() => RunCheck(request));
                }
#pragma warning disable CA1031 // Whatever an edit made while the model was read caused: the check starts again.
                catch (Exception) when (_validations != validations || request.Document.Trials != trials)
#pragma warning restore CA1031
                {
                    continue;
                }

                // A quick fix, a take-over or a change of several objects is tried on the model without an edit.
                if (_validations == validations && request.Document.Trials == trials)
                {
                    Adopt(request, result);
                }
            }
        }
        finally
        {
            _isCheckingEdits = false;
        }
    }

    private DataSheetReference ResolveDataSheet(DeviceDocument document, SourceValidationOptions options, string? chosen)
        => _dataSheets.Resolve(document, options.CheckDataSheet, chosen);

    /// <summary>
    /// Makes the first validation of a document that was created without one, away from the UI
    /// thread. The document can be used meanwhile: a validation made in between, by an edit or a
    /// changed setting, counts instead. Does nothing when the document was validated already.
    /// </summary>
    public async Task CheckAsync()
    {
        // Only the text of a file can be checked as it is; for anything else it is made from the model first.
        if (!_isUnchecked || History.IsModified || Document is not { IsNew: false, SourceText: { } text } document)
        {
            EnsureChecked();
            return;
        }

        SourceValidationOptions options = _validationOptions;
        ProjectRules rules = _rulesResolver.Resolve(document.FilePath);
        string? chosen = _chosenDataSheet;
        int validations = _validations;
        DocumentCheck check;
        try
        {
            check = await Task.Run(() => DocumentChecker.CheckText(document, _documents, text, options, rules, dataSheet: ResolveDataSheet(document, options, chosen)));
        }
#pragma warning disable CA1031 // Whatever an edit made while the model was read caused: the validation that followed the edit counts.
        catch (Exception) when (_validations != validations)
#pragma warning restore CA1031
        {
            return;
        }

        if (_validations == validations)
        {
            _lastText = text;
            Apply(check, isPreview: false);
        }
    }

    // For what needs the findings or the text now.
    private void EnsureChecked()
    {
        if (_isUnchecked)
        {
            Validate();
        }
    }

    private void Apply(DocumentCheck check, bool isPreview)
    {
        _isUnchecked = false;
        _validations++;
        // The text of a document that lost its own is a reconstruction, not what a save would write: it cannot be saved.
        _analysis = SourceAnalysis.From(check, Document, isPreview);
        HashSet<DocumentFinding> introduced = new(IntroducedByChanges(check), ReferenceEqualityComparer.Instance);
        _projectRules = check.Rules;
        _effectiveOptions = check.Options;
        ProjectRulesState.Update(check.Rules);
        _dataSheet = check.DataSheet;
        DataSheetState.Update(check.DataSheet);
        UpdateProfileChip();
        SelectedIssue = null;
        IReadOnlyList<ValidationIssueViewModel> merged = [.. check.Findings.Select(f => CreateIssue(f, introduced.Contains(f)))];
        foreach (ValidationIssueViewModel issue in merged)
        {
            issue.Relocalize(_localizer);
        }

        Issues = merged;
        ApplyFindings();
        RebuildProblems();

        UpdateSource();
        ReloadProfile();
        ReloadNodeIds();
    }

    // The pane shows the text that was just checked. Its lines are built again only when the text
    // differs, and then the selected object's section is brought back into sight.
    private void UpdateSource()
    {
        if (Source is not { } source)
        {
            return;
        }

        bool reloaded;
        _applyingToSource = true;
        try
        {
            source.ValidationOptions = _effectiveOptions;
            source.IsBehindEdits = _isTextStale;
            reloaded = source.Show(Document, _analysis);
        }
        finally
        {
            _applyingToSource = false;
        }

        if (reloaded)
        {
            ApplySelectionToSource(reveal: true);
        }
    }

    // The findings the unsaved changes brought. A new document has no saved state. The findings of the saved state are those of the last check without changes
    // (made at the open and after each save); when they cannot be that any more, because the file
    // was saved while the user went on editing or because the checks asked for differ, the saved
    // text is read and checked again.
    private IReadOnlyList<DocumentFinding> IntroducedByChanges(DocumentCheck check)
    {
        if (Document.IsNew)
        {
            return [];
        }

        string judgement = string.Join(
            '|',
            [_validationOptions.ToString(), check.Rules.Status.ToString(), check.Rules.ConfigurationPath ?? string.Empty,
                check.Rules.IsExcluded.ToString(), .. check.Rules.Changes.Select(c => c.ToString())]);
        if (!History.IsModified)
        {
            _saved = (judgement, check.DataSheet.DataSheet, check.Findings);
            return [];
        }

        // Another document takes the place of this one only by a save, which forgets the saved findings.
        if (_saved is not { } saved || saved.Judgement != judgement || !ReferenceEquals(saved.DataSheet, check.DataSheet.DataSheet))
        {
            if (_documents.ReadSavedState(Document) is not { } state)
            {
                return [];
            }

            IReadOnlyList<DocumentFinding> findings = DocumentChecker.CheckText(state, _documents, state.SourceText, _validationOptions, check.Rules, dataSheet: check.DataSheet).Findings;
            _saved = saved = (judgement, check.DataSheet.DataSheet, findings);
        }

        return FindingChanges.Introduced(check.Findings, saved.Findings);
    }

    private void UpdateSaveNotice(PendingText? pending)
    {
        string reason = pending?.Reason ?? string.Empty;
        _saveNotice = pending?.Error switch
        {
            null => _ => string.Empty,
            DeviceDocumentError.UnencodableText => l => l.Format("Problems_CannotSave", l.Format("Problems_CannotSaveCharacter", reason)),
            DeviceDocumentError.SourceTextMissing => l => l.Format("Problems_CannotSave", l["Problems_CannotSaveNoSource"]),
            _ => l => l.Format("Problems_CannotSave", reason),
        };
        SaveNotice = _saveNotice(_localizer);
    }

    // Hands every entry the findings that belong to it, and the areas their sums, in place: the
    // tree is not rebuilt, so selection and expansion stay. Each finding is resolved to its entry
    // once; a finding of a sub-object the document lacks belongs to the object, one of an object
    // the document lacks to nothing.
    private void ApplyFindings()
    {
        Dictionary<ObjectEntryViewModel, List<ValidationIssueViewModel>> perEntry = [];
        foreach (ValidationIssueViewModel issue in Issues)
        {
            if (issue.ObjectIndex is not { } index)
            {
                continue;
            }

            if (!_byAddress.TryGetValue((index, issue.SubIndex), out ObjectEntryViewModel? entry)
                && !(issue.SubIndex is not null && _byAddress.TryGetValue((index, null), out entry)))
            {
                continue;
            }

            Add(entry);
            if (entry.Parent is { } parent)
            {
                Add(parent);
            }

            void Add(ObjectEntryViewModel target)
            {
                if (!perEntry.TryGetValue(target, out List<ValidationIssueViewModel>? list))
                {
                    perEntry[target] = list = [];
                }

                list.Add(issue);
            }
        }

        foreach (ObjectEntryViewModel entry in _entries)
        {
            entry.SetFindings(perEntry.TryGetValue(entry, out List<ValidationIssueViewModel>? found) ? found : []);
        }

        Pdos?.LinkObjects();
        Srdos?.LinkObjects();
        foreach (ObjectAreaViewModel area in Areas.OfType<ObjectAreaViewModel>())
        {
            UpdateAreaFindings(area);
        }

        OnPropertyChanged(nameof(SelectedEntryIssues));
        OnPropertyChanged(nameof(HasSelectedEntryIssues));
        OnPropertyChanged(nameof(ShowEntryFindings));
        Filter.UpdateFindings();
        if (Filter.FindingsOnly)
        {
            // The filter keeps other entries now.
            Refresh();
        }
    }

    private void UpdateAreaFindings(ObjectAreaViewModel area)
        => area.SetFindingCounts(
            area.Children.OfType<ObjectEntryViewModel>().Sum(o => o.ErrorCount),
            area.Children.OfType<ObjectEntryViewModel>().Sum(o => o.WarningCount),
            _localizer);

    /// <summary>
    /// Chooses a finding from the details of an object: shows its card and goes to its object and
    /// line, also when it is the finding that is chosen already.
    /// </summary>
    /// <param name="issue">The finding.</param>
    [RelayCommand]
    public void ChooseIssue(ValidationIssueViewModel? issue)
    {
        if (issue is null)
        {
            return;
        }

        if (ReferenceEquals(SelectedIssue, issue))
        {
            GoToIssue(issue);
        }
        else
        {
            SelectedIssue = issue;
        }
    }

    /// <summary>
    /// Selects <paramref name="entry"/> in the tree and the table. An entry the search or the
    /// filter hides would be selected without being seen, so the one that hides it is cleared
    /// first (the search text, the filter, or both); one that is shown is left alone. What is
    /// shown differs: the table lists only matching rows, the tree also shows the sub-objects of
    /// an object it shows.
    /// </summary>
    /// <returns><see langword="false"/> when the entry is not part of this document.</returns>
    public bool GoTo(ObjectEntryViewModel entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (!_entries.Contains(entry))
        {
            return false;
        }

        ObjectEntryViewModel top = entry.Parent ?? entry;
        if (!IsInSight(entry))
        {
            if (!entry.MatchesAlone(ObjectQuery.Parse(SearchText)))
            {
                SearchText = string.Empty;
            }

            if (!Filter.Matches(entry))
            {
                Filter.ClearCommand.Execute(null);
            }
        }

        // The area may have been collapsed by hand.
        foreach (ObjectAreaViewModel area in Areas.OfType<ObjectAreaViewModel>().Where(a => a.Children.Contains(top)))
        {
            area.IsExpanded = true;
        }

        SelectedNode = entry;
        // Going to an entry selects it alone, also when it was one of several.
        SetSelectedRows(PrimaryRow());
        RevealRequested?.Invoke(this, entry);
        return true;
    }

    /// <summary>Selects the object or sub-object at the given address, if the document has it.</summary>
    /// <returns><see langword="false"/> when it has not.</returns>
    public bool GoTo(ushort index, byte? subIndex)
        => _entries.FirstOrDefault(e => e.Index == index && e.SubIndex == subIndex) is { } entry && GoTo(entry);

    /// <summary>Selects the finding after the current one, wrapping around; does nothing without findings.</summary>
    public void SelectNextIssue() => StepIssue(1);

    /// <summary>Selects the finding before the current one, wrapping around; does nothing without findings.</summary>
    public void SelectPreviousIssue() => StepIssue(-1);

    private void StepIssue(int step)
    {
        IReadOnlyList<ValidationIssueViewModel> shown = VisibleIssues;
        if (shown.Count == 0)
        {
            return;
        }

        int current = SelectedIssue is null ? -1 : IndexOf(shown, SelectedIssue);
        int target = current < 0
            ? (step > 0 ? 0 : shown.Count - 1)
            : (current + step + shown.Count) % shown.Count;

        if (ReferenceEquals(SelectedIssue, shown[target]))
        {
            // The only finding: the user may have selected something else since, so go there again.
            GoToIssue(shown[target]);
        }
        else
        {
            SelectedIssue = shown[target];
        }
    }

    private static int IndexOf(IReadOnlyList<ValidationIssueViewModel> list, ValidationIssueViewModel item)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Selects the object of the selected finding again; the user may have moved elsewhere since
    /// the finding was selected.
    /// </summary>
    public void GoToSelectedIssue() => GoToIssue(SelectedIssue);

    /// <summary>
    /// Turns the source on if it is off and brings the selected finding's line into sight. Not
    /// possible for a finding without a line, and for formats whose text has no raw findings.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanShowIssueInSource))]
    public void ShowIssueInSource()
    {
        // After an edit of a large file its lines may be those of before the edit.
        if (_isUnchecked && SelectedIssue is { Finding: var earlier })
        {
            EnsureChecked();
            DocumentFinding? now = FindingChanges.Counterpart(Issues.Select(i => i.Finding), earlier);
            SelectedIssue = Issues.FirstOrDefault(i => ReferenceEquals(i.Finding, now));
        }

        if (SelectedIssue is not { Line: { } line })
        {
            return;
        }

        if (!ShowSource)
        {
            // Turning it on reveals the selected object; the finding's own line follows below.
            ShowSource = true;
        }

        RevealInSource(source => source.RevealLine(line));
    }

    // The line becomes the chosen one without the selection of its object.
    private void RevealInSource(Action<SourceViewModel> reveal)
    {
        if (Source is { } source)
        {
            _applyingToSource = true;
            try
            {
                reveal(source);
            }
            finally
            {
                _applyingToSource = false;
            }
        }
    }

    private bool CanShowIssueInSource() => SelectedIssue is { HasLine: true };

    /// <summary>Puts the selected finding on the clipboard as text: code, location, line, message and reference, one on each line.</summary>
    [RelayCommand(CanExecute = nameof(CanCopyIssue))]
    public Task CopyIssueAsync() => SelectedIssue is { } issue ? _clipboard.SetTextAsync(issue.ToClipboardText()) : Task.CompletedTask;

    private bool CanCopyIssue() => SelectedIssue is not null;

    /// <summary>Closes the finding card: the selection of findings is cleared; the object stays selected.</summary>
    [RelayCommand]
    public void DismissIssue() => SelectedIssue = null;

    partial void OnSelectedIssueChanged(ValidationIssueViewModel? value)
    {
        ShowIssueInSourceCommand.NotifyCanExecuteChanged();
        CopyIssueCommand.NotifyCanExecuteChanged();
        if (!_rebuildingProblems)
        {
            GoToIssue(value);
        }
    }

    partial void OnSelectedGroupingChanged(ProblemGroupingOptionViewModel value) => RebuildProblems();

    partial void OnShowErrorsChanged(bool value) => FilterChanged();

    partial void OnShowWarningsChanged(bool value) => FilterChanged();

    partial void OnProblemFilterTextChanged(string value) => FilterChanged();

    private void FilterChanged()
    {
        OnPropertyChanged(nameof(IsProblemFilterActive));
        RebuildProblems();
    }

    // The rows of the panel: the findings that pass the filter, grouped. The chosen finding stays
    // chosen while it is among the findings, even when the filter hides it in the panel — it may
    // have been chosen from the details of an object — and without a navigation: the user did not
    // choose it again.
    private void RebuildProblems()
    {
        ValidationIssueViewModel[] passing = [.. Issues.Where(i => ProblemList.Matches(i, ShowErrors, ShowWarnings, ProblemFilterText))];
        Dictionary<ushort, string> names = _objects.ToDictionary(o => o.Index, o => o.Name);
        IReadOnlyList<ProblemRowViewModel> rows = ProblemList.Arrange(passing, Grouping, _localizer, i => names.GetValueOrDefault(i));
        ValidationIssueViewModel[] visible = [.. rows.OfType<ValidationIssueViewModel>()];
        VisibleIssues = visible;

        ValidationIssueViewModel? kept = SelectedIssue is { } chosen && IndexOf(Issues, chosen) >= 0 ? chosen : null;
        _rebuildingProblems = true;
        try
        {
            Problems = rows;
            SelectedIssue = kept;
        }
        finally
        {
            _rebuildingProblems = false;
        }

        // A list that gets new rows drops its selection; this makes it ask for the row again.
        OnPropertyChanged(nameof(PanelSelectedIssue));
        UpdateIssueSummary();
    }

    // Set while the object of a chosen finding is being selected: that selection is the finding's own.
    private bool _goingToIssue;

    private void GoToIssue(ValidationIssueViewModel? issue)
    {
        if (issue is null)
        {
            return;
        }

        IssueChosen?.Invoke(this, issue);

        if (issue.ObjectIndex is { } index)
        {
            // A sub-object the document does not have (the finding may be about its absence) falls back to its object.
            _goingToIssue = true;
            try
            {
                _ = GoTo(index, issue.SubIndex) || (issue.SubIndex is not null && GoTo(index, null));
            }
            finally
            {
                _goingToIssue = false;
            }
        }

        // The finding's own line, when the text is in sight; a finding of no object still shows where it is.
        if (issue.Line is { } line && ShowSource)
        {
            RevealInSource(source => source.RevealLine(line));
        }
    }

    /// <summary>
    /// The document was written to a file: the same model, now with a path. The tree, the selection
    /// and the search stay as they are.
    /// </summary>
    /// <param name="saved">The document that now belongs to the file.</param>
    /// <param name="point">
    /// The point of the history the written text was made at, taken before the file was written;
    /// the current position when omitted. The user may have gone on editing while the file was written.
    /// </param>
    internal void Saved(DeviceDocument saved, EditPoint? point = null)
    {
        Document = saved;
        History.MarkClean(point);
        OnPropertyChanged(nameof(CanCheckTargets));
        if (ShowTargets && !CanCheckTargets)
        {
            Pane = IsTableView ? DocumentPane.None : DocumentPane.Overview;
        }

        RefreshTargetCheck();
        ReloadIdentity();

        // The format can be another one now (a new EDS saved as XDD), and with it what can be edited.
        ReloadEditors();

        // A save changes what the file says about itself. While a text box of the cards is open
        // (typed into while the file was written) the cards stay and show their new values:
        // replacing them would take the box away. The rows of [FileInfo] that a save can bring are
        // there from the start, hidden while they are empty.
        if (_cardFields.IsEditing)
        {
            RefreshSections();
        }
        else
        {
            Sections = FileSectionBuilder.Build(saved, _cardFields, _localizer);
        }

        // What the pane shows is the file now, not the preview of it, and so are the lines of the
        // findings, and their saved state is this one.
        _pending = null;
        _saved = null;
        Validate();
    }

    /// <summary>Renders the translated parts again after the language changed.</summary>
    internal void Relocalize()
    {
        foreach (ObjectAreaViewModel area in Areas.OfType<ObjectAreaViewModel>())
        {
            area.Title = _localizer[area.TitleKey];
        }

        foreach (ObjectTableColumnViewModel column in Columns)
        {
            column.Relocalize(_localizer);
        }

        _cardFields.Relocalize();
        RefreshSections();
        Conversion?.Relocalize();
        OnPropertyChanged(nameof(ConvertText));

        foreach (ObjectEntryViewModel entry in _objects)
        {
            entry.Relocalize();
        }

        foreach (ObjectAreaViewModel area in Areas.OfType<ObjectAreaViewModel>())
        {
            area.RelocalizeFindings(_localizer);
        }

        Filter.Relocalize(_localizer);
        ReloadSelection();
        MultiSelection.RelocalizeFields();
        StructureForm?.Relocalize();
        Source?.Relocalize();
        ProfileObjects?.Render();
        NodeIds?.Render();
        UpdateNodeIdWarning();
        Pdos?.Reload();
        ReloadSrdos();
        CanIds?.Relocalize();
        ReloadIdentity();
        UpdateRowSummary();

        foreach (ValidationIssueViewModel issue in Issues)
        {
            issue.Relocalize(_localizer);
        }

        foreach (ProblemGroupingOptionViewModel choice in GroupingChoices)
        {
            choice.Relocalize(_localizer);
        }

        ProfileTooltip = _profileTip(_localizer);
        ProjectRulesState.Relocalize();
        DataSheetState.Relocalize();
        RefreshTargetCheck();
        SaveNotice = _saveNotice(_localizer);

        // The headers of the groups are made again, in the new language.
        RebuildProblems();
    }

    partial void OnSearchTextChanged(string value)
    {
        Refresh();
        ExpandAddressed();
    }

    // A sub-object asked for by its address must be seen in the tree too: its object opens. Also when
    // a filter that hid it is taken away later.
    private void ExpandAddressed()
    {
        ObjectQuery search = ObjectQuery.Parse(SearchText);
        if (search.HasSubIndex)
        {
            foreach (ObjectEntryViewModel row in Rows.Where(r => r.IsSubObject && search.AddressRank(r.Index, r.SubIndex) is not null))
            {
                row.Parent!.IsExpanded = true;
            }
        }
    }

    partial void OnSelectedNodeChanging(ObjectTreeNodeViewModel? value)
    {
        // A text box that stays open on an entry the user has left would be there when they come back.
        // What was typed is applied, as when the text box loses the focus; an invalid text is dropped.
        if (SelectedEntry is { IsEditing: true } leaving && !ReferenceEquals(leaving, value) && !leaving.CommitEditing())
        {
            leaving.CancelEditing();
        }

        // While rows are being selected they are in place already: SelectRows has seen to the text box.
        // A refresh is no going on to another entry; if it hides rows, what was typed for them is dropped.
        if (!_selectingRows && !_refreshing)
        {
            MultiSelection.LeaveValue();
        }
    }

    partial void OnSelectedNodeChanged(ObjectTreeNodeViewModel? value)
    {
        // Whoever selects it, an entry that is not shown is not selected.
        if (value is ObjectEntryViewModel unseen && !IsInSight(unseen))
        {
            SelectedNode = null;
            return;
        }

        // A sub-object chosen in the table must be visible in the tree as well.
        if (value is ObjectEntryViewModel { Parent: { } parent })
        {
            parent.IsExpanded = true;
        }

        // A selection made anywhere else than among the table's rows is of one entry. A refresh
        // takes the selection away and puts it back; the rows are dealt with after it.
        if (!_refreshing && !_selectingRows)
        {
            SetSelectedRows(PrimaryRow());
        }

        // The card of a finding stands above the details of its object or sub-object. Going on to
        // another one takes it away: it would otherwise head details it does not belong to.
        if (!_refreshing && !_goingToIssue && value is ObjectEntryViewModel entry
            && SelectedIssue is { } chosen && !HeadsDetailsOf(chosen, entry))
        {
            SelectedIssue = null;
        }

        if (!_refreshing)
        {
            ApplySelectionToSource(reveal: !_navigatingFromSource);
            Pdos?.Select(SelectedEntry?.Index, SelectedEntry?.SubIndex);
            ProfileObjects?.Select(SelectedEntry?.Index);
            NodeIds?.Select(SelectedEntry?.Index, SelectedEntry?.SubIndex);
            CanIds?.Select(SelectedEntry?.Index, SelectedEntry?.SubIndex);
            Srdos?.Select(SelectedEntry?.Index, SelectedEntry?.SubIndex);
            UpdateReferences();
        }
    }

    // A finding about a whole object belongs above each of its entries, one about a sub-object above
    // that one only. A sub-object the document lacks has its place at the object, as in ApplyFindings.
    private bool HeadsDetailsOf(ValidationIssueViewModel issue, ObjectEntryViewModel entry)
        => issue.ObjectIndex == entry.Index
            && (issue.SubIndex is not { } sub
                || entry.SubIndex == sub
                || (entry.SubIndex is null && !_byAddress.ContainsKey((entry.Index, sub))));

    // Object → source: the selected object's section is marked, and brought into sight unless the
    // selection came from a click in the pane, where the user is looking at it already.
    private void ApplySelectionToSource(bool reveal)
    {
        if (!ShowSource || Source is not { } source)
        {
            return;
        }

        _applyingToSource = true;
        try
        {
            if (SelectedEntry is { } entry)
            {
                source.Highlight(entry.Index, entry.SubIndex, reveal);
            }
            else
            {
                source.ClearHighlight();
            }
        }
        finally
        {
            _applyingToSource = false;
        }
    }

    private void OnSourcePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SourceViewModel.SelectedLine) && !_applyingToSource && sender is SourceViewModel source)
        {
            SelectObjectOfLine(source);
        }
    }

    // Source → object: a click on a line selects the object whose section contains it, with the
    // rules of every other navigation (GoTo). A line of no object only becomes the chosen line.
    private void SelectObjectOfLine(SourceViewModel source)
    {
        if (source.SelectedLine is not { } line || !source.TryGetObjectAt(line.Number, out SourceObject address))
        {
            return;
        }

        // A section of a sub-object the model does not have still belongs to its object.
        ObjectEntryViewModel? entry = _entries.FirstOrDefault(e => e.Index == address.Index && e.SubIndex == address.SubIndex)
            ?? (address.SubIndex is null ? null : _entries.FirstOrDefault(e => e.Index == address.Index && e.SubIndex is null));
        // A line of the primary entry still ends a selection of several rows: the source names one object.
        if (entry is null || (ReferenceEquals(SelectedEntry, entry) && !HasMultiSelection))
        {
            return;
        }

        _navigatingFromSource = true;
        try
        {
            GoTo(entry);
        }
        finally
        {
            _navigatingFromSource = false;
        }
    }

    // An entry is shown when it passes the search and the filter on its own. The table lists
    // exactly those; the tree shows an object when it, or one of its sub-objects, is among them.
    private bool Passes(ObjectEntryViewModel entry, ObjectQuery search) => entry.MatchesAlone(search) && Filter.Matches(entry);

    private void Refresh(bool keepCollapsedAreas = false)
    {
        HashSet<ObjectArea> collapsed = keepCollapsedAreas
            ? [.. Areas.OfType<ObjectAreaViewModel>().Where(a => !a.IsExpanded).Select(a => a.Area)]
            : [];
        // Clearing the tree takes the selection with it; it is put back when its object is still shown.
        ObjectEntryViewModel? selected = SelectedEntry;
        bool isPartOfAnUpdate = IsUpdatingEntries;
        IsUpdatingEntries = true;
        _refreshing = true;
        try
        {
            RefreshCore(selected);
            foreach (ObjectAreaViewModel area in Areas.OfType<ObjectAreaViewModel>().Where(a => collapsed.Contains(a.Area)))
            {
                area.IsExpanded = false;
            }
        }
        finally
        {
            _refreshing = false;
        }

        KeepSelectedRows();
        IsUpdatingEntries = isPartOfAnUpdate;
        CloseStructureFormOutOfSight();

        // The selection may have been dropped with the rows it was in; the pane follows, without scrolling.
        ApplySelectionToSource(reveal: false);
        UpdateReferences();
    }

    private void RefreshCore(ObjectEntryViewModel? selected)
    {
        ObjectQuery search = ObjectQuery.Parse(SearchText);
        HashSet<ObjectEntryViewModel> passing = [.. _entries.Where(e => Passes(e, search))];
        Rows = Sorted(passing);
        UpdateRowSummary();

        Areas.Clear();
        HashSet<ObjectEntryViewModel> shown = [.. passing.Select(e => e.Parent ?? e)];
        IEnumerable<IGrouping<ObjectArea, ObjectEntryViewModel>> groups = _objects
            .Where(shown.Contains)
            .GroupBy(e => e.Area)
            .OrderBy(g => g.Key);

        foreach (IGrouping<ObjectArea, ObjectEntryViewModel> group in groups)
        {
            var area = new ObjectAreaViewModel(group.Key, string.Empty);
            area.PropertyChanged += OnNodeFolded;
            area.Title = _localizer[area.TitleKey];
            foreach (ObjectEntryViewModel entry in group)
            {
                area.Children.Add(entry);
            }

            UpdateAreaFindings(area);
            Areas.Add(area);
        }

        IsTreeEmpty = Areas.Count == 0;
        // A removed entry is not there to stay selected, and neither is one that is not shown.
        SelectedNode = selected is not null && IsInSight(selected) ? selected : null;

        // A list that gets new rows drops its selection; this makes it ask for the row again.
        OnPropertyChanged(nameof(SelectedRow));
    }

    private IReadOnlyList<ObjectEntryViewModel> Sorted(IEnumerable<ObjectEntryViewModel> entries)
    {
        StringComparer text = StringComparer.OrdinalIgnoreCase;
        IOrderedEnumerable<ObjectEntryViewModel> ordered = SortColumn switch
        {
            ObjectTableColumn.SubIndex => By(e => e.SubIndex ?? -1),
            ObjectTableColumn.Name => By(e => e.Name, text),
            ObjectTableColumn.ObjectType => By(e => e.ObjectType, text),
            ObjectTableColumn.DataType => By(e => e.DataType, text),
            ObjectTableColumn.Access => By(e => e.Access, text),
            ObjectTableColumn.PdoMapping => By(e => e.PdoMapping),
            ObjectTableColumn.DefaultValue => By(e => e.DefaultValue ?? string.Empty, text),
            ObjectTableColumn.Value => By(e => e.Value ?? string.Empty, text),
            _ => By(e => e.Index),
        };

        // Entries that are equal in the sorted column stay in the order of the object dictionary.
        return [.. ordered.ThenBy(e => e.Index).ThenBy(e => e.SubIndex ?? -1)];

        IOrderedEnumerable<ObjectEntryViewModel> By<TKey>(Func<ObjectEntryViewModel, TKey> key, IComparer<TKey>? comparer = null)
            => SortDescending ? entries.OrderByDescending(key, comparer) : entries.OrderBy(key, comparer);
    }

    private void UpdateSortMarks()
    {
        foreach (ObjectTableColumnViewModel column in Columns)
        {
            column.IsAscending = column.Column == SortColumn && !SortDescending;
            column.IsDescending = column.Column == SortColumn && SortDescending;
        }
    }

    /// <summary>
    /// Describes the document's findings for a report: all of them, whatever the problems panel's
    /// filter shows, with what was checked.
    /// </summary>
    /// <param name="toolVersion">The version of the application, for the report's tool entry.</param>
    /// <param name="generatedAt">The time to stamp the report with.</param>
    public ValidationReport CreateReport(string toolVersion, DateTimeOffset generatedAt)
    {
        ArgumentNullException.ThrowIfNull(toolVersion);

        EnsureChecked();
        return ValidationReport.Create(
            Document,
            _validationOptions,
            [.. Issues.Select(i => i.ToReportFinding())],
            toolVersion,
            generatedAt,
            _projectRules,
            _dataSheet,
            _analysis.IsProfileReadable,
            _analysis.IsRuleReadable) with
        {
            IsUnsaved = HasUnsavedChanges,
        };
    }

    private void UpdateProfileChip()
    {
        ushort? profile = _analysis.Profile;
        // A file that names a profile always shows it: muted when it is not checked, so that "no
        // issues" is not read as "the profile is fine".
        ShowProfileChip = profile is not null;
        if (profile is not { } number)
        {
            ProfileText = string.Empty;
            _profileTip = _ => string.Empty;
            IsProfileUnchecked = false;
            ProfileTooltip = string.Empty;
            return;
        }

        bool known = DeviceProfiles.IsChecked(number);
        bool on = _validationOptions.CheckProfile;
        bool readable = _analysis.IsProfileReadable;
        ProfileText = $"CiA {number}";
        IsProfileUnchecked = !known || !on || !readable;
        _profileTip = !on
            ? l => l.Format("Problems_ProfileSwitchedOff", number)
            : !known
                ? l => l.Format("Problems_ProfileNotChecked", number)
                : readable
                    ? l => l.Format("Problems_ProfileChecked", number)
                    : l => l.Format("Problems_ProfileNotReadable", number);
        ProfileTooltip = _profileTip(_localizer);
    }

    private void UpdateRowSummary() => RowSummary = _localizer.Format("Table_Summary", Rows.Count, _entries.Count);

    private void UpdateIssueSummary()
    {
        if (_isUnchecked)
        {
            IssueSummary = _localizer["Issues_Checking"];
            return;
        }

        int errors = Issues.Count(i => i.IsError);
        int warnings = Issues.Count - errors;
        IssueSummary = Issues.Count == 0
            ? _analysis.Profile is { } profile && IsProfileUnchecked
                ? _localizer.Format("Issues_NoneProfileUnchecked", profile)
                : _localizer["Issues_None"]
            : IsProblemFilterActive
                ? _localizer.Format("Problems_SummaryFiltered", VisibleIssues.Count, Issues.Count, errors, warnings)
                : _localizer.Format("Issues_Summary", errors, warnings);

        if (Issues.Count(i => i.IsNewSinceSave) is var introduced and > 0)
        {
            IssueSummary = _localizer.Format("Problems_SummaryNew", IssueSummary, introduced);
        }
    }
}

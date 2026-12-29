using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>Where the "Find and replace" page looks.</summary>
public sealed partial class ReplaceScopeViewModel : ObservableObject
{
    private readonly Func<ILocalizer, string> _title;

    internal ReplaceScopeViewModel(Func<ILocalizer, string> title, params ObjectField[] fields) => (_title, Fields) = (title, fields);

    internal IReadOnlyList<ObjectField> Fields { get; }

    /// <summary>The name in the list.</summary>
    [ObservableProperty]
    public partial string Title { get; private set; } = string.Empty;

    /// <summary>The name, which is what the closed box says to a screen reader.</summary>
    public override string ToString() => Title;

    internal void Relocalize(ILocalizer localizer) => Title = _title(localizer);
}

/// <summary>One name or value that contains the text, with what it becomes.</summary>
public sealed partial class ReplaceHitViewModel : ObservableObject
{
    private readonly Action _chosen;
    private readonly Func<ILocalizer, string>? _refusal;
    private readonly ILocalizer _localizer;

    internal ReplaceHitViewModel(
        ObjectEntryViewModel entry, ObjectField field, string after, string? value, Func<ILocalizer, string>? refusal, Action chosen, ILocalizer localizer)
    {
        (Entry, Field, After, Value) = (entry, field, after, value);
        Before = entry.GetText(field)!;
        (_refusal, _chosen, _localizer) = (refusal, chosen, localizer);
        IsSelected = CanReplace;
    }

    internal ObjectEntryViewModel Entry { get; }

    internal ObjectField Field { get; }

    // What is stored; the text after the replacement as the check accepted it.
    internal string? Value { get; }

    /// <summary>The address, e.g. <c>0x1018:01</c>.</summary>
    public string Address => Entry.FullAddress;

    /// <summary>The attribute's name in the file, a protocol term.</summary>
    public string Keyword => ObjectFieldViewModel.KeywordOf(Field);

    /// <summary>The text as it is.</summary>
    public string Before { get; }

    /// <summary>The text after the replacement.</summary>
    public string After { get; }

    /// <summary>Whether the new text can be stored.</summary>
    public bool CanReplace => _refusal is null;

    /// <summary>Why the new text cannot be stored; empty when it can.</summary>
    public string RefusalText => _refusal?.Invoke(_localizer) ?? string.Empty;

    /// <summary><see langword="true"/> when <see cref="RefusalText"/> has something to show.</summary>
    public bool HasRefusal => _refusal is not null;

    /// <summary>What a screen reader says for the check box.</summary>
    public string AccessibleName => SpokenText.Join(Address, Keyword, $"{Before} → {After}", RefusalText);

    /// <summary>Whether it is to be replaced.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    internal void Relocalize()
    {
        OnPropertyChanged(nameof(RefusalText));
        OnPropertyChanged(nameof(AccessibleName));
    }

    partial void OnIsSelectedChanged(bool value) => _chosen();
}

/// <summary>
/// The "Find and replace" page: a text in the names and values of the document in front, everything
/// that would change, and a tick for each. What would not be a valid value is shown but left out.
/// </summary>
public sealed partial class ReplaceViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly DocumentViewModel _document;
    private readonly Action _close;

    // Rows are being filled or ticked together; the button follows once at the end.
    private bool _filling;

    internal ReplaceViewModel(ILocalizer localizer, DocumentViewModel document, Action close)
    {
        _localizer = localizer;
        _document = document;
        _close = close;
        SelectedRowCount = document.HasMultiSelection ? document.SelectedRows.Count : 0;

        // Whoever selected several rows means these.
        OnlySelectedRows = HasSelectedRows;

        // A name that was searched for is what is to be changed; an address stands in no name.
        ObjectQuery searched = ObjectQuery.Parse(document.SearchText);
        Find = searched.CanBeIndex ? string.Empty : searched.Text;

        ReplaceScopeViewModel[] ofConfiguration = document.Document.Configuration is null
            ? []
            : [new(l => l["Detail_Value"], ObjectField.Value), new(_ => ObjectDescriptions.DenotationKeyword, ObjectField.Denotation)];
        // References and file names are neither: a change there would break what they lead to.
        ObjectField[] everywhere =
        [
            ObjectField.Name, ObjectField.DefaultValue, ObjectField.LowLimit, ObjectField.HighLimit, ObjectField.Value,
            ObjectField.Denotation,
        ];
        Scopes =
        [
            new(l => l["Replace_InAll"], everywhere),
            new(l => l["Detail_Name"], ObjectField.Name),
            new(l => l["Detail_DefaultValue"], ObjectField.DefaultValue),
            new(l => l["Replace_InLimits"], ObjectField.LowLimit, ObjectField.HighLimit),
            .. ofConfiguration,
        ];
        foreach (ReplaceScopeViewModel scope in Scopes)
        {
            scope.Relocalize(localizer);
        }

        SelectedScope = Scopes[0];
        Search();
    }

    /// <summary>The heading, which names the document.</summary>
    public string Title => _localizer.Format("Replace_Title", _document.Title);

    /// <summary>The text to look for.</summary>
    [ObservableProperty]
    public partial string Find { get; set; } = string.Empty;

    /// <summary>What takes its place; empty takes it out.</summary>
    [ObservableProperty]
    public partial string With { get; set; } = string.Empty;

    /// <summary>Whether upper and lower case are told apart.</summary>
    [ObservableProperty]
    public partial bool MatchCase { get; set; }

    /// <summary>Whether only a name or value that is the text as a whole counts.</summary>
    [ObservableProperty]
    public partial bool WholeText { get; set; }

    /// <summary>Whether the text to look for is a regular expression.</summary>
    [ObservableProperty]
    public partial bool IsPattern { get; set; }

    /// <summary>Whether it is one that cannot be used; <see cref="SummaryText"/> says so.</summary>
    [ObservableProperty]
    public partial bool IsPatternInvalid { get; private set; }

    /// <summary>Which attributes can be searched.</summary>
    public IReadOnlyList<ReplaceScopeViewModel> Scopes { get; }

    /// <summary>The attributes that are searched.</summary>
    [ObservableProperty]
    public partial ReplaceScopeViewModel SelectedScope { get; set; }

    /// <summary>How many rows of the table were selected when the page was opened; 0 unless there were several.</summary>
    public int SelectedRowCount { get; }

    /// <summary>Whether several rows were selected, so that the search can be limited to them.</summary>
    public bool HasSelectedRows => SelectedRowCount > 0;

    /// <summary>The label of the choice to search the selected rows only.</summary>
    public string OnlySelectedText => _localizer.Format("Replace_OnlySelected", SelectedRowCount);

    /// <summary>Whether only the selected rows are searched.</summary>
    [ObservableProperty]
    public partial bool OnlySelectedRows { get; set; }

    /// <summary>What was found, by index and sub-index.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SelectAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(SelectNoneCommand))]
    public partial IReadOnlyList<ReplaceHitViewModel> Hits { get; private set; } = [];

    /// <summary>What the list says: how many were found, that there is nothing, or that the regular expression is not valid.</summary>
    public string SummaryText
    {
        get
        {
            int refused = Hits.Count(h => !h.CanReplace);
            return Find.Length == 0 ? _localizer["Replace_Hint"]
                : IsPatternInvalid ? _localizer["Replace_PatternInvalid"]
                : Hits.Count == 0 ? _localizer["Replace_NothingFound"]
                : refused > 0 ? _localizer.Format("Replace_FoundRefused", Hits.Count, refused)
                : _localizer.Format("Replace_Found", Hits.Count);
        }
    }

    /// <summary>The label of the button that replaces, with the number of ticked places.</summary>
    public string SubmitText => _localizer.Format("Replace_Submit", Hits.Count(h => h.IsSelected));

    /// <summary>Searches again after every change of the document from now on, until <see cref="Unfollow"/>.</summary>
    internal void Follow() => _document.History.Applied += OnDocumentChanged;

    /// <summary>The page is closed.</summary>
    internal void Unfollow() => _document.History.Applied -= OnDocumentChanged;

    // What was unticked stays so.
    private void OnDocumentChanged(object? sender, EditAppliedEventArgs e)
    {
        HashSet<(string, ObjectField)> left = [.. Hits.Where(h => h.CanReplace && !h.IsSelected).Select(h => (h.Address, h.Field))];
        Search();
        _filling = true;
        foreach (ReplaceHitViewModel hit in Hits.Where(h => left.Contains((h.Address, h.Field))))
        {
            hit.IsSelected = false;
        }

        _filling = false;
        OnChosen();
    }

    internal void Relocalize()
    {
        foreach (ReplaceScopeViewModel scope in Scopes)
        {
            scope.Relocalize(_localizer);
        }

        foreach (ReplaceHitViewModel hit in Hits)
        {
            hit.Relocalize();
        }

        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(OnlySelectedText));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(SubmitText));
    }

    partial void OnFindChanged(string value) => Search();

    partial void OnWithChanged(string value) => Search();

    partial void OnMatchCaseChanged(bool value) => Search();

    partial void OnWholeTextChanged(bool value) => Search();

    partial void OnIsPatternChanged(bool value) => Search();

    partial void OnOnlySelectedRowsChanged(bool value) => Search();

    partial void OnSelectedScopeChanged(ReplaceScopeViewModel value) => Search();

    private void Search()
    {
        // Not before the constructor is done, and not while a list that is being rebuilt has no selection.
        if (SelectedScope is not { } scope)
        {
            return;
        }

        var replacement = new TextReplacement(Find, With, MatchCase, WholeText, IsPattern);
        IsPatternInvalid = replacement.IsInvalid;
        _filling = true;
        Hits = [.. _document.EntriesToReplaceIn(OnlySelectedRows).SelectMany(entry => scope.Fields.Select(field => HitIn(entry, field, replacement)).OfType<ReplaceHitViewModel>())];
        _filling = false;
        OnPropertyChanged(nameof(SummaryText));
        OnChosen();
    }

    private ReplaceHitViewModel? HitIn(ObjectEntryViewModel entry, ObjectField field, TextReplacement replacement)
    {
        string? before = entry.GetText(field);
        if (replacement.In(before) is not { } after || after == before || !entry.CanEdit(field))
        {
            return null;
        }

        Func<ILocalizer, string>? refusal = ObjectFieldViewModel.Check(field, after, entry.DataTypeIndex, out string? value);
        return refusal is null && value == before ? null : new ReplaceHitViewModel(entry, field, after, value, refusal, OnChosen, _localizer);
    }

    [RelayCommand(CanExecute = nameof(HasReplaceable))]
    private void SelectAll() => Tick(true);

    [RelayCommand(CanExecute = nameof(HasReplaceable))]
    private void SelectNone() => Tick(false);

    private bool HasReplaceable() => Hits.Any(h => h.CanReplace);

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Replace()
    {
        ReplaceHitViewModel[] chosen = [.. Hits.Where(h => h.IsSelected)];
        (string find, string with) = (Find, With);
        _close();
        _document.Replace(chosen, find, with);
    }

    private bool HasSelection() => Hits.Any(h => h.IsSelected);

    [RelayCommand]
    private void Cancel() => _close();

    private void Tick(bool selected)
    {
        _filling = true;
        foreach (ReplaceHitViewModel hit in Hits.Where(h => h.CanReplace))
        {
            hit.IsSelected = selected;
        }

        _filling = false;
        OnChosen();
    }

    private void OnChosen()
    {
        if (!_filling)
        {
            OnPropertyChanged(nameof(SubmitText));
            ReplaceCommand.NotifyCanExecuteChanged();
        }
    }
}

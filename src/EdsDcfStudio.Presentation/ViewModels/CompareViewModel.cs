using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The comparison view: two sides, each an open document or a file, and what differs between them.
/// The result follows the choice of the sides; it is made again when the view comes to the front,
/// because the documents may have been edited meanwhile.
/// </summary>
public sealed partial class CompareViewModel : ObservableObject
{
    private readonly ObservableCollection<DocumentViewModel> _open;
    private readonly IDeviceDocumentService _documents;
    private readonly IFilePickerService _filePicker;
    private readonly ILocalizer _localizer;
    private readonly Func<CompareSourceViewModel, ComparisonEntry, Task> _show;
    private readonly Func<string, Task<DocumentViewModel?>> _edit;
    private readonly Action<Func<ILocalizer, string>> _report;
    private IReadOnlyList<ComparisonEntry> _entries = [];
    private CompatibilityAssessment? _assessment;
    private Func<ILocalizer, string>? _error;
    private string[] _noteKeys = [];
    private (ComparedDocument Left, ComparedDocument Right)? _compared;
    private IReadOnlySet<ushort> _safetyObjects = new HashSet<ushort>();

    // True while the list of sources is rebuilt or both sides change: a list that loses its
    // selected item hands an empty choice back, which is not the user's.
    private bool _arranging;

    // Counts the comparisons that were started: one that ends after a newer one began is dropped.
    private int _runs;

    /// <summary>Creates the view.</summary>
    /// <param name="open">The open documents, which are offered on both sides.</param>
    /// <param name="documents">Reads the files that are not open.</param>
    /// <param name="filePicker">Asks for a file.</param>
    /// <param name="localizer">Renders the texts.</param>
    /// <param name="show">Shows an object of one side in its document.</param>
    /// <param name="edit">Opens a file as a document, so that it can be changed, and stays in this view.</param>
    /// <param name="report">Says something in the status line.</param>
    public CompareViewModel(
        ObservableCollection<DocumentViewModel> open,
        IDeviceDocumentService documents,
        IFilePickerService filePicker,
        ILocalizer localizer,
        Func<CompareSourceViewModel, ComparisonEntry, Task> show,
        Func<string, Task<DocumentViewModel?>> edit,
        Action<Func<ILocalizer, string>> report)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(filePicker);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(show);
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentNullException.ThrowIfNull(report);

        _open = open;
        _documents = documents;
        _filePicker = filePicker;
        _localizer = localizer;
        _show = show;
        _edit = edit;
        _report = report;
        SummaryText = string.Empty;
        ErrorText = string.Empty;
        NoteText = string.Empty;
        CompatibilityText = string.Empty;
        Configurations.Add(new RatedConfigurationViewModel(null, localizer));
        SelectedConfiguration = Configurations[0];
        foreach (DocumentViewModel document in open)
        {
            Sources.Add(new CompareSourceViewModel(document, documents));
        }

        open.CollectionChanged += (_, _) => FollowOpenDocuments();
    }

    /// <summary>What both sides offer: the open documents and the files that were chosen.</summary>
    public ObservableCollection<CompareSourceViewModel> Sources { get; } = [];

    /// <summary>The left side, usually the older file.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSides))]
    [NotifyPropertyChangedFor(nameof(HasAnySide))]
    [NotifyCanExecuteChangedFor(nameof(SwapCommand))]
    [NotifyCanExecuteChangedFor(nameof(CompareAgainCommand))]
    public partial CompareSourceViewModel? Left { get; set; }

    /// <summary>The right side.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSides))]
    [NotifyPropertyChangedFor(nameof(HasAnySide))]
    [NotifyCanExecuteChangedFor(nameof(SwapCommand))]
    [NotifyCanExecuteChangedFor(nameof(CompareAgainCommand))]
    public partial CompareSourceViewModel? Right { get; set; }

    /// <summary><see langword="true"/> when both sides are chosen.</summary>
    public bool HasSides => Left is not null && Right is not null;

    /// <summary><see langword="true"/> when there is a side to clear.</summary>
    public bool HasAnySide => Left is not null || Right is not null;

    /// <summary>The comparison that runs, or the last one; ends when its result shows.</summary>
    public Task Running { get; private set; } = Task.CompletedTask;

    /// <summary>The differences the filter lets through.</summary>
    public ReplaceableCollection<ComparisonRowViewModel> Rows { get; } = [];

    /// <summary>The chosen row; Enter shows it in its document.</summary>
    [ObservableProperty]
    public partial ComparisonRowViewModel? SelectedRow { get; set; }

    /// <summary>Show differences of values.</summary>
    [ObservableProperty]
    public partial bool ShowValues { get; set; } = true;

    /// <summary>Show differences of structure: objects, types, access, capabilities.</summary>
    [ObservableProperty]
    public partial bool ShowStructure { get; set; } = true;

    /// <summary>Show differences of descriptive text: names, file information, comments.</summary>
    [ObservableProperty]
    public partial bool ShowDescriptions { get; set; } = true;

    /// <summary>Show only the safety-relevant objects of the two sides; the button is there when one has any.</summary>
    [ObservableProperty]
    public partial bool ShowSafetyOnly { get; set; }

    /// <summary>Whether one of the two sides has SRDOs or objects for them.</summary>
    public bool HasSafetyObjects => _safetyObjects.Count > 0;

    /// <summary>Rate what the differences mean when the right document replaces the left one, the most severe first.</summary>
    [ObservableProperty]
    public partial bool RateCompatibility { get; set; }

    /// <summary>The verdict and how many differences of each rating there are, whatever the filter shows; empty without a rating.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCompatibility))]
    public partial string CompatibilityText { get; private set; }

    /// <summary><see langword="true"/> when the result is rated.</summary>
    public bool HasCompatibility => CompatibilityText.Length > 0;

    /// <summary><see langword="true"/> when a difference breaks something that worked.</summary>
    [ObservableProperty]
    public partial bool IsIncompatible { get; private set; }

    /// <summary>A result is there: the two sides were compared.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPrompt))]
    [NotifyPropertyChangedFor(nameof(ShowSame))]
    [NotifyPropertyChangedFor(nameof(ShowNoMatches))]
    public partial bool HasResult { get; private set; }

    /// <summary>"Only left: 1 · Only right: 2 · Changed: 5", of the rows that show.</summary>
    [ObservableProperty]
    public partial string SummaryText { get; private set; }

    /// <summary>Why there is no result; empty when nothing failed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    [NotifyPropertyChangedFor(nameof(ShowPrompt))]
    public partial string ErrorText { get; private set; }

    /// <summary>What a comparison of two different formats leaves out; empty for two files of one format.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    public partial string NoteText { get; private set; }

    /// <summary><see langword="true"/> when the comparison failed.</summary>
    public bool HasError => ErrorText.Length > 0;

    /// <summary><see langword="true"/> when <see cref="NoteText"/> says something.</summary>
    public bool HasNote => NoteText.Length > 0;

    /// <summary><see langword="true"/> while a side is still to be chosen.</summary>
    public bool ShowPrompt => !HasResult && !HasError && !HasSides;

    /// <summary><see langword="true"/> when the two sides say the same.</summary>
    public bool ShowSame => HasResult && _entries.Count == 0;

    /// <summary><see langword="true"/> when there are differences but the filter leaves none.</summary>
    public bool ShowNoMatches => HasResult && _entries.Count > 0 && Rows.Count == 0;

    /// <summary>
    /// The view came to the front. Without any side yet it starts with the document in front on the
    /// right and, when exactly one other is open, that one on the left. Then it compares, again if
    /// it did before.
    /// </summary>
    /// <param name="inFront">The document in front in the documents view.</param>
    /// <returns>A task that ends when the result shows.</returns>
    internal Task EnterAsync(DocumentViewModel? inFront)
    {
        if (!HasAnySide && inFront is not null)
        {
            Arrange(() =>
            {
                Right = Sources.FirstOrDefault(s => ReferenceEquals(s.Document, inFront));
                CompareSourceViewModel[] others = [.. Sources.Where(s => s.Document is not null && !ReferenceEquals(s, Right))];
                Left = others.Length == 1 ? others[0] : null;
            });
        }

        return CompareAsync();
    }

    /// <summary>
    /// Gets ready to compare a document with another file. A comparison it is part of stays; any other
    /// one makes room, and <see cref="EnterAsync"/> puts the document in place.
    /// </summary>
    /// <param name="document">An open document.</param>
    internal void Prepare(DocumentViewModel document)
    {
        if (!ReferenceEquals(Left?.Document, document) && !ReferenceEquals(Right?.Document, document))
        {
            Arrange(() => Left = Right = null);
        }
    }

    /// <summary>
    /// Gets ready to compare the safety configuration of a document: it goes to the right unless it is on
    /// a side already, and only the safety-relevant objects show. Compares when the view comes to the front.
    /// </summary>
    /// <param name="document">An open document.</param>
    internal void PrepareSafety(DocumentViewModel document)
    {
        ShowSafetyOnly = true;
        if (HasAnySide && !ReferenceEquals(Left?.Document, document) && !ReferenceEquals(Right?.Document, document))
        {
            CompareSourceViewModel? right = Sources.FirstOrDefault(s => ReferenceEquals(s.Document, document));
            Arrange(() => Right = right);
        }
    }

    /// <summary>Puts two files on the sides, without opening them as documents.</summary>
    /// <param name="left">The full path for the left side; <see langword="null"/> leaves it to be chosen.</param>
    /// <param name="right">The full path for the right side; <see langword="null"/> leaves it to be chosen.</param>
    /// <returns>A task that ends when the result shows.</returns>
    internal Task CompareFilesAsync(string? left, string? right)
    {
        Arrange(() =>
        {
            Left = left is null ? null : SourceFor(left);
            Right = right is null ? null : SourceFor(right);
        });
        return CompareAsync();
    }

    /// <summary>The report on the comparison that shows, with the differences the filter lets through.</summary>
    /// <param name="toolVersion">The version of the application.</param>
    /// <param name="generatedAt">The time to stamp the report with.</param>
    /// <returns>The report; <see langword="null"/> without a result.</returns>
    internal ComparisonReport? CreateReport(string toolVersion, DateTimeOffset generatedAt)
        => HasResult && _compared is var (left, right)
            ? new ComparisonReport(left, right, _entries, Filter, ValidationReport.DefaultToolName, toolVersion, generatedAt, _assessment)
            {
                RatedFor = Rated.Path,
                Configurations = CanRateConfigurations
                    ? [.. Configurations.Select(c => c.ForReport()).OfType<RatedConfiguration>()]
                    : [],
            }
            : null;

    private ComparisonFilter Filter => new(ShowValues, ShowStructure, ShowDescriptions, ShowSafetyOnly && HasSafetyObjects ? _safetyObjects : null);

    /// <summary>Gives up both sides and the files that were chosen for them.</summary>
    internal void Clear()
    {
        Arrange(() =>
        {
            Left = null;
            Right = null;
            foreach (CompareSourceViewModel file in Sources.Where(s => s.Document is null).ToArray())
            {
                Sources.Remove(file);
            }
        });
        SelectedConfiguration = Configurations[0];
        foreach (RatedConfigurationViewModel configuration in Configurations.Where(c => c.IsFile).ToArray())
        {
            Configurations.Remove(configuration);
        }

        _ = CompareAsync();
    }

    /// <summary>Exchanges the sides.</summary>
    [RelayCommand(CanExecute = nameof(HasAnySide))]
    private Task SwapAsync()
    {
        Arrange(() => (Left, Right) = (Right, Left));
        return CompareAsync();
    }

    /// <summary>Compares again, reading the files that are not open once more.</summary>
    [RelayCommand(CanExecute = nameof(HasSides))]
    private Task CompareAgainAsync() => CompareAsync();

    /// <summary>Asks for a file for the left side.</summary>
    [RelayCommand]
    private async Task ChooseLeftFileAsync()
    {
        if (await PickAsync() is { } source)
        {
            Left = source;
            await Running;
        }
    }

    /// <summary>Asks for a file for the right side.</summary>
    [RelayCommand]
    private async Task ChooseRightFileAsync()
    {
        if (await PickAsync() is { } source)
        {
            Right = source;
            await Running;
        }
    }

    /// <summary>
    /// Shows the object of <paramref name="row"/> (the chosen row when none is given) in its
    /// document: the right one, or the left one for an object only that has.
    /// </summary>
    [RelayCommand]
    private async Task ShowRowAsync(ComparisonRowViewModel? row)
    {
        if ((row ?? SelectedRow) is { IsObject: true } chosen && (chosen.IsRemoved ? Left : Right) is { } side)
        {
            await _show(side, chosen.Entry);
        }
    }

    partial void OnLeftChanged(CompareSourceViewModel? value) => OnSideChanged();

    partial void OnRightChanged(CompareSourceViewModel? value) => OnSideChanged();

    partial void OnShowValuesChanged(bool value) => ApplyFilter();

    partial void OnShowStructureChanged(bool value) => ApplyFilter();

    partial void OnShowDescriptionsChanged(bool value) => ApplyFilter();

    partial void OnShowSafetyOnlyChanged(bool value) => ApplyFilter();

    // The documents may have been edited since they were compared, so both are done again.
    partial void OnRateCompatibilityChanged(bool value) => _ = CompareAsync();

    private void OnSideChanged()
    {
        if (!_arranging)
        {
            _ = CompareAsync();
        }
    }

    private void Arrange(Action change)
    {
        _arranging = true;
        try
        {
            change();
        }
        finally
        {
            _arranging = false;
        }
    }

    private async Task<CompareSourceViewModel?> PickAsync()
    {
        if (await _filePicker.PickDeviceDescriptionAsync() is not { } path)
        {
            return null;
        }

        return SourceFor(Path.GetFullPath(path));
    }

    private CompareSourceViewModel SourceFor(string fullPath)
    {
        if (Sources.FirstOrDefault(s => s.IsFile(fullPath) || IsOpenAt(s, fullPath)) is { } known)
        {
            return known;
        }

        var source = new CompareSourceViewModel(fullPath, _documents);
        Sources.Add(source);
        return source;
    }

    private static bool IsOpenAt(CompareSourceViewModel source, string fullPath)
        => source.Document?.Document.FilePath is { } path && FilePaths.AreSameFile(path, fullPath);

    // A document that is opened takes the place of its file; one that is closed leaves its file
    // on the side it was on, and nothing when it was never saved.
    private void FollowOpenDocuments()
    {
        CompareSourceViewModel? left = Left;
        CompareSourceViewModel? right = Right;
        Arrange(() =>
        {
            foreach (CompareSourceViewModel closed in Sources.Where(s => s.Document is { } d && !_open.Contains(d)).ToArray())
            {
                CompareSourceViewModel? file = (ReferenceEquals(closed, left) || ReferenceEquals(closed, right)) && closed.Path.Length > 0
                    ? new CompareSourceViewModel(closed.Path, _documents)
                    : null;
                Replace(closed, file);
            }

            foreach (DocumentViewModel opened in _open.Where(d => Sources.All(s => !ReferenceEquals(s.Document, d))).ToArray())
            {
                var source = new CompareSourceViewModel(opened, _documents);
                if (opened.Document.FilePath is { } path && Sources.FirstOrDefault(s => s.IsFile(path)) is { } file)
                {
                    Replace(file, source);
                }
                else
                {
                    Sources.Add(source);
                }
            }

            Left = left;
            Right = right;
        });
        ForgetClosedDocuments();

        void Replace(CompareSourceViewModel old, CompareSourceViewModel? replacement)
        {
            if (replacement is not null)
            {
                Sources.Add(replacement);
            }

            Sources.Remove(old);
            left = ReferenceEquals(left, old) ? replacement : left;
            right = ReferenceEquals(right, old) ? replacement : right;
        }
    }

    private Task CompareAsync() => Running = RunAsync(++_runs);

    private async Task RunAsync(int run)
    {
        if (Left is not { } left || Right is not { } right)
        {
            SetResult(null, [], null);
            return;
        }

        string reading = left.Title;
        try
        {
            DeviceDocument first = await left.ReadAsync();
            reading = right.Title;
            DeviceDocument second = await right.ReadAsync();
            IReadOnlyList<ReadConfiguration> configurations =
                RateCompatibility && first.DataSheet is not null && second.DataSheet is not null ? await ReadConfigurationsAsync() : [];
            if (run != _runs)
            {
                return;
            }

            // On this thread: the model of an open document belongs to the editor.
            IReadOnlyList<ComparisonEntry> entries = DocumentComparison.Compare(first, second);
            (RatedConfigurationViewModel Item, ConfigurationRating Rating)[] ratings = RateCompatibility
                ?
                [
                    (Configurations[0], Rate(CompatibilityAssessment.Create(first, second), entries)),
                    .. configurations.Select(c => (c.Item, RateFor(c, first, second, entries))),
                ]
                : [];
            _compared = (Describe(left, first), Describe(right, second));
            _safetyObjects = SafetyObjects.Of(first).Union(SafetyObjects.Of(second)).ToHashSet();
            OnPropertyChanged(nameof(HasSafetyObjects));
            CanRateConfigurations = RateCompatibility && first.DataSheet is not null && second.DataSheet is not null;
            foreach ((RatedConfigurationViewModel item, ConfigurationRating rating) in ratings)
            {
                item.Set(rating, _localizer);
            }

            SetResult(entries, NotesFor(first, second), null);
        }
        catch (DeviceDocumentException ex) when (run == _runs)
        {
            string reason = ex.Message;
            string file = reading;
            string key = $"Status_Error_{ex.Error}";
            SetResult(null, [], ex.Error == DeviceDocumentError.Unwritable
                ? l => l.Format("Compare_Failed", reason)
                : l => l.Format(key, file, reason));
        }
        catch (DeviceDocumentException)
        {
            // A newer comparison has begun; this one's sides are gone.
        }
    }

    private static ComparedDocument Describe(CompareSourceViewModel source, DeviceDocument document)
        => new(source.Title, source.Path.Length > 0 ? source.Path : null, document.Format, source.Document is { IsModified: true });

    private static string[] NotesFor(DeviceDocument left, DeviceDocument right)
    {
        List<string> notes = [];
        if (left.Format.IsIni() != right.Format.IsIni())
        {
            notes.Add("Compare_NoteFormats");
        }

        if ((left.Configuration is null) != (right.Configuration is null))
        {
            notes.Add("Compare_NoteKinds");
        }

        return [.. notes];
    }

    private void SetResult(IReadOnlyList<ComparisonEntry>? entries, string[] notes, Func<ILocalizer, string>? error)
    {
        _error = error;
        _noteKeys = notes;
        ErrorText = error?.Invoke(_localizer) ?? string.Empty;
        NoteText = RenderNotes();

        CompatibilityAssessment? assessment = RateCompatibility && entries is not null ? Rated.Assessment : null;

        // The same result leaves the rows alone: the user finds their place again.
        bool same = HasResult && entries is not null && SameEntries(_entries, entries)
            && CompatibilityAssessment.SayTheSame(_assessment, assessment, entries);
        _entries = entries ?? [];
        HasResult = entries is not null;
        ShowRating();
        if (!same)
        {
            ApplyFilter();
        }
        else
        {
            UpdateOffers();
        }

        OnPropertyChanged(nameof(ShowPrompt));
    }

    private static bool SameEntries(IReadOnlyList<ComparisonEntry> before, IReadOnlyList<ComparisonEntry> after)
        => before.Count == after.Count
            && before.Zip(after).All(pair => pair.First.Attributes.SequenceEqual(pair.Second.Attributes)
                && pair.First with { Attributes = pair.Second.Attributes } == pair.Second);

    private void ApplyFilter()
    {
        ComparisonEntry? chosen = SelectedRow?.Entry;
        IReadOnlyList<ComparisonEntry> wanted = Filter.Apply(_entries);
        Rows.ReplaceAll((_assessment?.Sort(wanted) ?? wanted)
            .Select(entry => new ComparisonRowViewModel(entry, _localizer, _assessment)));
        SelectedRows = [];
        SelectedRow = chosen is null ? null : Rows.FirstOrDefault(r => (r.Entry.Index, r.Entry.SubIndex, r.Entry.Name) == (chosen.Index, chosen.SubIndex, chosen.Name));
        UpdateOffers();
        SummaryText = RenderSummary();
        OnPropertyChanged(nameof(ShowSame));
        OnPropertyChanged(nameof(ShowNoMatches));
    }

    private string RenderSummary()
        => HasResult
            ? _localizer.Format("Compare_Summary", Rows.Count(r => r.IsRemoved), Rows.Count(r => r.IsAdded), Rows.Count(r => r.IsChanged))
            : string.Empty;

    private string RenderCompatibility() => RateCompatibility && HasResult ? Rated.Summary(_localizer) : string.Empty;

    private string RenderNotes() => string.Join(' ', _noteKeys.Select(key => _localizer[key]));

    internal void Relocalize()
    {
        foreach (ComparisonRowViewModel row in Rows)
        {
            row.Relocalize(_localizer);
        }

        ErrorText = _error?.Invoke(_localizer) ?? string.Empty;
        NoteText = RenderNotes();
        foreach (RatedConfigurationViewModel configuration in Configurations)
        {
            configuration.Relocalize(_localizer);
        }

        CompatibilityText = RenderCompatibility();
        SummaryText = RenderSummary();
        TakeSeveralText = RenderTakeSeveral();
    }
}

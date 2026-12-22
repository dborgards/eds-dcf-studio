using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The command palette: one text box that finds the objects of the document in front ("go to
/// index") and the application's commands. Objects come first, then commands; with no input only
/// the commands are listed.
/// </summary>
public sealed partial class CommandPaletteViewModel : ObservableObject
{
    /// <summary>The most objects the list shows.</summary>
    public const int MaxObjectResults = 50;

    private readonly ILocalizer _localizer;
    private readonly Func<DocumentViewModel?> _document;
    private readonly Func<IReadOnlyList<PaletteCommand>> _commands;

    /// <summary>Creates the palette.</summary>
    /// <param name="localizer">Renders the titles of commands.</param>
    /// <param name="document">The document whose objects are searched, or <see langword="null"/> for none.</param>
    /// <param name="commands">The commands to offer; asked every time the list is built, so it is current.</param>
    public CommandPaletteViewModel(ILocalizer localizer, Func<DocumentViewModel?> document, Func<IReadOnlyList<PaletteCommand>> commands)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(commands);

        _localizer = localizer;
        _document = document;
        _commands = commands;
        _localizer.LanguageChanged += (_, _) =>
        {
            if (IsOpen)
            {
                Refresh(keepHighlight: true);
            }
        };
    }

    /// <summary>Whether the palette is showing.</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    /// <summary>What was typed.</summary>
    [ObservableProperty]
    public partial string Query { get; set; } = string.Empty;

    /// <summary>The objects that match, then the commands that match.</summary>
    public ObservableCollection<PaletteItemViewModel> Results { get; } = [];

    /// <summary>The highlighted result; Enter runs it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Announcement))]
    public partial PaletteItemViewModel? SelectedItem { get; set; }

    /// <summary><see langword="true"/> when there is input and nothing matches it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Announcement))]
    public partial bool IsEmptyResult { get; private set; }

    /// <summary>
    /// What a screen reader is told while the focus stays in the input: the highlighted result, or
    /// that there is none.
    /// </summary>
    public string Announcement => IsEmptyResult ? _localizer["Palette_NoResults"] : SelectedItem?.ToString() ?? string.Empty;

    /// <summary>Shows the palette with an empty input and the commands listed.</summary>
    public void Open()
    {
        IsOpen = true;
        Query = string.Empty;
        Refresh();
    }

    /// <summary>Hides the palette.</summary>
    public void Close() => IsOpen = false;

    /// <summary>Moves the highlight down (1) or up (-1) the list, wrapping around.</summary>
    public void MoveSelection(int step)
    {
        if (Results.Count == 0)
        {
            return;
        }

        int current = SelectedItem is null ? -1 : Results.IndexOf(SelectedItem);
        int target = current < 0
            ? (step > 0 ? 0 : Results.Count - 1)
            : (current + step + Results.Count) % Results.Count;
        SelectedItem = Results[target];
    }

    /// <summary>Closes the palette and runs the highlighted result.</summary>
    public void RunSelected() => Run(SelectedItem);

    /// <summary>Closes the palette and runs <paramref name="item"/>.</summary>
    public void Run(PaletteItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        // Closed first: a command that opens a dialog or moves the focus must find the window as it was.
        Close();
        item.Run();
    }

    partial void OnQueryChanged(string value) => Refresh();

    private bool Contains(string title, string text) => _localizer.Culture.CompareInfo.IndexOf(title, text, CompareOptions.IgnoreCase) >= 0;

    private void Refresh(bool keepHighlight = false)
    {
        int highlighted = keepHighlight && SelectedItem is not null ? Math.Max(0, Results.IndexOf(SelectedItem)) : 0;
        string text = Query.Trim();
        List<PaletteItemViewModel> items = [];

        if (_document() is { } document)
        {
            foreach (ObjectEntryViewModel entry in ObjectEntrySearch.Find(document.Entries, ObjectQuery.Parse(Query), MaxObjectResults))
            {
                ObjectEntryViewModel target = entry;
                items.Add(PaletteItemViewModel.ForObject(entry, () => document.GoTo(target)));
            }
        }

        IEnumerable<PaletteItemViewModel> commands = _commands()
            .Where(c => c.CanExecute())
            .Select(c => PaletteItemViewModel.ForCommand(c.Title(_localizer), c))
            .Where(i => text.Length == 0 || Contains(i.Title, text))
            .OrderBy(i => text.Length > 0 && !_localizer.Culture.CompareInfo.IsPrefix(i.Title, text, CompareOptions.IgnoreCase));
        items.AddRange(commands);

        Results.Clear();
        foreach (PaletteItemViewModel item in items)
        {
            Results.Add(item);
        }

        SelectedItem = Results.Count == 0 ? null : Results[Math.Min(highlighted, Results.Count - 1)];
        IsEmptyResult = text.Length > 0 && Results.Count == 0;
    }
}

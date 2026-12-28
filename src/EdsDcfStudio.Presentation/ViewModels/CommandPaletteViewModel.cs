using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The search of the whole application: one text box that finds the objects of the document in front ("go to
/// index") and the functions. A function is also found by where it is and by other words for it, and one that
/// cannot run now is listed last, with the reason. With no input the functions that can run are listed.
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

    /// <summary>
    /// What matches: the functions named so, the objects, the functions found by another word, and those that
    /// cannot run now. An index lists the objects first.
    /// </summary>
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

    /// <summary>Closes the palette and runs <paramref name="item"/>; one that cannot run now does nothing.</summary>
    public void Run(PaletteItemViewModel? item)
    {
        if (item is not { IsAvailable: true })
        {
            return;
        }

        // Closed first: a command that opens a dialog or moves the focus must find the window as it was.
        Close();
        item.Run();
    }

    partial void OnQueryChanged(string value) => Refresh();

    private bool Contains(string text, string word) => _localizer.Culture.CompareInfo.IndexOf(text, word, CompareOptions.IgnoreCase) >= 0;

    // 0: the title starts with the input, 1: it contains every word of it, 2: some words are elsewhere, null: no match.
    private int? Rank(string title, PaletteCommand command, string text, string[] words)
    {
        if (_localizer.Culture.CompareInfo.IsPrefix(title, text, CompareOptions.IgnoreCase))
        {
            return 0;
        }

        if (words.All(word => Contains(title, word)))
        {
            return 1;
        }

        string all = string.Join('\n', new[] { command.Place, command.Keywords }.OfType<string>().Select(key => _localizer[key]).Prepend(title));
        return words.All(word => Contains(all, word)) ? 2 : null;
    }

    private void Refresh(bool keepHighlight = false)
    {
        int highlighted = keepHighlight && SelectedItem is not null ? Math.Max(0, Results.IndexOf(SelectedItem)) : 0;
        string text = Query.Trim();
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var query = ObjectQuery.Parse(text);

        List<(PaletteItemViewModel Item, int Rank)> found = [];
        foreach (PaletteCommand command in _commands())
        {
            PaletteItemViewModel item = PaletteItemViewModel.ForCommand(command, _localizer);
            if ((item.IsAvailable || (words.Length > 0 && command.Unavailable is not null))
                && Rank(item.Title, command, text, words) is { } rank)
            {
                found.Add((item, item.IsAvailable ? rank : 3 + rank));
            }
        }

        // Objects come between the functions named so and those found by another word; an address means an object.
        PaletteItemViewModel[] commands = [.. found.OrderBy(f => f.Rank).Select(f => f.Item)];
        int before = query.CanBeIndex ? 0 : found.Count(f => f.Rank < 2);
        List<PaletteItemViewModel> items = [.. commands.Take(before)];
        if (_document() is { } document)
        {
            items.AddRange(ObjectEntrySearch.Find(document.Entries, query, MaxObjectResults)
                .Select(entry => PaletteItemViewModel.ForObject(entry, () => document.GoTo(entry))));
        }

        items.AddRange(commands.Skip(before));

        Results.Clear();
        foreach (PaletteItemViewModel item in items)
        {
            Results.Add(item);
        }

        SelectedItem = Results.Count == 0 ? null : Results[Math.Min(highlighted, Results.Count - 1)];
        IsEmptyResult = text.Length > 0 && Results.Count == 0;
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>Where the selected entry is used, and the references a move left behind.</content>
public sealed partial class DocumentViewModel
{
    // How many places the move form names one by one.
    private const int NamedPlaces = 5;

    // The moves whose references are watched. An address that is taken again has nothing left behind,
    // so undoing a move, or adding an object there, needs no bookkeeping.
    private readonly HashSet<(EntryAddress From, EntryAddress To)> _moves = [];

    // The entry References was made for.
    private ObjectEntryViewModel? _referencesOf;

    /// <summary>The places that name the selected object, or sub-object; empty while none is selected.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoReferences))]
    public partial IReadOnlyList<ObjectReferenceViewModel> References { get; private set; } = [];

    /// <summary><see langword="true"/> when nothing in the file names the selected entry.</summary>
    public bool HasNoReferences => References.Count == 0;

    /// <summary>Whether the details say where the entry is used: one entry is selected.</summary>
    public bool ShowReferences => SelectedEntry is not null && !HasMultiSelection;

    /// <summary>The places that still name an address an object or sub-object was moved away from, while nothing else is there.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLeftBehind))]
    public partial IReadOnlyList<ObjectReferenceViewModel> LeftBehind { get; private set; } = [];

    /// <summary><see langword="true"/> when <see cref="LeftBehind"/> has something to show.</summary>
    public bool HasLeftBehind => LeftBehind.Count > 0;

    /// <summary>Selects the entry that holds the reference.</summary>
    [RelayCommand]
    private void GoToReference(ObjectReferenceViewModel? reference)
    {
        if (reference is { CanGo: true })
        {
            GoTo(reference.HolderIndex, reference.HolderSubIndex);
        }
    }

    /// <summary>Takes the warning about references left behind away; the next move brings its own.</summary>
    [RelayCommand]
    private void DismissLeftBehind()
    {
        _moves.Clear();
        UpdateLeftBehind();
    }

    private void UpdateReferences(bool changed = false)
    {
        if (!changed && ReferenceEquals(_referencesOf, SelectedEntry))
        {
            return;
        }

        _referencesOf = SelectedEntry;
        References = SelectedEntry is { } entry ? ReferenceRows(ObjectReferences.To(Document, entry.Index, entry.SubIndex)) : [];
    }

    private void UpdateLeftBehind() => LeftBehind = ReferenceRows(_moves.SelectMany(m => LeftBy(m.From, m.To)).Distinct());

    // A range or block that the entry was moved within still names it.
    private IEnumerable<ObjectReference> LeftBy(EntryAddress from, EntryAddress to)
        => _byAddress.ContainsKey((from.Index, from.SubIndex))
            ? []
            : ObjectReferences.To(Document, from.Index, from.SubIndex).Where(r => !r.Names(to.Index, to.SubIndex));

    private IReadOnlyList<ObjectReferenceViewModel> ReferenceRows(IEnumerable<ObjectReference> references)
        => ObjectReferenceViewModel.Rows(references, (index, sub) => _byAddress.GetValueOrDefault((index, sub))?.Name);

    // What the form of a move says before it is made; nothing when every reference follows.
    private Func<ILocalizer, string>? WarnOfStaying(ObjectEntryViewModel entry)
    {
        IReadOnlyList<ObjectReferenceViewModel> staying = ReferenceRows(ObjectReferences.StayingOnMove(Document, entry.Index, entry.SubIndex));
        if (staying.Count == 0)
        {
            return null;
        }

        string places = string.Join(", ", staying.Take(NamedPlaces).Select(r => r.Address)) + (staying.Count > NamedPlaces ? ", …" : string.Empty);
        return l => l.Format("Form_MoveLeaves", staying.Count, places);
    }
}

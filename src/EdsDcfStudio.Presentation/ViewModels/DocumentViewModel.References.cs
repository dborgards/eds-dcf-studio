using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>Where the selected entry is used, and the references a move or removal left behind.</content>
public sealed partial class DocumentViewModel
{
    // How many places the move form names one by one.
    private const int NamedPlaces = 5;

    // The moves and removals in effect, whose references are watched, in the order they were made; for
    // an address given up more than once the last one counts. An address that is taken again has
    // nothing left behind, so adding an object there needs no bookkeeping.
    private readonly List<(EntryAddress From, EntryAddress? To)> _vacated = [];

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

    /// <summary>The places that still name an address an object or sub-object was moved away or removed from, while nothing else is there.</summary>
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

    /// <summary>Takes the warning about references left behind away; the next change brings its own.</summary>
    [RelayCommand]
    private void DismissLeftBehind()
    {
        _vacated.Clear();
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

    // The warnings may have been closed since, and then there is nothing to take back.
    private void Watch((EntryAddress From, EntryAddress? To) vacated, EditKind kind)
    {
        if (kind != EditKind.Undo)
        {
            _vacated.Add(vacated);
        }
        else if (_vacated.LastIndexOf(vacated) is >= 0 and var last)
        {
            _vacated.RemoveAt(last);
        }
    }

    private void UpdateLeftBehind() => LeftBehind = ReferenceRows(_vacated.GroupBy(v => v.From).Select(g => g.Last()).SelectMany(v => LeftBy(v.From, v.To)).Distinct());

    // Only the range of a dynamic channel may have an empty address in it: it is left behind when the
    // object moved out of it. The block of a scanner or dispatching list names each of its
    // sub-indices, so one that is empty is missed even where the block has the new one too. A module
    // brings objects of its own and does not miss a removed one.
    private IEnumerable<ObjectReference> LeftBy(EntryAddress from, EntryAddress? to)
        => _byAddress.ContainsKey((from.Index, from.SubIndex))
            ? []
            : ObjectReferences.To(Document, from.Index, from.SubIndex).Where(r => r.Kind switch
            {
                ObjectReferenceKind.DynamicChannel => to is { } target && !r.Names(target.Index, target.SubIndex),
                ObjectReferenceKind.Module => to is not null,
                _ => true,
            });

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

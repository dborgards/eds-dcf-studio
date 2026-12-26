using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>Where the selected entry is used, and the references a move or removal left behind.</content>
public sealed partial class DocumentViewModel
{
    // How many places the move form names one by one.
    private const int NamedPlaces = 5;

    // The addresses given up by the changes in effect, whose references are watched, in the order
    // the changes were made; for an address given up more than once the last one counts. An address
    // that is taken again has nothing left behind, so adding an object there needs no bookkeeping;
    // only a move of several entries, one to the place of another, says which references it kept.
    private readonly List<(EditCommand Command, EntryAddress From, EntryAddress? To)> _vacated = [];

    // For a change in which no entry takes the place of another.
    private static readonly IReadOnlySet<ObjectReference> NothingKept = new HashSet<ObjectReference>();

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

    /// <summary>The places that still name an address an object or sub-object was moved away or removed from, while nothing else is there or something else took its place in the same move.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLeftBehind))]
    public partial IReadOnlyList<ObjectReferenceViewModel> LeftBehind { get; private set; } = [];

    /// <summary><see langword="true"/> when <see cref="LeftBehind"/> has something to show.</summary>
    public bool HasLeftBehind => LeftBehind.Count > 0;

    /// <summary>Selects the entry that holds the reference; where none does, shows its line in the text of the file.</summary>
    [RelayCommand]
    private void GoToReference(ObjectReferenceViewModel? reference)
    {
        if (reference is not { CanGo: true })
        {
            return;
        }

        if (reference.HasEntry)
        {
            GoTo(reference.HolderIndex, reference.HolderSubIndex);
            return;
        }

        ShowSource = true;
        RevealInSource(source => source.RevealReference(reference.Reference));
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

    // A move or removal says itself which address it gives up. What else is gone went along with
    // another change: taken over from another file, or dropped with the object type.
    private void Watch(EditCommand command, EditKind kind, IReadOnlyList<EntryAddress> gone)
    {
        if (kind == EditKind.Undo)
        {
            _vacated.RemoveAll(v => v.Command == command);
        }
        else if (command.Vacates is { } vacated)
        {
            _vacated.AddRange(vacated.Select(v => (command, v.From, v.To)));
        }
        else
        {
            foreach (EntryAddress address in gone)
            {
                _vacated.Add((command, address, null));
            }
        }
    }

    // The addresses that were there before a change and are not any more: the object alone where all
    // of it went. Sub-index 0 is not missed while the object is there, because a mapping names an
    // object without sub-objects that way.
    private List<EntryAddress> GoneSince(IEnumerable<(ushort Index, byte? SubIndex)> before)
        => [.. before
            .Where(a => !_byAddress.ContainsKey(a) && (a.SubIndex is not { } sub || (sub != 0 && _byAddress.ContainsKey((a.Index, null)))))
            .Select(a => new EntryAddress(a.Index, a.SubIndex))];

    private void UpdateLeftBehind()
    {
        ObjectReference[] all = _vacated.Count > 0 ? [.. ObjectReferences.All(Document)] : [];
        LeftBehind = ReferenceRows(_vacated.GroupBy(v => v.From).Select(g => g.Last()).SelectMany(v => LeftBy(all, v.From, v.To, KeptBy(v.Command))).Distinct());
    }

    // The references a move kept, as they are held now: their holders may have moved since.
    private IReadOnlySet<ObjectReference> KeptBy(EditCommand command)
    {
        IEnumerable<ObjectReference> kept = command.Kept;
        var laterOnes = _vacated.GroupBy(v => v.Command).SkipWhile(g => g.Key != command).Skip(1);
        foreach (var later in laterOnes)
        {
            Dictionary<EntryAddress, EntryAddress> moves = later.Where(v => v.To is not null).ToDictionary(v => v.From, v => v.To!.Value);
            kept = kept.Select(r => r.HeldAfter(moves));
        }

        return kept.ToHashSet();
    }

    // What a change says in the status line, and how many places name what went along with it.
    private Func<ILocalizer, string>? ReportOf(EditCommand command, EditKind kind, IReadOnlyList<EntryAddress> gone)
    {
        Func<ILocalizer, string>? report = ReportOf(command)?.Invoke(kind);
        if (kind == EditKind.Undo && command.Structure is not null)
        {
            // Otherwise the status line would go on saying what the change left behind.
            return report ?? (l => l.Format("Status_TakenBackEdit", command.Description(l)));
        }

        if (command.Vacates is not null || gone.Count == 0)
        {
            return report;
        }

        ObjectReference[] all = [.. ObjectReferences.All(Document)];
        int left = ReferenceRows(gone.SelectMany(a => LeftBy(all, a, null, NothingKept)).Distinct()).Count;
        if (left == 0)
        {
            return report;
        }

        return report is null
            ? l => l.Format("Status_LeavingReferences", left)
            : l => $"{report(l)} {l.Format("Status_LeavingReferences", left)}";
    }

    // Only the range of a dynamic channel may have an empty address in it: it is left behind when the
    // object moved out of it. The block of a scanner or dispatching list names each of its
    // sub-indices, so one that is empty is missed even where the block has the new one too. A module
    // brings objects of its own and does not miss a removed one.
    private IEnumerable<ObjectReference> LeftBy(IEnumerable<ObjectReference> all, EntryAddress from, EntryAddress? to, IReadOnlySet<ObjectReference> kept)
        => (_byAddress.ContainsKey((from.Index, from.SubIndex)) ? all.Where(kept.Contains) : all)
            .Where(r => r.Names(from.Index, from.SubIndex) && r.Kind switch
            {
                ObjectReferenceKind.DynamicChannel => to is { } target && !r.Names(target.Index, target.SubIndex),
                ObjectReferenceKind.Module => to is not null,
                _ => true,
            });

    private IReadOnlyList<ObjectReferenceViewModel> ReferenceRows(IEnumerable<ObjectReference> references)
        => ObjectReferenceViewModel.Rows(references, (index, sub) => _byAddress.GetValueOrDefault((index, sub))?.Name, Document.Format.IsIni());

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

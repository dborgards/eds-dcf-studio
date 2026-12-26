using EdsDcfNet.Models;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>
/// Removing, duplicating, moving and renaming several selected objects as one step of the history
/// (docs/decisions/0019-selected-rows-and-primary-entry.md).
/// </content>
public sealed partial class DocumentViewModel
{
    // How many of the new addresses or names a form shows before the change is made.
    private const int PreviewedRows = 3;

    // The selected rows that are in the object dictionary: not those a change is just taking out.
    internal IReadOnlyList<EntryAddress> SelectedAddresses
        => [.. SelectedRows
            .Where(r => Document.ObjectDictionary.Objects.GetValueOrDefault(r.Index) == r.Model
                && (r.SubIndex is not { } sub || r.Model.SubObjects.ContainsKey(sub)))
            .Select(r => new EntryAddress(r.Index, r.SubIndex))];

    // What can be removed, copied and moved of the selected rows.
    internal SelectedStructure SelectedStructure { get; private set; }

    private SelectedStructure StructureOfSelection() => new(() => Document, () => SelectedAddresses);

    // The selection, the rows' values, what can be edited or the language changed.
    private void ReloadSelection()
    {
        SelectedStructure = StructureOfSelection();
        MultiSelection.Reload();
    }

    private bool AllowsForSeveral(StructureAction action) => action switch
    {
        StructureAction.Remove => SelectedStructure.Removable.Count > 0,
        StructureAction.Duplicate => SelectedStructure.Duplicable.Count > 0,
        StructureAction.Move => SelectedStructure.Movable.Count > 0,
        StructureAction.Rename => true,
        _ => false,
    };

    private void RunForSeveral(ObjectEntryViewModel entry, StructureAction action)
    {
        // Typed text is applied first. That may take rows out of the search, and what was meant for
        // several rows is not done to one that is left.
        if (!CommitEditing() || !IsOneOfSeveral(entry) || !Allows(entry, action))
        {
            return;
        }

        CloseStructureForm();
        switch (action)
        {
            case StructureAction.Remove:
                RemoveSeveral(SelectedStructure.Removable);
                break;
            case StructureAction.Rename:
                OpenRename();
                break;
            case StructureAction.Move:
                OpenMoveSeveral(SelectedStructure.Movable);
                break;
            case StructureAction.Duplicate when SelectedStructure.Duplicable is [{ SubIndex: not null }, ..] subObjects:
                ExecuteCopies(StructureBatch.DuplicateSubObjects(Document, subObjects));
                break;
            default:
                OpenDuplicateSeveral(SelectedStructure.Duplicable);
                break;
        }
    }

    private void OpenDuplicateSeveral(IReadOnlyList<EntryAddress> objects)
    {
        string first = NodeIdText.Address(objects[0].Index, null);
        StructureForm = new StructureFormViewModel(
            StructureFormKind.DuplicateSeveral,
            _localizer,
            l => l.Format("Form_DuplicateSeveral", objects.Count),
            form =>
            {
                if (form.TryGetFirstIndex(Document, objects, moves: false, out int target))
                {
                    ExecuteCopies(StructureBatch.DuplicateObjects(Document, objects, target));
                }
            },
            form => form.TryGetFirstIndex(Document, objects, moves: false, out _),
            CloseStructureForm,
            sourceType: Document.ObjectDictionary.Objects[objects[0].Index].ObjectType)
        {
            IndexOf = first,
            Preview = form => StructureBatch.CheckIndexes(form.IndexText, Document, objects, moves: false) is { Problem: IndexProblem.None, Index: var target }
                ? PreviewOfIndexes(objects, target)
                : string.Empty,
        };
    }

    private void OpenMoveSeveral(IReadOnlyList<EntryAddress> entries)
    {
        string first = NodeIdText.Address(entries[0].Index, entries[0].SubIndex);
        Func<ILocalizer, string>? warning = WarnOfMove(entries);
        StructureForm = entries[0].SubIndex is null
            ? new StructureFormViewModel(
                StructureFormKind.MoveSeveral,
                _localizer,
                l => l.Format("Form_MoveSeveral", entries.Count),
                form =>
                {
                    if (form.TryGetFirstIndex(Document, entries, moves: true, out int target))
                    {
                        ExecuteMoves(StructureBatch.MoveObjects(Document, entries, target));
                    }
                },
                form => form.TryGetFirstIndex(Document, entries, moves: true, out _),
                CloseStructureForm,
                warning: warning,
                sourceType: Document.ObjectDictionary.Objects[entries[0].Index].ObjectType)
            {
                IndexOf = first,
                Preview = form => StructureBatch.CheckIndexes(form.IndexText, Document, entries, moves: true) is { Problem: IndexProblem.None, Index: var target }
                    ? PreviewOfIndexes(entries, target)
                    : string.Empty,
            }
            : new StructureFormViewModel(
                StructureFormKind.MoveSubObjects,
                _localizer,
                l => l.Format("Form_MoveSeveral", entries.Count),
                form =>
                {
                    if (form.TryGetFirstSubIndex(Document, entries, out int target))
                    {
                        ExecuteMoves(StructureBatch.MoveSubObjects(Document, entries, target));
                    }
                },
                form => form.TryGetFirstSubIndex(Document, entries, out _),
                CloseStructureForm,
                warning: warning)
            {
                IndexOf = first,
                Preview = form => StructureBatch.CheckSubIndexes(form.IndexText, Document, entries) is { Problem: SubIndexProblem.None, SubIndex: var target }
                    ? PreviewOfSubIndexes(entries, target)
                    : string.Empty,
            };
    }

    private void OpenRename()
    {
        ObjectEntryViewModel[] rows = [.. SelectedRows];
        StructureForm = new StructureFormViewModel(
            StructureFormKind.Rename,
            _localizer,
            l => l.Format("Form_RenameSeveral", rows.Length),
            form => Rename(form, rows),
            form => form.TryGetNames(rows, out _),
            CloseStructureForm,
            name: NamePattern.OldName)
        {
            Preview = form => PreviewOf([.. rows.Take(PreviewedRows)
                .Select((r, i) => $"{r.FullAddress}: {NamePattern.Name(form.Name, r.Name, i + 1).Trim()}")], rows.Length),
        };
    }

    private void Rename(StructureFormViewModel form, ObjectEntryViewModel[] rows)
    {
        if (!form.TryGetNames(rows, out IReadOnlyList<string> names))
        {
            return;
        }

        Dictionary<ObjectEntryViewModel, string> wanted = rows.Zip(names).ToDictionary(p => p.First, p => p.Second);
        CloseStructureForm();
        ChangeSelectedRows(
            "ParameterName",
            "Edit_RenameSeveral",
            row => !string.Equals(row.Name, wanted[row], StringComparison.Ordinal),
            row => row.NameChange(wanted[row]));
    }

    private void RemoveSeveral(IReadOnlyList<EntryAddress> entries)
    {
        StructureBatchChange change = StructureBatch.Remove(Document, entries);
        (EntryAddress From, EntryAddress? To)[] gone = [.. entries.Select(Removed)];
        ExecuteSeveral(change, "Edit_RemoveSeveral", entries, Address(NeighbourOf(entries)), [], gone, Report);

        Func<ILocalizer, string> Report(EditKind kind)
        {
            if (kind == EditKind.Undo)
            {
                return l => l.Format("Status_RestoredSeveral", entries.Count);
            }

            int left = LeftBehindBy(gone, change.Kept);
            return left > 0
                ? l => l.Format("Status_RemovedSeveralLeavingReferences", entries.Count, left)
                : l => l.Format("Status_RemovedSeveral", entries.Count);
        }

        static (EntryAddress From, EntryAddress? To) Removed(EntryAddress entry) => (entry, null);
    }

    private void ExecuteCopies(StructureBatchChange change)
    {
        EntryAddress[] copies = [.. change.Placed.Select(p => p.To)];
        ExecuteSeveral(change, "Edit_DuplicateSeveral", copies, copies[0], copies, null, null);
    }

    private void ExecuteMoves(StructureBatchChange change)
    {
        (EntryAddress From, EntryAddress? To)[] moves = [.. change.Placed.Select(Moved)];
        EntryAddress[] moved = [.. change.Placed.Select(p => p.To)];
        int followed = change.ReferencesFollowed;
        ExecuteSeveral(change, "Edit_MoveSeveral", moved, moved[0], moved, moves, Report);

        Func<ILocalizer, string> Report(EditKind kind)
        {
            if (kind == EditKind.Undo)
            {
                return l => l.Format("Status_MovedSeveralBack", moves.Length);
            }

            int left = LeftBehindBy(moves, change.Kept);
            return l => l.Format("Status_MovedSeveral", moves.Length, followed, left);
        }

        static (EntryAddress From, EntryAddress? To) Moved((EntryAddress From, EntryAddress To) placed) => placed;
    }

    // One step of the history. Taken back, it leaves the rows selected that were before it.
    private void ExecuteSeveral(
        StructureBatchChange change,
        string descriptionKey,
        IReadOnlyList<EntryAddress> entries,
        EntryAddress? after,
        IReadOnlyList<EntryAddress> rowsAfter,
        IReadOnlyList<(EntryAddress From, EntryAddress? To)>? vacates,
        Func<EditKind, Func<ILocalizer, string>>? report)
    {
        int count = entries.Count;
        History.Execute(new EditCommand(l => l.Format(descriptionKey, count), change.Apply, change.Revert)
        {
            Structure = new StructureSelection(entries[0].Index, after, Address(SelectedEntry))
            {
                Others = change.Indexes,
                RowsAfterApply = rowsAfter,
                RowsAfterRevert = SelectedAddresses,
            },
            Vacates = vacates,
            Kept = change.Kept,
            Report = report,
        });
    }

    private int LeftBehindBy(IReadOnlyList<(EntryAddress From, EntryAddress? To)> vacated, IReadOnlySet<ObjectReference> kept)
    {
        ObjectReference[] all = [.. ObjectReferences.All(Document)];
        return ReferenceRows(vacated.SelectMany(v => LeftBy(all, v.From, v.To, kept)).Distinct()).Count;
    }

    // What the form of a move says before it is made: the rows it leaves where they are, and the
    // references that will not follow.
    private Func<ILocalizer, string>? WarnOfMove(IReadOnlyList<EntryAddress> entries)
    {
        HashSet<EntryAddress> moving = [.. entries];
        string[] left = [.. SelectedAddresses
            .Where(a => !moving.Contains(a) && !moving.Contains(new EntryAddress(a.Index, null)))
            .Select(a => NodeIdText.Address(a.Index, a.SubIndex))];
        IReadOnlyList<ObjectReferenceViewModel> staying = ReferenceRows(
            entries.SelectMany(e => ObjectReferences.StayingOnMove(Document, e.Index, e.SubIndex)).Distinct());
        List<Func<ILocalizer, string>> warnings = [];
        if (left.Length > 0)
        {
            warnings.Add(l => l.Format("Form_NotMoved", left.Length, NodeIdText.Addresses(left)));
        }

        if (staying.Count > 0)
        {
            warnings.Add(l => l.Format("Form_MoveLeaves", staying.Count, NodeIdText.Addresses(staying.Select(r => r.Address))));
        }

        return warnings.Count == 0 ? null : l => string.Join(Environment.NewLine, warnings.Select(w => w(l)));
    }

    private static string PreviewOfIndexes(IReadOnlyList<EntryAddress> objects, int first)
        => PreviewOf([.. objects.Take(PreviewedRows)
            .Select(o => Step(o, new EntryAddress((ushort)(o.Index + first - objects[0].Index), null)))], objects.Count);

    private static string PreviewOfSubIndexes(IReadOnlyList<EntryAddress> subObjects, int first)
        => PreviewOf([.. subObjects.Take(PreviewedRows)
            .Select(o => Step(o, new EntryAddress(o.Index, (byte)(o.SubIndex!.Value + first - subObjects[0].SubIndex!.Value))))], subObjects.Count);

    private static string Step(EntryAddress from, EntryAddress to)
        => $"{NodeIdText.Address(from.Index, from.SubIndex)} → {NodeIdText.Address(to.Index, to.SubIndex)}";

    /// <summary>The first rows of a change, one on each line, with an ellipsis for the rest.</summary>
    internal static string PreviewOf(IReadOnlyList<string> lines, int count)
        => string.Join(Environment.NewLine, count > lines.Count ? lines.Append("…") : lines);

    // The row to select when entries are gone: the next one that stays, or the one before
    // them. Below an object that is folded in the tree there is none.
    private ObjectEntryViewModel? NeighbourOf(IReadOnlyList<EntryAddress> entries)
    {
        HashSet<ObjectEntryViewModel> gone = [.. entries.Select(e => _byAddress[(e.Index, e.SubIndex)])];
        IReadOnlyList<ObjectEntryViewModel> shown = IsTableView ? Rows : OpenRows();
        int last = shown.ToList().FindLastIndex(gone.Contains);
        return shown.Skip(last + 1).FirstOrDefault(Stays) ?? shown.Take(last).LastOrDefault(Stays);

        bool Stays(ObjectEntryViewModel row) => !gone.Contains(row) && (row.Parent is not { } parent || !gone.Contains(parent));
    }
}

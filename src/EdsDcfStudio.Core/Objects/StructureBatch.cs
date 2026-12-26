using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Objects;

/// <summary>Several changes of the structure that are made and taken back as one.</summary>
public sealed class StructureBatchChange
{
    private readonly IReadOnlyList<StructureChange> _steps;

    internal StructureBatchChange(IReadOnlyList<StructureChange> steps, IReadOnlyList<(EntryAddress From, EntryAddress To)> placed)
    {
        _steps = steps;
        Placed = placed;
        Indexes = new HashSet<ushort>(steps.Select(s => s.Index));
        ReferencesFollowed = steps.Sum(s => s.ReferencesFollowed);
    }

    /// <summary>The objects that are added, removed or changed; for a move the new indexes.</summary>
    public IReadOnlySet<ushort> Indexes { get; }

    /// <summary>For a copy or a move where each entry comes from and goes to, by address; empty for a removal.</summary>
    public IReadOnlyList<(EntryAddress From, EntryAddress To)> Placed { get; }

    /// <summary>For a move, how many PDO mapping entries and object links follow to the new addresses.</summary>
    public int ReferencesFollowed { get; }

    /// <summary>
    /// For a move in which one entry takes the address of another: the references that named that
    /// address before and do not follow. They name what is there now, as they are after the move.
    /// </summary>
    public IReadOnlySet<ObjectReference> Kept { get; internal init; } = new HashSet<ObjectReference>();

    /// <summary>Makes the changes.</summary>
    public void Apply()
    {
        foreach (StructureChange step in _steps)
        {
            step.Apply();
        }
    }

    /// <summary>Takes the changes back.</summary>
    public void Revert()
    {
        foreach (StructureChange step in _steps.Reverse())
        {
            step.Revert();
        }
    }
}

/// <summary>
/// Removes, copies and moves several objects or sub-objects in one step, with the rules
/// <see cref="ObjectStructure"/> has for a single one. A sub-object whose object is among the
/// entries goes along with it and is not an entry of its own.
/// </summary>
public static class StructureBatch
{
    /// <summary>The entries that can be removed.</summary>
    /// <param name="document">The document.</param>
    /// <param name="entries">The entries chosen; all of them are in the object dictionary.</param>
    public static IReadOnlyList<EntryAddress> Removable(DeviceDocument document, IEnumerable<EntryAddress> entries)
        => [.. Leading(entries).Where(e => e.SubIndex is not { } sub || ObjectStructure.CanRemoveSubObject(Owner(document, e), sub))];

    /// <summary>
    /// The entries that can be copied together: the objects, or the sub-objects where the entries
    /// name no object; none when they name both. Sub-objects of an object without room for all of
    /// them are left out.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="entries">The entries chosen; all of them are in the object dictionary.</param>
    public static IReadOnlyList<EntryAddress> Duplicable(DeviceDocument document, IEnumerable<EntryAddress> entries)
    {
        List<EntryAddress> chosen = OfOneKind(entries);
        return AreObjects(chosen)
            ? chosen
            : [.. chosen
                .Where(e => ObjectStructure.CanDuplicateSubObject(document, Owner(document, e), e.SubIndex!.Value))
                .GroupBy(e => e.Index)
                .Where(g => g.Count() <= ObjectStructure.FreeSubIndexes(document, document.ObjectDictionary.Objects[g.Key]).Count())
                .SelectMany(g => g)];
    }

    /// <summary>
    /// The entries that can be moved together: the objects, or the sub-objects of one object; none
    /// when the entries name both, or sub-objects of several objects.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="entries">The entries chosen; all of them are in the object dictionary.</param>
    public static IReadOnlyList<EntryAddress> Movable(DeviceDocument document, IEnumerable<EntryAddress> entries)
    {
        List<EntryAddress> chosen = OfOneKind(entries);
        if (AreObjects(chosen))
        {
            return [.. chosen.Where(e => ObjectStructure.CanMoveObject(document, e.Index))];
        }

        return chosen.Select(e => e.Index).Distinct().Count() == 1
            ? [.. chosen.Where(e => ObjectStructure.CanMoveSubObject(document, Owner(document, e), e.SubIndex!.Value))]
            : [];
    }

    /// <summary>
    /// Whether objects can be copied or moved so that the first of them gets the index as typed and
    /// the others keep their distance from it.
    /// </summary>
    /// <param name="input">The index for the first object, as typed.</param>
    /// <param name="document">The document.</param>
    /// <param name="objects">The objects, as <see cref="Duplicable"/> or <see cref="Movable"/> returns them.</param>
    /// <param name="moves">Whether the objects leave their indexes, which another of them may then take.</param>
    /// <returns>The first problem and the index it is about, 0 for a text that is no index; without a problem the index of the first object.</returns>
    public static (IndexProblem Problem, int Index) CheckIndexes(string? input, DeviceDocument document, IReadOnlyList<EntryAddress> objects, bool moves)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(objects);
        if (StructureInput.ReadHexadecimal(input) is not { } first)
        {
            return (IndexProblem.NotAnIndex, 0);
        }

        int distance = first - objects[0].Index;
        if (distance == 0)
        {
            return (IndexProblem.Exists, first);
        }

        // The text of the file is read once for all of them.
        var inFile = new Lazy<IReadOnlyDictionary<ushort, CanOpenObject>>(() => StructureInput.ObjectsInFile(document));
        HashSet<ushort>? vacated = moves ? [.. objects.Select(o => o.Index)] : null;
        foreach (EntryAddress entry in objects)
        {
            int target = entry.Index + distance;
            IndexProblem problem = StructureInput.CheckIndex(target, document, Owner(document, entry).ObjectType, () => inFile.Value, vacated);
            if (problem != IndexProblem.None)
            {
                return (problem, target);
            }
        }

        return (IndexProblem.None, first);
    }

    /// <summary>
    /// Whether sub-objects of one object can be moved so that the first of them gets the sub-index
    /// as typed and the others keep their distance from it.
    /// </summary>
    /// <param name="input">The sub-index for the first sub-object, as typed.</param>
    /// <param name="document">The document.</param>
    /// <param name="subObjects">The sub-objects, as <see cref="Movable"/> returns them.</param>
    /// <returns>The first problem and the sub-index it is about, 0 for a text that is none; without a problem the sub-index of the first sub-object.</returns>
    public static (SubIndexProblem Problem, int SubIndex) CheckSubIndexes(string? input, DeviceDocument document, IReadOnlyList<EntryAddress> subObjects)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(subObjects);
        if (StructureInput.ReadHexadecimal(input) is not { } first)
        {
            return (SubIndexProblem.NotASubIndex, 0);
        }

        int distance = first - subObjects[0].SubIndex!.Value;
        if (distance == 0)
        {
            return (SubIndexProblem.Exists, first);
        }

        CanOpenObject owner = Owner(document, subObjects[0]);
        HashSet<byte> vacated = [.. subObjects.Select(s => s.SubIndex!.Value)];
        int[] targets = [.. subObjects.Select(s => s.SubIndex!.Value + distance)];
        foreach (int target in targets)
        {
            SubIndexProblem problem = StructureInput.CheckSubIndex(target, document, owner, vacated);
            if (problem != SubIndexProblem.None)
            {
                return (problem, target);
            }
        }

        return (SubIndexProblem.None, first);
    }

    /// <summary>Removes the entries.</summary>
    /// <param name="document">The document.</param>
    /// <param name="entries">The entries, as <see cref="Removable"/> returns them.</param>
    public static StructureBatchChange Remove(DeviceDocument document, IReadOnlyList<EntryAddress> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return Prepare(
            entries,
            entry => entry.SubIndex is { } sub
                ? ObjectStructure.RemoveSubObject(document, Owner(document, entry), sub)
                : ObjectStructure.RemoveObject(document, entry.Index),
            places: false);
    }

    /// <summary>Copies objects: the first to <paramref name="first"/>, the others at the distance they have from it.</summary>
    /// <param name="document">The document.</param>
    /// <param name="objects">The objects, as <see cref="Duplicable"/> returns them.</param>
    /// <param name="first">An index <see cref="CheckIndexes"/> has accepted.</param>
    public static StructureBatchChange DuplicateObjects(DeviceDocument document, IReadOnlyList<EntryAddress> objects, int first)
    {
        ArgumentNullException.ThrowIfNull(objects);
        int distance = first - objects[0].Index;
        return Prepare(
            objects,
            entry => ObjectStructure.AddObject(document, ObjectCopy.To(Owner(document, entry), (ushort)(entry.Index + distance))));
    }

    /// <summary>Copies each sub-object to the next free sub-index of its object.</summary>
    /// <param name="document">The document.</param>
    /// <param name="subObjects">The sub-objects, as <see cref="Duplicable"/> returns them.</param>
    public static StructureBatchChange DuplicateSubObjects(DeviceDocument document, IReadOnlyList<EntryAddress> subObjects)
    {
        ArgumentNullException.ThrowIfNull(subObjects);
        return Prepare(subObjects, entry => ObjectStructure.DuplicateSubObject(document, Owner(document, entry), entry.SubIndex!.Value));
    }

    /// <summary>
    /// Moves objects: the first to <paramref name="first"/>, the others at the distance they have
    /// from it. References follow as with <see cref="ObjectStructure.MoveObject"/>.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="objects">The objects, as <see cref="Movable"/> returns them.</param>
    /// <param name="first">An index <see cref="CheckIndexes"/> has accepted.</param>
    public static StructureBatchChange MoveObjects(DeviceDocument document, IReadOnlyList<EntryAddress> objects, int first)
    {
        ArgumentNullException.ThrowIfNull(objects);
        int distance = first - objects[0].Index;
        HashSet<ushort> moving = [.. objects.Select(o => o.Index)];
        return PrepareMove(
            document,
            LeavingRoom(objects, distance),
            entry => ObjectStructure.MoveObject(document, entry.Index, (ushort)(entry.Index + distance), i => FinalIndex(i, entry.Index)));

        // While one object moves: at an index beyond it, in the direction of the move, is what has
        // moved already.
        ushort FinalIndex(ushort index, ushort current)
            => moving.Contains(index) && (index - current) * distance < 0 ? (ushort)(index + distance) : index;
    }

    /// <summary>
    /// Moves sub-objects of one object: the first to <paramref name="first"/>, the others at the
    /// distance they have from it. References follow as with <see cref="ObjectStructure.MoveSubObject"/>.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="subObjects">The sub-objects, as <see cref="Movable"/> returns them.</param>
    /// <param name="first">A sub-index <see cref="CheckSubIndexes"/> has accepted.</param>
    public static StructureBatchChange MoveSubObjects(DeviceDocument document, IReadOnlyList<EntryAddress> subObjects, int first)
    {
        ArgumentNullException.ThrowIfNull(subObjects);
        int distance = first - subObjects[0].SubIndex!.Value;
        return PrepareMove(
            document,
            LeavingRoom(subObjects, distance),
            entry => ObjectStructure.MoveSubObject(
                document, Owner(document, entry), entry.SubIndex!.Value, (byte)(entry.SubIndex.Value + distance)));
    }

    // Each step is prepared for the state the ones before it leave, so they are made while
    // preparing and taken back at the end.
    private static StructureBatchChange Prepare(
        IReadOnlyList<EntryAddress> entries,
        Func<EntryAddress, StructureChange> prepare,
        bool places = true,
        Func<IReadOnlyList<(EntryAddress From, EntryAddress To)>, IReadOnlySet<ObjectReference>>? kept = null)
    {
        IReadOnlySet<ObjectReference> keptReferences = new HashSet<ObjectReference>();
        List<StructureChange> steps = [];
        List<(EntryAddress From, EntryAddress To)> placed = [];
        try
        {
            foreach (EntryAddress entry in entries)
            {
                StructureChange step = prepare(entry);
                step.Apply();
                steps.Add(step);
                if (places)
                {
                    placed.Add((entry, new EntryAddress(step.Index, step.SubIndex)));
                }
            }

            if (kept is not null)
            {
                keptReferences = kept(placed);
            }
        }
        finally
        {
            for (int i = steps.Count - 1; i >= 0; i--)
            {
                steps[i].Revert();
            }
        }

        return new StructureBatchChange(steps, [.. placed.OrderBy(p => p.From.Index).ThenBy(p => p.From.SubIndex)]) { Kept = keptReferences };
    }

    private static StructureBatchChange PrepareMove(DeviceDocument document, IReadOnlyList<EntryAddress> entries, Func<EntryAddress, StructureChange> prepare)
    {
        ObjectReference[] before = [.. ObjectReferences.All(document)];
        return Prepare(entries, prepare, kept: Kept);

        // Called while the entries are moved.
        IReadOnlySet<ObjectReference> Kept(IReadOnlyList<(EntryAddress From, EntryAddress To)> placed)
        {
            Dictionary<EntryAddress, EntryAddress> moves = placed.ToDictionary(p => p.From, p => p.To);
            EntryAddress[] taken = [.. moves.Values.Where(moves.ContainsKey)];
            HashSet<ObjectReference> kept = [.. before.Where(r => taken.Any(t => r.Names(t.Index, t.SubIndex))).Select(r => Moved(r, moves))];
            kept.IntersectWith(ObjectReferences.All(document));
            return kept;
        }
    }

    // The reference as it is when its holder has moved. What a module holds is not in the object dictionary.
    private static ObjectReference Moved(ObjectReference reference, Dictionary<EntryAddress, EntryAddress> moves)
    {
        if (reference.Module is not null || reference.HolderIndex is not { } holder)
        {
            return reference;
        }

        return moves.TryGetValue(new EntryAddress(holder, null), out EntryAddress to) ? reference with { HolderIndex = to.Index }
            : moves.TryGetValue(new EntryAddress(holder, reference.HolderSubIndex), out to) ? reference with { HolderSubIndex = to.SubIndex }
            : reference;
    }

    // An entry goes where another one was only after that one has left: upwards the last goes first.
    private static IReadOnlyList<EntryAddress> LeavingRoom(IReadOnlyList<EntryAddress> entries, int distance)
        => distance > 0 ? [.. entries.Reverse()] : entries;

    // By address, without the sub-objects that go along with their object.
    private static List<EntryAddress> Leading(IEnumerable<EntryAddress> entries)
    {
        HashSet<EntryAddress> chosen = [.. entries];
        return [.. chosen
            .Where(e => e.SubIndex is null || !chosen.Contains(new EntryAddress(e.Index, null)))
            .OrderBy(e => e.Index)
            .ThenBy(e => e.SubIndex)];
    }

    private static List<EntryAddress> OfOneKind(IEnumerable<EntryAddress> entries)
    {
        List<EntryAddress> leading = Leading(entries);
        return leading.Select(e => e.SubIndex is null).Distinct().Count() == 1 ? leading : [];
    }

    private static bool AreObjects(List<EntryAddress> ofOneKind) => ofOneKind.Count > 0 && ofOneKind[0].SubIndex is null;

    private static CanOpenObject Owner(DeviceDocument document, EntryAddress entry) => document.ObjectDictionary.Objects[entry.Index];
}

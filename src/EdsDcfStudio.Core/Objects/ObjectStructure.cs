using System.Globalization;
using System.Numerics;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// Adds, moves, duplicates and removes objects and sub-objects in the object dictionary of a
/// document, keeping what follows from it up to date: the object lists (<c>[MandatoryObjects]</c>,
/// <c>[OptionalObjects]</c>, <c>[ManufacturerObjects]</c>), <c>SubNumber</c> and the default value
/// of sub-index 0. EdsDcfNet derives none of these
/// (docs/decisions/0017-object-lists-and-structure-changes.md).
/// </summary>
public static class ObjectStructure
{
    /// <summary>The smallest index an object with data can be added at: the communication profile area starts here.</summary>
    public const ushort LowestIndex = 0x1000;

    /// <summary>The largest index of a data type definition; CiA 301 reserves 0260h to 0FFFh.</summary>
    public const ushort HighestDataTypeIndex = 0x025F;

    /// <summary>The largest sub-index a sub-object can be added at; 0xFF has a meaning of its own.</summary>
    public const byte HighestSubIndex = 0xFE;

    /// <summary>The name of sub-index 0 of a new ARRAY or RECORD, as CiA 301 calls it; text of the file, not of the UI.</summary>
    public const string SubZeroName = "Highest sub-index supported";

    // CiA 306-1: the objects every device has are listed in [MandatoryObjects].
    private static readonly ushort[] MandatoryIndexes = [0x1000, 0x1001, 0x1018];

    /// <summary>The object types a new object can have.</summary>
    public static IReadOnlyList<byte> NewObjectTypes { get; } =
        [CanOpenObjectType.Var, CanOpenObjectType.Array, CanOpenObjectType.Record, CanOpenObjectType.Domain, CanOpenObjectType.DefType,
            CanOpenObjectType.DefStruct];

    /// <summary>The CiA 301 basic data types a new object or sub-object can have.</summary>
    public static IReadOnlyList<ushort> NewDataTypes { get; } =
    [
        CanOpenDataType.Boolean,
        CanOpenDataType.Integer8, CanOpenDataType.Integer16, CanOpenDataType.Integer32, CanOpenDataType.Integer64,
        CanOpenDataType.Unsigned8, CanOpenDataType.Unsigned16, CanOpenDataType.Unsigned32, CanOpenDataType.Unsigned64,
        CanOpenDataType.Real32, CanOpenDataType.Real64,
        CanOpenDataType.VisibleString, CanOpenDataType.OctetString, CanOpenDataType.UnicodeString,
        CanOpenDataType.Domain,
    ];

    /// <summary>Whether an object of this type defines a data type, and so belongs in 0001h to 025Fh.</summary>
    public static bool DefinesDataType(byte objectType) => objectType is CanOpenObjectType.DefType or CanOpenObjectType.DefStruct;

    /// <summary>Whether an object of this type is made of sub-objects: ARRAY, RECORD and DEFSTRUCT.</summary>
    public static bool HasSubObjects(byte objectType) => objectType is CanOpenObjectType.Array or CanOpenObjectType.Record or CanOpenObjectType.DefStruct;

    /// <summary>
    /// Whether an object of this type can be put at <paramref name="index"/>: a data type definition
    /// in 0001h to 025Fh, every other object from 1000h up (CiA 301).
    /// </summary>
    public static bool IsIndexFor(byte objectType, ushort index)
        => DefinesDataType(objectType) ? index is > 0 and <= HighestDataTypeIndex : index >= LowestIndex;

    /// <summary>
    /// A new object: a VAR of <paramref name="dataType"/> with access <c>rw</c> and no PDO mapping,
    /// an ARRAY, RECORD or DEFSTRUCT that has sub-index 0 only, a DOMAIN with access <c>rw</c>, or a DEFTYPE
    /// with access <c>ro</c> (what is read there is the length of the type).
    /// </summary>
    /// <param name="index">The index.</param>
    /// <param name="name">The parameter name.</param>
    /// <param name="objectType">One of <see cref="NewObjectTypes"/>.</param>
    /// <param name="dataType">The data type of a VAR or DEFTYPE; not used for the other types.</param>
    public static CanOpenObject CreateObject(ushort index, string name, byte objectType, ushort dataType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!NewObjectTypes.Contains(objectType))
        {
            throw new ArgumentOutOfRangeException(nameof(objectType), objectType, "Objects of this type cannot be created.");
        }

        var created = new CanOpenObject { Index = index, ParameterName = name, ObjectType = objectType };
        if (objectType is CanOpenObjectType.Var or CanOpenObjectType.Domain or CanOpenObjectType.DefType)
        {
            created.DataType = objectType == CanOpenObjectType.Domain ? CanOpenDataType.Domain : dataType;
            created.AccessType = objectType == CanOpenObjectType.DefType ? AccessType.ReadOnly : AccessType.ReadWrite;
            return created;
        }

        created.SubNumber = 1;
        created.SubObjects[0] = new CanOpenSubObject
        {
            SubIndex = 0,
            ParameterName = SubZeroName,
            ObjectType = CanOpenObjectType.Var,
            DataType = CanOpenDataType.Unsigned8,
            AccessType = AccessType.ReadOnly,
            DefaultValue = "0",
        };
        return created;
    }

    /// <summary>
    /// Adds <paramref name="added"/> to the object dictionary and to the end of the list its index
    /// belongs in.
    /// </summary>
    /// <exception cref="ArgumentException">The index is taken.</exception>
    public static StructureChange AddObject(DeviceDocument document, CanOpenObject added)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(added);
        ObjectDictionary dictionary = document.ObjectDictionary;
        if (dictionary.Objects.ContainsKey(added.Index))
        {
            throw new ArgumentException($"Object {ObjectDescriptions.Index(added.Index)} exists already.", nameof(added));
        }

        List<ushort> list = ListFor(dictionary, added.Index);
        bool listed = false;
        return new StructureChange(
            added.Index,
            null,
            () =>
            {
                dictionary.Objects.Add(added.Index, added);

                // A list that names the index without an object for it (a broken file) is not made to name it twice.
                listed = !Lists(dictionary).Any(l => l.Contains(added.Index));
                if (listed)
                {
                    list.Add(added.Index);
                }
            },
            () =>
            {
                dictionary.Objects.Remove(added.Index);
                if (listed)
                {
                    list.RemoveAt(list.LastIndexOf(added.Index));
                }
            });
    }

    /// <summary>
    /// Removes the object at <paramref name="index"/>: from the dictionary, from every object list
    /// that names it, and the sections of the file that belong to it and that the library keeps as
    /// they are (<c>[1018ObjectLinks]</c> and the like).
    /// </summary>
    /// <exception cref="ArgumentException">There is no such object.</exception>
    public static StructureChange RemoveObject(DeviceDocument document, ushort index)
    {
        ArgumentNullException.ThrowIfNull(document);
        ObjectDictionary dictionary = document.ObjectDictionary;
        if (!dictionary.Objects.TryGetValue(index, out CanOpenObject? removed))
        {
            throw new ArgumentException($"There is no object {ObjectDescriptions.Index(index)}.", nameof(index));
        }

        Dictionary<string, Dictionary<string, string>> sections = SectionsOf(document);
        List<(List<ushort> List, int Position)> entries = [];
        List<KeyValuePair<string, Dictionary<string, string>>> kept = [];
        return new StructureChange(
            index,
            null,
            () =>
            {
                entries.Clear();
                foreach (List<ushort> list in Lists(dictionary))
                {
                    for (int position = list.IndexOf(index); position >= 0; position = list.IndexOf(index))
                    {
                        list.RemoveAt(position);
                        entries.Add((list, position));
                    }
                }

                kept = [.. sections.Where(s => BelongsTo(s.Key, index))];
                foreach (string name in kept.Select(s => s.Key))
                {
                    sections.Remove(name);
                }

                dictionary.Objects.Remove(index);
            },
            () =>
            {
                dictionary.Objects.Add(index, removed);
                for (int i = entries.Count - 1; i >= 0; i--)
                {
                    entries[i].List.Insert(entries[i].Position, index);
                }

                foreach ((string name, Dictionary<string, string> values) in kept)
                {
                    sections[name] = values;
                }
            });
    }

    /// <summary>
    /// Whether the object can be moved to another index: not one of the mandatory objects 1000h,
    /// 1001h and 1018h, and without sections of the file that would not go with it. The library
    /// writes the sections of the object anew under the new index, and of those it keeps as raw text
    /// only <c>[xxxxObjectLinks]</c> with nothing but the links. The model of a DCF does not hold that
    /// text, so the file is asked whether the library has read every link of it
    /// (docs/decisions/0017-object-lists-and-structure-changes.md).
    /// </summary>
    public static bool CanMoveObject(DeviceDocument document, ushort index)
    {
        ArgumentNullException.ThrowIfNull(document);
        return !MandatoryIndexes.Contains(index)
            && document.ObjectDictionary.Objects.TryGetValue(index, out CanOpenObject? moved)
            && SectionsOf(document).Where(s => BelongsTo(s.Key, index)).All(s => IsWrittenFromObject(s.Key, s.Value, moved))
            && (document.Format != DeviceDescriptionFormat.Dcf || ObjectLinkList.CanEdit(document, moved));
    }

    /// <summary>
    /// Moves the object at <paramref name="index"/> with everything it says to
    /// <paramref name="newIndex"/>: it leaves the dictionary, the lists and the sections of the file
    /// as <see cref="RemoveObject"/> does, and a copy is added as <see cref="AddObject"/> does.
    /// PDO mapping entries, members of a DEFSTRUCT, data types and object links that name the old index follow, as part of the same
    /// change; <see cref="StructureChange.ReferencesFollowed"/> counts them.
    /// </summary>
    /// <exception cref="InvalidOperationException">The object cannot be moved; see <see cref="CanMoveObject"/>.</exception>
    /// <exception cref="ArgumentException">The new index is taken, by an object or by sections of the file, or not one for this object type.</exception>
    public static StructureChange MoveObject(DeviceDocument document, ushort index, ushort newIndex)
        => MoveObject(document, index, newIndex, null);

    // finalIndex: see MoveReferences.OfObject.
    internal static StructureChange MoveObject(DeviceDocument document, ushort index, ushort newIndex, Func<ushort, ushort>? finalIndex)
    {
        if (!CanMoveObject(document, index))
        {
            throw new InvalidOperationException($"Object {ObjectDescriptions.Index(index)} cannot be moved.");
        }

        if (!IsIndexFor(document.ObjectDictionary.Objects[index].ObjectType, newIndex) || SectionsOf(document).Keys.Any(s => BelongsTo(s, newIndex)))
        {
            throw new ArgumentException($"Index {ObjectDescriptions.Index(newIndex)} cannot be used.", nameof(newIndex));
        }

        // A copy, not the same instance with another index: whoever holds the object, or an entry
        // made for it, keeps one with the old address for the time after a revert.
        CanOpenObject moved = ObjectCopy.To(document.ObjectDictionary.Objects[index], newIndex);
        StructureChange add = AddObject(document, moved);
        StructureChange remove = RemoveObject(document, index);
        MoveReferences references = MoveReferences.OfObject(document, index, moved, finalIndex);
        return new StructureChange(
            newIndex,
            null,
            () =>
            {
                remove.Apply();
                add.Apply();
                references.Apply();
            },
            () =>
            {
                references.Revert();
                add.Revert();
                remove.Revert();
            })
        {
            ReferencesFollowed = references.Count,
        };
    }

    /// <summary>
    /// Whether the sub-object can be moved to another sub-index of its object: not sub-index 0 or
    /// FFh, not in the compact form, and there is a free sub-index.
    /// </summary>
    public static bool CanMoveSubObject(DeviceDocument document, CanOpenObject target, byte subIndex)
    {
        ArgumentNullException.ThrowIfNull(target);
        return IsMovableSubObject(target, subIndex) && NextFreeSubIndex(document, target) is not null;
    }

    /// <summary>
    /// Moves a sub-object to another, free sub-index of its object. <c>SubNumber</c> stays, as the
    /// count does; sub-index 0 follows the highest sub-index. PDO mapping entries that name the old
    /// sub-index follow, as part of the same change.
    /// </summary>
    /// <exception cref="InvalidOperationException">The sub-object cannot be moved; see <see cref="CanMoveSubObject"/>.</exception>
    /// <exception cref="ArgumentException">The new sub-index is not in 01h … FEh or not free.</exception>
    public static StructureChange MoveSubObject(DeviceDocument document, CanOpenObject target, byte subIndex, byte newSubIndex)
    {
        if (!CanMoveSubObject(document, target, subIndex))
        {
            throw new InvalidOperationException($"Sub-index {subIndex} of {ObjectDescriptions.Index(target.Index)} cannot be moved.");
        }

        if (newSubIndex is 0 or > HighestSubIndex
            || target.SubObjects.ContainsKey(newSubIndex)
            || UnloadedSubIndexes(document, target.Index).Contains(newSubIndex))
        {
            throw new ArgumentException($"Sub-index {newSubIndex} of {ObjectDescriptions.Index(target.Index)} cannot be used.", nameof(newSubIndex));
        }

        CanOpenSubObject original = target.SubObjects[subIndex];
        CanOpenSubObject moved = ObjectCopy.To(original, newSubIndex);
        StructureChange move = SubObjectChange(
            target,
            newSubIndex,
            () =>
            {
                target.SubObjects.Remove(subIndex);
                target.SubObjects.Add(newSubIndex, moved);
            },
            () =>
            {
                target.SubObjects.Remove(newSubIndex);
                target.SubObjects.Add(subIndex, original);
            },
            recount: false);
        MoveReferences references = MoveReferences.OfSubObject(document, target, subIndex, moved);
        return new StructureChange(
            target.Index,
            newSubIndex,
            () =>
            {
                move.Apply();
                references.Apply();
            },
            () =>
            {
                references.Revert();
                move.Revert();
            })
        {
            ReferencesFollowed = references.Count,
        };
    }

    /// <summary>
    /// Whether the sub-object can be copied to another sub-index: not sub-index 0 or FFh, and the
    /// object takes another sub-object (<see cref="CanAddSubObject"/>).
    /// </summary>
    public static bool CanDuplicateSubObject(DeviceDocument document, CanOpenObject target, byte subIndex)
    {
        ArgumentNullException.ThrowIfNull(target);
        return IsMovableSubObject(target, subIndex) && CanAddSubObject(document, target);
    }

    /// <summary>Puts a copy of the sub-object, with the same name and attributes, at the next free sub-index.</summary>
    /// <exception cref="InvalidOperationException">The sub-object cannot be duplicated; see <see cref="CanDuplicateSubObject"/>.</exception>
    public static StructureChange DuplicateSubObject(DeviceDocument document, CanOpenObject target, byte subIndex)
    {
        if (!CanDuplicateSubObject(document, target, subIndex))
        {
            throw new InvalidOperationException($"Sub-index {subIndex} of {ObjectDescriptions.Index(target.Index)} cannot be duplicated.");
        }

        byte free = NextFreeSubIndex(document, target)!.Value;
        CanOpenSubObject copy = ObjectCopy.To(target.SubObjects[subIndex], free);
        return SubObjectChange(target, free, () => target.SubObjects.Add(free, copy), () => target.SubObjects.Remove(free));
    }

    /// <summary>
    /// Whether sub-objects can be added to the object: an ARRAY, RECORD or DEFSTRUCT that is not stored in the
    /// compact form and has a free sub-index.
    /// </summary>
    public static bool CanAddSubObject(DeviceDocument document, CanOpenObject target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return HasSubObjects(target.ObjectType)
            && !IsCompact(target)
            && NextFreeSubIndex(document, target) is not null;
    }

    /// <summary>
    /// Whether the sub-object can be removed on its own: not sub-index 0, and not from an object in
    /// the compact form, whose sub-objects the file does not list one by one.
    /// </summary>
    public static bool CanRemoveSubObject(CanOpenObject target, byte subIndex)
    {
        ArgumentNullException.ThrowIfNull(target);
        return subIndex != 0 && !IsCompact(target) && target.SubObjects.ContainsKey(subIndex);
    }

    /// <summary>
    /// <see langword="true"/> for an object stored with <c>CompactSubObj</c>. Its sub-objects cannot
    /// be added or removed: EdsDcfNet makes them up again from the object when it reads the file.
    /// <see cref="ExpandCompactObject"/> ends that.
    /// </summary>
    public static bool IsCompact(CanOpenObject target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.CompactSubObj is > 0;
    }

    /// <summary>
    /// Whether an object stored with <c>CompactSubObj</c> can be written as single sub-objects: an
    /// ARRAY, RECORD or VAR whose members all name a data type (a section without one would have to make
    /// one up), and no sub-object section of the file that the library did not load.
    /// </summary>
    public static bool CanExpandCompactObject(DeviceDocument document, CanOpenObject target)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(target);
        return IsCompact(target)
            && target.ObjectType is CanOpenObjectType.Array or CanOpenObjectType.Record or CanOpenObjectType.Var
            && target.SubObjects.All(s => s.Key == 0 || s.Value.DataType > 0)
            && UnloadedSubIndexes(document, target.Index).Count == 0;
    }

    /// <summary>
    /// Gives up the compact form of the object at <paramref name="index"/>: a save then writes one
    /// section per sub-object and no <c>CompactSubObj</c>, <c>[xxxxName]</c> or <c>[xxxxValue]</c>.
    /// The sub-objects stay as they are. What the object said for all of them (type, access,
    /// default value, PDO mapping) is in each of them already, and is taken from the object, which
    /// has it from then on no more than any other ARRAY or RECORD. Its limits, which the library
    /// does not hand to the sub-objects, are given to those without their own. A VAR, which must not
    /// have sub-objects, becomes the ARRAY that its elements of one data type are.
    /// </summary>
    /// <exception cref="InvalidOperationException">It cannot be expanded; see <see cref="CanExpandCompactObject"/>.</exception>
    /// <exception cref="ArgumentException">There is no such object.</exception>
    public static StructureChange ExpandCompactObject(DeviceDocument document, ushort index)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!document.ObjectDictionary.Objects.TryGetValue(index, out CanOpenObject? original))
        {
            throw new ArgumentException($"There is no object {ObjectDescriptions.Index(index)}.", nameof(index));
        }

        if (!CanExpandCompactObject(document, original))
        {
            throw new InvalidOperationException($"Object {ObjectDescriptions.Index(index)} cannot be expanded.");
        }

        // Another instance takes the object's place, so that a revert is exact. Sub-objects that
        // do not change are the same instances in both, as with a change of the type.
        CanOpenObject expanded = ObjectCopy.To(original, index);
        foreach ((byte subIndex, CanOpenSubObject sub) in original.SubObjects)
        {
            bool takesLow = subIndex is not (0 or 0xFF) && string.IsNullOrEmpty(sub.LowLimit) && !string.IsNullOrEmpty(original.LowLimit);
            bool takesHigh = subIndex is not (0 or 0xFF) && string.IsNullOrEmpty(sub.HighLimit) && !string.IsNullOrEmpty(original.HighLimit);
            if (takesLow || takesHigh)
            {
                CanOpenSubObject limited = expanded.SubObjects[subIndex];
                limited.LowLimit = takesLow ? original.LowLimit : sub.LowLimit;
                limited.HighLimit = takesHigh ? original.HighLimit : sub.HighLimit;
            }
            else
            {
                expanded.SubObjects[subIndex] = sub;
            }
        }

        expanded.CompactSubObj = null;
        if (expanded.ObjectType == CanOpenObjectType.Var)
        {
            expanded.ObjectType = CanOpenObjectType.Array;
        }

        expanded.SubNumber = (byte)expanded.SubObjects.Keys.Count(k => k != 0xFF);

        // As the file that the save writes is read again.
        expanded.DataType = null;
        expanded.AccessType = default;
        expanded.DefaultValue = null;
        expanded.LowLimit = null;
        expanded.HighLimit = null;
        expanded.PdoMappingMode = default;

        return new StructureChange(
            index,
            null,
            () => document.ObjectDictionary.Objects[index] = expanded,
            () => document.ObjectDictionary.Objects[index] = original);
    }

    /// <summary>The lowest sub-index above 0 that is free; <see langword="null"/> when all up to 0xFE are taken.</summary>
    public static byte? NextFreeSubIndex(DeviceDocument document, CanOpenObject target)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(target);
        return FreeSubIndexes(document, target).Cast<byte?>().FirstOrDefault();
    }

    // The free sub-indices from 01h to FEh, the lowest first.
    internal static IEnumerable<byte> FreeSubIndexes(DeviceDocument document, CanOpenObject target)
    {
        HashSet<int> unloaded = UnloadedSubIndexes(document, target.Index);
        return Enumerable.Range(1, HighestSubIndex)
            .Where(i => !target.SubObjects.ContainsKey((byte)i) && !unloaded.Contains(i))
            .Select(i => (byte)i);
    }

    // The sub-indices that only the text of the file uses. A section the reader did not load is in
    // the way as much as a sub-object, however its number is written: [1018sub1], [1018sub01],
    // [1018SUB0a].
    internal static HashSet<int> UnloadedSubIndexes(DeviceDocument document, ushort index)
        => [.. SectionsOf(document).Keys.Select(section => SubIndexOf(section, index)).Where(subIndex => subIndex >= 0)];

    // The sub-index a section of this object is for; -1 for any other section.
    private static int SubIndexOf(string section, ushort index)
        => TryGetRest(section, index, out ReadOnlySpan<char> rest) && TryParseSubSuffix(rest, out byte subIndex) ? subIndex : -1;

    /// <summary>
    /// The data type the sub-objects of an ARRAY have, taken from its lowest element (the first
    /// sub-index above 0 that names a type); <see langword="null"/> for another object type or an
    /// ARRAY without such an element.
    /// </summary>
    public static ushort? ElementDataType(CanOpenObject target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.ObjectType != CanOpenObjectType.Array)
        {
            return null;
        }

        CanOpenSubObject? first = target.SubObjects
            .Where(s => s.Key != 0 && s.Value.DataType is > 0)
            .OrderBy(s => s.Key)
            .Select(s => s.Value)
            .FirstOrDefault();
        return first?.DataType;
    }

    /// <summary>Adds a sub-object with access <c>rw</c> at the next free sub-index of an ARRAY or RECORD, or a member to a DEFSTRUCT.</summary>
    /// <exception cref="InvalidOperationException">The object takes no sub-object; see <see cref="CanAddSubObject"/>.</exception>
    public static StructureChange AddSubObject(DeviceDocument document, CanOpenObject target, string name, ushort dataType)
    {
        if (!CanAddSubObject(document, target))
        {
            throw new InvalidOperationException($"No sub-object can be added to {ObjectDescriptions.Index(target.Index)}.");
        }

        return AddSubObject(document, target, name, dataType, NextFreeSubIndex(document, target)!.Value);
    }

    /// <summary>
    /// Adds a sub-object with access <c>rw</c> at <paramref name="subIndex"/> of an ARRAY or RECORD, or
    /// a member of <paramref name="dataType"/> to a DEFSTRUCT, which reads as the index of that type.
    /// The sub-indices below it may stay free; <c>SubNumber</c> counts the sub-objects, and sub-index 0
    /// follows the highest sub-index.
    /// </summary>
    /// <exception cref="InvalidOperationException">The object takes no sub-object; see <see cref="CanAddSubObject"/>.</exception>
    /// <exception cref="ArgumentException">The sub-index is not in 01h … FEh or not free.</exception>
    public static StructureChange AddSubObject(DeviceDocument document, CanOpenObject target, string name, ushort dataType, byte subIndex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!CanAddSubObject(document, target))
        {
            throw new InvalidOperationException($"No sub-object can be added to {ObjectDescriptions.Index(target.Index)}.");
        }

        if (subIndex is 0 or > HighestSubIndex
            || target.SubObjects.ContainsKey(subIndex)
            || UnloadedSubIndexes(document, target.Index).Contains(subIndex))
        {
            throw new ArgumentException($"Sub-index {subIndex} of {ObjectDescriptions.Index(target.Index)} cannot be used.", nameof(subIndex));
        }

        CanOpenSubObject added = target.ObjectType == CanOpenObjectType.DefStruct ? StructureDefinition.NewMember(subIndex, name, dataType) : new CanOpenSubObject
        {
            SubIndex = subIndex,
            ParameterName = name,
            ObjectType = CanOpenObjectType.Var,
            DataType = dataType,
            AccessType = AccessType.ReadWrite,
        };
        return SubObjectChange(target, subIndex, () => target.SubObjects.Add(subIndex, added), () => target.SubObjects.Remove(subIndex));
    }

    /// <summary>
    /// Whether a sub-object that is described elsewhere can be put at <paramref name="subIndex"/>,
    /// which may be 0: the object has sub-objects of its own, listed one by one, and neither they
    /// nor a section of the file use the sub-index.
    /// </summary>
    internal static bool CanInsertSubObject(DeviceDocument document, CanOpenObject target, byte subIndex)
        => HasSubObjects(target.ObjectType)
            && !IsCompact(target)
            && !target.SubObjects.ContainsKey(subIndex)
            && !UnloadedSubIndexes(document, target.Index).Contains(subIndex);

    /// <summary>Puts <paramref name="added"/> at its sub-index; see <see cref="CanInsertSubObject"/>.</summary>
    /// <exception cref="InvalidOperationException">It cannot be put there.</exception>
    internal static StructureChange InsertSubObject(DeviceDocument document, CanOpenObject target, CanOpenSubObject added)
    {
        byte subIndex = added.SubIndex;
        if (!CanInsertSubObject(document, target, subIndex))
        {
            throw new InvalidOperationException($"Sub-index {subIndex} of {ObjectDescriptions.Index(target.Index)} cannot be added.");
        }

        return SubObjectChange(target, subIndex, () => target.SubObjects.Add(subIndex, added), () => target.SubObjects.Remove(subIndex));
    }

    /// <summary>Removes a sub-object. The other sub-objects keep their sub-indices.</summary>
    /// <exception cref="InvalidOperationException">The sub-object cannot be removed; see <see cref="CanRemoveSubObject"/>.</exception>
    public static StructureChange RemoveSubObject(DeviceDocument document, CanOpenObject target, byte subIndex)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!CanRemoveSubObject(target, subIndex))
        {
            throw new InvalidOperationException($"Sub-index {subIndex} of {ObjectDescriptions.Index(target.Index)} cannot be removed.");
        }

        CanOpenSubObject removed = target.SubObjects[subIndex];
        return SubObjectChange(target, subIndex, () => target.SubObjects.Remove(subIndex), () => target.SubObjects.Add(subIndex, removed));
    }

    private static bool IsMovableSubObject(CanOpenObject target, byte subIndex)
        => subIndex is not (0 or 0xFF) && !IsCompact(target) && target.SubObjects.ContainsKey(subIndex);

    // Whether the writer makes the whole section up again from the object: an ObjectLinks section
    // that says nothing but the object's links.
    private static bool IsWrittenFromObject(string section, Dictionary<string, string> values, CanOpenObject owner)
        => section.Equals(string.Create(CultureInfo.InvariantCulture, $"{owner.Index:X}ObjectLinks"), StringComparison.OrdinalIgnoreCase)
            && values.Keys.All(key => key.Equals("ObjectLinks", StringComparison.OrdinalIgnoreCase)
                || (int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out int number)
                    && number >= 1 && number <= owner.ObjectLinks.Count));

    // Around a change of the sub-objects: SubNumber counts them, and sub-index 0 names the highest one.
    // A move leaves SubNumber as the file has it, since the count stays.
    private static StructureChange SubObjectChange(CanOpenObject target, byte subIndex, Action change, Action undo, bool recount = true)
    {
        byte? subNumber = null;
        CanOpenSubObject? zero = null;
        string? zeroDefault = null;
        return new StructureChange(
            target.Index,
            subIndex,
            () =>
            {
                subNumber = target.SubNumber;
                zero = target.SubObjects.GetValueOrDefault((byte)0);
                zeroDefault = zero?.DefaultValue;
                byte highest = Highest(target);

                change();

                // FFh is not counted (CiA 306).
                if (recount && subNumber is not null)
                {
                    target.SubNumber = (byte)target.SubObjects.Keys.Count(k => k != 0xFF);
                }

                if (zero is not null && Following(zeroDefault, highest, Highest(target)) is { } followed)
                {
                    zero.DefaultValue = followed;
                }
            },
            () =>
            {
                undo();
                target.SubNumber = subNumber;
                if (zero is not null)
                {
                    zero.DefaultValue = zeroDefault;
                }
            });
    }

    internal static byte Highest(CanOpenObject target)
        => target.SubObjects.Keys.Where(k => k != 0xFF).DefaultIfEmpty((byte)0).Max();

    // The new default value of sub-index 0 when it named the highest sub-index before, in the same
    // spelling (hexadecimal or decimal); null when it did not, and is left as it is.
    private static string? Following(string? value, byte before, byte after)
    {
        string? text = value?.Trim();
        if (string.IsNullOrEmpty(text) || !ValueNotation.TryParseInteger(text, out BigInteger number) || number != before)
        {
            return null;
        }

        return Spell(text, after);
    }

    // A number in the spelling of another one: hexadecimal of at least that width, or decimal.
    internal static string Spell(string like, byte value)
    {
        if (!like.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        string digits = value.ToString("X", CultureInfo.InvariantCulture).PadLeft(like.Length - 2, '0');
        return like[..2] + digits;
    }

    // Where a new object is listed (CiA 306-1).
    internal static List<ushort> ListFor(ObjectDictionary dictionary, ushort index)
    {
        if (MandatoryIndexes.Contains(index))
        {
            return dictionary.MandatoryObjects;
        }

        return ObjectAreas.Of(index) == ObjectArea.Manufacturer ? dictionary.ManufacturerObjects : dictionary.OptionalObjects;
    }

    internal static List<ushort>[] Lists(ObjectDictionary dictionary)
        => [dictionary.MandatoryObjects, dictionary.OptionalObjects, dictionary.ManufacturerObjects];

    internal static Dictionary<string, Dictionary<string, string>> SectionsOf(DeviceDocument document)
        => document.DataSheet?.AdditionalSections ?? document.Configuration!.AdditionalSections;

    // Whether a section the library keeps as raw text is one of the object's: [1018], [1018sub1],
    // [1018Name], [1018Value], [1018Denotation] or [1018ObjectLinks], in any case. A name that only
    // begins like one of them ([1018Subnet], [1018Names]) is someone else's and is left alone.
    internal static bool BelongsTo(string section, ushort index)
    {
        if (!TryGetRest(section, index, out ReadOnlySpan<char> rest))
        {
            // "1018Denotation": "De" is hexadecimal as well, so look for the suffix from the end too.
            return HasSuffix(section, index, "Denotation");
        }

        return rest.IsEmpty
            || TryParseSubSuffix(rest, out _)
            || rest.Equals("Name", StringComparison.OrdinalIgnoreCase)
            || rest.Equals("Value", StringComparison.OrdinalIgnoreCase)
            || rest.Equals("ObjectLinks", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Reads what follows the index in the name of a sub-object's section: <c>sub</c> and one or two
    /// hexadecimal digits, in any case, and nothing else.
    /// </summary>
    /// <param name="rest">The section name without its index.</param>
    /// <param name="subIndex">The sub-index the name stands for.</param>
    internal static bool TryParseSubSuffix(ReadOnlySpan<char> rest, out byte subIndex)
    {
        subIndex = 0;
        return rest.Length is 4 or 5
            && rest.StartsWith("sub", StringComparison.OrdinalIgnoreCase)
            // AllowHexSpecifier takes hexadecimal digits only: no sign and no white space.
            && byte.TryParse(rest[3..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out subIndex);
    }

    // What follows the index in a section name that begins with it.
    private static bool TryGetRest(string section, ushort index, out ReadOnlySpan<char> rest)
    {
        int digits = 0;
        while (digits < section.Length && char.IsAsciiHexDigit(section[digits]))
        {
            digits++;
        }

        rest = section.AsSpan(digits);
        return digits > 0
            && ushort.TryParse(section.AsSpan(0, digits), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort found)
            && found == index;
    }

    private static bool HasSuffix(string section, ushort index, string suffix)
        => section.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            && ushort.TryParse(section.AsSpan(0, section.Length - suffix.Length), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort found)
            && found == index;
}

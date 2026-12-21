using System.Globalization;
using System.Numerics;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// Adds and removes objects and sub-objects in the object dictionary of a document, keeping what
/// follows from it up to date: the object lists (<c>[MandatoryObjects]</c>,
/// <c>[OptionalObjects]</c>, <c>[ManufacturerObjects]</c>), <c>SubNumber</c> and the default value
/// of sub-index 0. EdsDcfNet derives none of these
/// (docs/decisions/0017-object-lists-and-structure-changes.md).
/// </summary>
public static class ObjectStructure
{
    /// <summary>The smallest index an object can be added at: the communication profile area starts here.</summary>
    public const ushort LowestIndex = 0x1000;

    /// <summary>The largest sub-index a sub-object can be added at; 0xFF has a meaning of its own.</summary>
    public const byte HighestSubIndex = 0xFE;

    /// <summary>The name of sub-index 0 of a new ARRAY or RECORD, as CiA 301 calls it; text of the file, not of the UI.</summary>
    public const string SubZeroName = "Highest sub-index supported";

    // CiA 306-1: the objects every device has are listed in [MandatoryObjects].
    private static readonly ushort[] MandatoryIndexes = [0x1000, 0x1001, 0x1018];

    /// <summary>The object types a new object can have.</summary>
    public static IReadOnlyList<byte> NewObjectTypes { get; } =
        [CanOpenObjectType.Var, CanOpenObjectType.Array, CanOpenObjectType.Record];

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

    /// <summary>
    /// A new object: a VAR of <paramref name="dataType"/> with access <c>rw</c> and no PDO mapping,
    /// or an ARRAY or RECORD that has sub-index 0 only.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <param name="name">The parameter name.</param>
    /// <param name="objectType">One of <see cref="NewObjectTypes"/>.</param>
    /// <param name="dataType">The data type of a VAR; not used for ARRAY and RECORD.</param>
    public static CanOpenObject CreateObject(ushort index, string name, byte objectType, ushort dataType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!NewObjectTypes.Contains(objectType))
        {
            throw new ArgumentOutOfRangeException(nameof(objectType), objectType, "Only VAR, ARRAY and RECORD can be created.");
        }

        var created = new CanOpenObject { Index = index, ParameterName = name, ObjectType = objectType };
        if (objectType == CanOpenObjectType.Var)
        {
            created.DataType = dataType;
            created.AccessType = AccessType.ReadWrite;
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
    /// Whether sub-objects can be added to the object: an ARRAY or RECORD that is not stored in the
    /// compact form and has a free sub-index.
    /// </summary>
    public static bool CanAddSubObject(DeviceDocument document, CanOpenObject target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.ObjectType is CanOpenObjectType.Array or CanOpenObjectType.Record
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
    /// </summary>
    public static bool IsCompact(CanOpenObject target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.CompactSubObj is > 0;
    }

    /// <summary>The lowest sub-index above 0 that is free; <see langword="null"/> when all up to 0xFE are taken.</summary>
    public static byte? NextFreeSubIndex(DeviceDocument document, CanOpenObject target)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(target);
        // A section the reader did not load (above SubNumber) is in the way as much as a sub-object,
        // however its number is written: [1018sub1], [1018sub01], [1018SUB0a].
        HashSet<int> unloaded = [];
        string prefix = string.Create(CultureInfo.InvariantCulture, $"{target.Index:X}sub");
        foreach (string section in SectionsOf(document).Keys)
        {
            if (section.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && int.TryParse(section.AsSpan(prefix.Length), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int number))
            {
                unloaded.Add(number);
            }
        }

        for (int i = 1; i <= HighestSubIndex; i++)
        {
            if (!target.SubObjects.ContainsKey((byte)i) && !unloaded.Contains(i))
            {
                return (byte)i;
            }
        }

        return null;
    }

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
            .Where(s => s.Key != 0 && s.Value.DataType != 0)
            .OrderBy(s => s.Key)
            .Select(s => s.Value)
            .FirstOrDefault();
        return first?.DataType;
    }

    /// <summary>Adds a sub-object with access <c>rw</c> at the next free sub-index of an ARRAY or RECORD.</summary>
    /// <exception cref="InvalidOperationException">The object takes no sub-object; see <see cref="CanAddSubObject"/>.</exception>
    public static StructureChange AddSubObject(DeviceDocument document, CanOpenObject target, string name, ushort dataType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!CanAddSubObject(document, target))
        {
            throw new InvalidOperationException($"No sub-object can be added to {ObjectDescriptions.Index(target.Index)}.");
        }

        byte subIndex = NextFreeSubIndex(document, target)!.Value;
        var added = new CanOpenSubObject
        {
            SubIndex = subIndex,
            ParameterName = name,
            ObjectType = CanOpenObjectType.Var,
            DataType = dataType,
            AccessType = AccessType.ReadWrite,
        };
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

    // Around a change of the sub-objects: SubNumber counts them, and sub-index 0 names the highest one.
    private static StructureChange SubObjectChange(CanOpenObject target, byte subIndex, Action change, Action undo)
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
                if (subNumber is not null)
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

    private static byte Highest(CanOpenObject target)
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

        if (!text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return after.ToString(CultureInfo.InvariantCulture);
        }

        string digits = after.ToString("X", CultureInfo.InvariantCulture).PadLeft(text.Length - 2, '0');
        return text[..2] + digits;
    }

    // Where a new object is listed (CiA 306-1).
    private static List<ushort> ListFor(ObjectDictionary dictionary, ushort index)
    {
        if (MandatoryIndexes.Contains(index))
        {
            return dictionary.MandatoryObjects;
        }

        return ObjectAreas.Of(index) == ObjectArea.Manufacturer ? dictionary.ManufacturerObjects : dictionary.OptionalObjects;
    }

    private static List<ushort>[] Lists(ObjectDictionary dictionary)
        => [dictionary.MandatoryObjects, dictionary.OptionalObjects, dictionary.ManufacturerObjects];

    internal static Dictionary<string, Dictionary<string, string>> SectionsOf(DeviceDocument document)
        => document.DataSheet?.AdditionalSections ?? document.Configuration!.AdditionalSections;

    // Whether a section the library keeps as raw text is one of the object's: [1018], [1018sub1],
    // [1018Name], [1018Value], [1018Denotation] or [1018ObjectLinks], in any case.
    internal static bool BelongsTo(string section, ushort index)
    {
        int digits = 0;
        while (digits < section.Length && char.IsAsciiHexDigit(section[digits]))
        {
            digits++;
        }

        if (digits == 0
            || !ushort.TryParse(section.AsSpan(0, digits), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort found)
            || found != index)
        {
            // "1018Denotation": "De" is hexadecimal as well, so look for the suffix from the end too.
            return HasSuffix(section, index, "Denotation");
        }

        string rest = section[digits..];
        return rest.Length == 0
            || rest.StartsWith("sub", StringComparison.OrdinalIgnoreCase)
            || rest.Equals("Name", StringComparison.OrdinalIgnoreCase)
            || rest.Equals("Value", StringComparison.OrdinalIgnoreCase)
            || rest.Equals("ObjectLinks", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasSuffix(string section, ushort index, string suffix)
        => section.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            && ushort.TryParse(section.AsSpan(0, section.Length - suffix.Length), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort found)
            && found == index;
}

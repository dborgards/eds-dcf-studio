using System.Globalization;
using System.Numerics;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Objects;

/// <summary>What kind of place names an object.</summary>
public enum ObjectReferenceKind
{
    /// <summary>An entry of a PDO mapping parameter (0x1600…0x17FF, 0x1A00…0x1BFF).</summary>
    PdoMapping,

    /// <summary>An entry of an SRDO mapping parameter (0x1381…0x13C0).</summary>
    SrdoMapping,

    /// <summary>An entry of an object scanner list (0x1FA0…0x1FCF), the objects a device sends in multiplexed PDOs.</summary>
    ScannerList,

    /// <summary>An entry of an object dispatching list (0x1FD0…0x1FFF): the object of this device that takes a value received.</summary>
    DispatchingList,

    /// <summary>A member of a DEFSTRUCT, whose value is the index of its data type.</summary>
    StructureMember,

    /// <summary>The key <c>DataType</c> of an object or sub-object, where the file itself defines that type.</summary>
    DataType,

    /// <summary>An entry of <c>[xxxxObjectLinks]</c>.</summary>
    ObjectLink,

    /// <summary>The key <c>InvertedSRAD</c> of an object or sub-object.</summary>
    InvertedSrad,

    /// <summary>The index range of a segment of <c>[DynamicChannels]</c>.</summary>
    DynamicChannel,

    /// <summary>An object that <c>[MxFixedObjects]</c> or <c>[MxSubExtends]</c> of a module lists.</summary>
    Module,
}

/// <summary>One place of a device description that names an object by its address.</summary>
/// <param name="Kind">What names it.</param>
/// <param name="HolderIndex">The object that holds the reference; <see langword="null"/> for a section that belongs to none.</param>
/// <param name="HolderSubIndex">The sub-object that holds it; <see langword="null"/> for the object itself.</param>
/// <param name="Module">The number of the module in whose sections the holder is; <see langword="null"/> for the device's own dictionary.</param>
/// <param name="Place">
/// The key that names it, as CiA 306 writes it (<c>DefaultValue</c>), the number of a link, or the
/// section and key where no object holds it. Never translated.
/// </param>
/// <param name="Index">The index named; for a range the first one.</param>
/// <param name="SubIndex">The sub-index named, the first one of a block; <see langword="null"/> where only an index is.</param>
/// <param name="LastIndex">The last index of a range; <paramref name="Index"/> for a single one.</param>
/// <param name="LastSubIndex">The last sub-index of a block; <paramref name="SubIndex"/> for a single one.</param>
public sealed record ObjectReference(
    ObjectReferenceKind Kind,
    ushort? HolderIndex,
    byte? HolderSubIndex,
    int? Module,
    string Place,
    ushort Index,
    byte? SubIndex,
    ushort LastIndex,
    byte? LastSubIndex)
{
    /// <summary>
    /// Whether the reference names the object, or the sub-object when <paramref name="subIndex"/> is
    /// given. One that names an index only is not one to a sub-object.
    /// </summary>
    public bool Names(ushort index, byte? subIndex)
        => index >= Index && index <= LastIndex && (subIndex is not { } sub || (sub >= SubIndex && sub <= LastSubIndex.GetValueOrDefault()));

    /// <summary>The same reference when entries, its holder perhaps among them, have moved.</summary>
    /// <param name="moves">Where each object or sub-object went.</param>
    public ObjectReference HeldAfter(IReadOnlyDictionary<EntryAddress, EntryAddress> moves)
    {
        ArgumentNullException.ThrowIfNull(moves);

        // What a module holds is not in the object dictionary.
        if (Module is not null || HolderIndex is not { } holder)
        {
            return this;
        }

        return moves.TryGetValue(new EntryAddress(holder, null), out EntryAddress to) ? this with { HolderIndex = to.Index, Kind = KindAt(to.Index) }
            : moves.TryGetValue(new EntryAddress(holder, HolderSubIndex), out to) ? this with { HolderSubIndex = to.SubIndex }
            : this;

        // What an entry of a list or mapping is depends on the index of the object it is in.
        ObjectReferenceKind KindAt(ushort index)
            => Kind is ObjectReferenceKind.ObjectLink or ObjectReferenceKind.InvertedSrad or ObjectReferenceKind.DataType ? Kind : ObjectReferences.ListKind(index) ?? Kind;
    }
}

/// <summary>
/// Finds the places of a device description that name an object: PDO and SRDO mappings, the lists of
/// multiplexed PDOs, the members of a DEFSTRUCT, data types, object links, <c>InvertedSRAD</c>, dynamic channels and modules
/// (docs/decisions/0035-where-used-and-references-left-behind.md).
/// </summary>
public static class ObjectReferences
{
    /// <summary>The keyword of a default value, as <see cref="ObjectReference.Place"/> has it.</summary>
    internal const string DefaultValue = "DefaultValue";

    /// <summary>The keyword of a configured value, as <see cref="ObjectReference.Place"/> has it.</summary>
    internal const string ParameterValue = "ParameterValue";

    /// <summary>The keyword of a data type, as <see cref="ObjectReference.Place"/> has it.</summary>
    internal const string DataType = "DataType";

    /// <summary>The references to an object, or to one of its sub-objects, in the order of the places that hold them.</summary>
    /// <param name="document">The document.</param>
    /// <param name="index">The object. It need not exist.</param>
    /// <param name="subIndex">The sub-object; <see langword="null"/> for the object and everything in it.</param>
    public static IReadOnlyList<ObjectReference> To(DeviceDocument document, ushort index, byte? subIndex)
        => [.. All(document).Where(r => r.Names(index, subIndex))];

    /// <summary>
    /// The references to an object or sub-object that would go on naming its old address if it were
    /// moved, because the studio cannot or does not change them.
    /// </summary>
    /// <param name="document">The document, which is not changed.</param>
    /// <param name="index">An object that can be moved, or the object of the sub-object.</param>
    /// <param name="subIndex">A sub-object that can be moved; <see langword="null"/> for the whole object.</param>
    public static IReadOnlyList<ObjectReference> StayingOnMove(DeviceDocument document, ushort index, byte? subIndex)
    {
        IReadOnlyList<ObjectReference> all = To(document, index, subIndex);
        if (all.Count == 0)
        {
            return all;
        }

        IReadOnlySet<(ushort Holder, byte? Sub, string Place)> followed = MoveReferences.Followed(document, index, subIndex);
        return [.. all.Where(r => r.Module is not null
            || r.Kind is ObjectReferenceKind.DynamicChannel or ObjectReferenceKind.Module
            || !followed.Contains((r.HolderIndex!.Value, r.HolderSubIndex, r.Place)))];
    }

    /// <summary>Every reference of the document, in the order of the places that hold them.</summary>
    /// <param name="document">The document.</param>
    public static IEnumerable<ObjectReference> All(DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        bool configured = document.Configuration is not null;
        byte? nodeId = document.Commissioning is { NodeId: > 0 and var id } ? id : null;
        return document.ObjectDictionary.Objects.Values.OrderBy(o => o.Index).SelectMany(o => Of(o, null, configured, nodeId))
            .Concat(OfDynamicChannels(document.DynamicChannels))
            .Concat(document.SupportedModules.SelectMany(m => OfModule(m, configured, nodeId)));
    }

    private static IEnumerable<ObjectReference> Of(CanOpenObject holder, int? module, bool configured, byte? nodeId)
    {
        if (EntryKind(holder, holder.Index) is { } kind)
        {
            foreach (ObjectReference entry in OfList(holder, kind, module, configured, nodeId))
            {
                yield return entry;
            }
        }

        if (OfDataType(holder.DataType, null) is { } type)
        {
            yield return type;
        }

        // The entries of a compact object have the type of the object, not one of their own.
        foreach (ObjectReference entryType in holder.SubObjects.Values.Where(_ => !ObjectStructure.IsCompact(holder)).OrderBy(s => s.SubIndex)
            .Select(s => OfDataType(s.DataType, s.SubIndex))
            .OfType<ObjectReference>())
        {
            yield return entryType;
        }

        for (int i = 0; i < holder.ObjectLinks.Count; i++)
        {
            ushort link = holder.ObjectLinks[i];
            yield return new ObjectReference(ObjectReferenceKind.ObjectLink, holder.Index, null, module, LinkPlace(i), link, null, link, null);
        }

        if (OfInvertedSrad(holder.InvertedSrad, holder.Index, null, module) is { } own)
        {
            yield return own;
        }

        foreach (ObjectReference inverted in holder.SubObjects.Values.OrderBy(s => s.SubIndex)
            .Select(s => OfInvertedSrad(s.InvertedSrad, holder.Index, s.SubIndex, module))
            .OfType<ObjectReference>())
        {
            yield return inverted;
        }

        ObjectReference? OfDataType(ushort? dataType, byte? subIndex)
            => dataType is { } index && IsDefinedByFile(index)
                ? new ObjectReference(ObjectReferenceKind.DataType, holder.Index, subIndex, module, DataType, index, null, index, null)
                : null;
    }

    /// <summary>
    /// Whether an index names a data type that only an object of the file can define. What CiA 301 defines
    /// at an index, such as UNSIGNED32, is meant with or without an object there.
    /// </summary>
    internal static bool IsDefinedByFile(BigInteger dataType)
        => dataType > 0 && dataType <= ObjectStructure.HighestDataTypeIndex && CanOpenDataType.GetName((ushort)dataType) is null;

    /// <summary>How <see cref="ObjectReference.Place"/> names a link, by its position in the model.</summary>
    internal static string LinkPlace(int position) => string.Create(CultureInfo.InvariantCulture, $"ObjectLinks {position + 1}");

    internal static ObjectReferenceKind? ListKind(ushort index) => index switch
    {
        _ when PdoMappingEntry.IsMappingParameter(index) => ObjectReferenceKind.PdoMapping,
        _ when PdoMappingEntry.IsSrdoMappingParameter(index) => ObjectReferenceKind.SrdoMapping,
        >= 0x1FA0 and <= 0x1FCF => ObjectReferenceKind.ScannerList,
        >= 0x1FD0 and <= 0x1FFF => ObjectReferenceKind.DispatchingList,
        _ => null,
    };

    /// <summary>What the sub-objects of an object name when it is at <paramref name="index"/>; <see langword="null"/> for nothing.</summary>
    internal static ObjectReferenceKind? EntryKind(CanOpenObject holder, ushort index)
        => ListKind(index) ?? (holder.ObjectType == CanOpenObjectType.DefStruct ? ObjectReferenceKind.StructureMember : null);

    // Sub-index 0 of such an object is the number of entries, FFh its structure. The default values
    // of a compact object are the object's own, one for all entries.
    private static IEnumerable<ObjectReference> OfList(CanOpenObject holder, ObjectReferenceKind kind, int? module, bool configured, byte? nodeId)
    {
        bool compact = ObjectStructure.IsCompact(holder);
        if (compact)
        {
            foreach (ObjectReference shared in Read(holder.DefaultValue, null, DefaultValue))
            {
                yield return shared;
            }
        }

        foreach (CanOpenSubObject entry in holder.SubObjects.Values.Where(s => s.SubIndex is not (0 or 0xFF)).OrderBy(s => s.SubIndex))
        {
            if (!compact)
            {
                foreach (ObjectReference byDefault in Read(entry.DefaultValue, entry.SubIndex, DefaultValue))
                {
                    yield return byDefault;
                }
            }

            if (configured)
            {
                foreach (ObjectReference set in Read(entry.ParameterValue, entry.SubIndex, ParameterValue))
                {
                    yield return set;
                }
            }
        }

        IEnumerable<ObjectReference> Read(string? raw, byte? subIndex, string place)
            => Targets(raw, kind, nodeId).Select(target
                => new ObjectReference(kind, holder.Index, subIndex, module, place, target.Index, target.First, target.Index, target.Last));
    }

    private static IEnumerable<(ushort Index, byte? First, byte? Last)> Targets(string? raw, ObjectReferenceKind kind, byte? nodeId)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            yield break;
        }

        if (ValueNotation.TryParseInteger(raw, out BigInteger literal))
        {
            if (Target(literal, kind) is { } target)
            {
                yield return target;
            }

            yield break;
        }

        // A carry out of the low byte can change the address. Group equal targets of this place only.
        string expression = raw.Trim();
        if (!expression.Contains("$NODEID", StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        ushort type = kind == ObjectReferenceKind.DispatchingList ? CanOpenDataType.Unsigned64 : CanOpenDataType.Unsigned32;
        bool unknownSubIndex = nodeId is null && kind == ObjectReferenceKind.ScannerList;
        (ushort Index, byte? First, byte? Last)? previous = null;
        for (int id = nodeId ?? 1; id <= (nodeId ?? CommissioningInput.MaxNodeId); id++)
        {
            if (ValueNotation.ResolveNodeIdNumber(expression, type, (byte)id) is { } number
                && Target(number, kind, unknownSubIndex) is { } current && !Nullable.Equals(current, previous))
            {
                yield return current;
                previous = current;
            }
        }
    }

    /// <summary>The address, or the block of sub-indices, that an entry of a mapping or list names; <see langword="null"/> for none.</summary>
    internal static (ushort Index, byte? First, byte? Last)? Target(BigInteger number, ObjectReferenceKind kind, bool unknownSubIndex = false)
    {
        if (kind == ObjectReferenceKind.StructureMember)
        {
            return IsDefinedByFile(number) ? ((ushort)number, null, null) : null;
        }

        bool isWide = kind == ObjectReferenceKind.DispatchingList;
        if (number <= 0 || number > (isWide ? ulong.MaxValue : uint.MaxValue))
        {
            return null;
        }

        // CiA 301: a mapping is index, sub-index, bit length; a scanner list has a block size, index
        // and sub-index; a dispatching list a block size, the address in this device and that in the
        // sending one, which is no reference to an object of this file.
        var value = (ulong)number;
        (ushort index, byte first, byte block) = kind switch
        {
            ObjectReferenceKind.ScannerList => ((ushort)(value >> 8), (byte)value, (byte)(value >> 24)),
            ObjectReferenceKind.DispatchingList => ((ushort)(value >> 40), (byte)(value >> 32), (byte)(value >> 56)),
            _ => ((ushort)(value >> 16), (byte)(value >> 8), (byte)1),
        };

        // Below 1000h a data type fills a gap in a PDO.
        if (index < 0x1000)
        {
            return null;
        }

        return unknownSubIndex
            ? (index, null, null)
            : (index, first, (byte)Math.Min(0xFF, first + Math.Max(1, (int)block) - 1));
    }

    private static ObjectReference? OfInvertedSrad(string? raw, ushort holder, byte? subIndex, int? module)
        => InvertedSrad.Parse(raw) is { } named
            ? new ObjectReference(
                ObjectReferenceKind.InvertedSrad, holder, subIndex, module, ObjectDescriptions.InvertedSradKeyword,
                named.Index, named.SubIndex, named.Index, named.SubIndex)
            : null;

    private static IEnumerable<ObjectReference> OfDynamicChannels(DynamicChannels? channels)
    {
        for (int i = 0; i < (channels?.Segments.Count ?? 0); i++)
        {
            string[] ends = (channels!.Segments[i].Range ?? string.Empty).Split('-', 2, StringSplitOptions.TrimEntries);
            if (IndexOf(ends[0]) is { } first && IndexOf(ends[^1]) is { } last)
            {
                string place = string.Create(CultureInfo.InvariantCulture, $"[DynamicChannels] Range{i + 1}");
                yield return new ObjectReference(ObjectReferenceKind.DynamicChannel, null, null, null, place, first, null, last, null);
            }
        }

        static ushort? IndexOf(string text)
            => ValueNotation.TryParseInteger(text, out BigInteger number) && number >= 0 && number <= ushort.MaxValue ? (ushort)number : null;
    }

    private static IEnumerable<ObjectReference> OfModule(ModuleInfo module, bool configured, byte? nodeId)
    {
        int number = module.ModuleNumber;
        return Listed(module.FixedObjects, "FixedObjects")
            .Concat(Listed(module.SubExtends, "SubExtends"))
            .Concat(module.FixedObjectDefinitions.Values.OrderBy(o => o.Index).SelectMany(o => Of(o, number, configured, nodeId)));

        IEnumerable<ObjectReference> Listed(IEnumerable<ushort> indexes, string section)
            => indexes.Select(i => new ObjectReference(
                ObjectReferenceKind.Module, null, null, number,
                string.Create(CultureInfo.InvariantCulture, $"[M{number}{section}]"), i, null, i, null));
    }
}

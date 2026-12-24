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
}

/// <summary>
/// Finds the places of a device description that name an object: PDO and SRDO mappings, the lists of
/// multiplexed PDOs, object links, <c>InvertedSRAD</c>, dynamic channels and modules
/// (docs/decisions/0035-where-used-and-references-left-behind.md).
/// </summary>
public static class ObjectReferences
{
    /// <summary>The keyword of a default value, as <see cref="ObjectReference.Place"/> has it.</summary>
    internal const string DefaultValue = "DefaultValue";

    /// <summary>The keyword of a configured value, as <see cref="ObjectReference.Place"/> has it.</summary>
    internal const string ParameterValue = "ParameterValue";

    // An expression in a file without a node-ID still names its object: the node-ID goes to the lowest
    // bits. In a scanner list these are the sub-index, which is then not known.
    private const byte AnyNodeId = 1;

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
            || r.Kind is not (ObjectReferenceKind.PdoMapping or ObjectReferenceKind.ObjectLink)
            || !followed.Contains((r.HolderIndex!.Value, r.HolderSubIndex, r.Place)))];
    }

    /// <summary>Every reference of the document.</summary>
    internal static IEnumerable<ObjectReference> All(DeviceDocument document)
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
        if (ListKind(holder.Index) is { } kind)
        {
            foreach (ObjectReference entry in OfList(holder, kind, module, configured, nodeId))
            {
                yield return entry;
            }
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
    }

    /// <summary>How <see cref="ObjectReference.Place"/> names a link, by its position in the model.</summary>
    internal static string LinkPlace(int position) => string.Create(CultureInfo.InvariantCulture, $"ObjectLinks {position + 1}");

    private static ObjectReferenceKind? ListKind(ushort index) => index switch
    {
        _ when PdoMappingEntry.IsMappingParameter(index) => ObjectReferenceKind.PdoMapping,
        >= 0x1381 and <= 0x13C0 => ObjectReferenceKind.SrdoMapping,
        >= 0x1FA0 and <= 0x1FCF => ObjectReferenceKind.ScannerList,
        >= 0x1FD0 and <= 0x1FFF => ObjectReferenceKind.DispatchingList,
        _ => null,
    };

    // Sub-index 0 of such an object is the number of entries, FFh its structure. The default values
    // of a compact object are the object's own, one for all entries.
    private static IEnumerable<ObjectReference> OfList(CanOpenObject holder, ObjectReferenceKind kind, int? module, bool configured, byte? nodeId)
    {
        bool compact = ObjectStructure.IsCompact(holder);
        if (compact && Read(holder.DefaultValue, null, DefaultValue) is { } shared)
        {
            yield return shared;
        }

        foreach (CanOpenSubObject entry in holder.SubObjects.Values.Where(s => s.SubIndex is not (0 or 0xFF)).OrderBy(s => s.SubIndex))
        {
            if (!compact && Read(entry.DefaultValue, entry.SubIndex, DefaultValue) is { } byDefault)
            {
                yield return byDefault;
            }

            if (configured && Read(entry.ParameterValue, entry.SubIndex, ParameterValue) is { } set)
            {
                yield return set;
            }
        }

        ObjectReference? Read(string? raw, byte? subIndex, string place)
            => Target(raw, kind, nodeId) is { } target
                ? new ObjectReference(kind, holder.Index, subIndex, module, place, target.Index, target.First, target.Index, target.Last)
                : null;
    }

    private static (ushort Index, byte? First, byte? Last)? Target(string? raw, ObjectReferenceKind kind, byte? nodeId)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        bool isWide = kind == ObjectReferenceKind.DispatchingList;
        bool isExpression = !ValueNotation.TryParseInteger(raw, out BigInteger number);
        if (isExpression)
        {
            number = ValueNotation.ResolveNodeIdNumber(raw.Trim(), isWide ? CanOpenDataType.Unsigned64 : CanOpenDataType.Unsigned32, nodeId ?? AnyNodeId)
                ?? BigInteger.Zero;
        }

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

        return isExpression && nodeId is null && kind == ObjectReferenceKind.ScannerList
            ? (index, null, null)
            : (index, first, (byte)Math.Min(0xFF, first + Math.Max(1, (int)block) - 1));
    }

    // Index and sub-index in one number: 0x610101 is 6101h, sub-index 01h.
    private static ObjectReference? OfInvertedSrad(string? raw, ushort holder, byte? subIndex, int? module)
        => ValueNotation.TryParseInteger(raw, out BigInteger number) && number >= 0x100000 && number <= 0xFFFFFF
            ? new ObjectReference(
                ObjectReferenceKind.InvertedSrad, holder, subIndex, module, "InvertedSRAD",
                (ushort)((uint)number >> 8), (byte)((uint)number & 0xFF), (ushort)((uint)number >> 8), (byte)((uint)number & 0xFF))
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

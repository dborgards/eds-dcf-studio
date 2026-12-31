using System.Globalization;
using EdsDcfNet.Models;
using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>Why an object cannot be mapped into an SRDO, or a mapping cannot be changed.</summary>
public enum SrdoMappingRefusal
{
    /// <summary>Nothing speaks against it.</summary>
    None,

    /// <summary>The file has no mapping parameter for the SRDO, or one whose pairs cannot be told: no number of entries, an odd one, or one is missing in between.</summary>
    NoMapping,

    /// <summary>The mapping parameter is stored with <c>CompactSubObj</c>: its entries have no values of their own to change.</summary>
    Compact,

    /// <summary>The device does not let its mapping be written, so a configuration cannot change it.</summary>
    Fixed,

    /// <summary>There is no such object, or <c>SRDOMapping</c> does not allow it.</summary>
    NotMappable,

    /// <summary><c>InvertedSRAD</c> of the object names no object that can carry its inverted data.</summary>
    NoInverted,

    /// <summary>The access type does not fit the direction of the SRDO.</summary>
    WrongDirection,

    /// <summary>Fewer bits of the frames are free than the object takes.</summary>
    NoRoom,

    /// <summary>All entries of the mapping parameter are in use, and it can be given no two others.</summary>
    NoEntryLeft,
}

/// <summary>
/// Maps objects into SRDOs, always as a pair: the object and the one that its <c>InvertedSRAD</c>
/// names. As with PDOs, the defaults of a device type change and the configured values of a
/// configuration. The signature is not touched here (<see cref="SrdoSignature"/>).
/// </summary>
public static class SrdoMapping
{
    /// <summary>Why the mapping of <paramref name="srdo"/> cannot be changed at all.</summary>
    /// <param name="document">The document.</param>
    /// <param name="srdo">An SRDO that was read from the document as it is now.</param>
    public static SrdoMappingRefusal WhyFixed(DeviceDocument document, Srdo srdo)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(srdo);
        if (Parameter(document, srdo) is not { } parameter || srdo.MappedCount is not { } count || count != 2 * srdo.Pairs.Count(p => p.Entries.Count() == 2))
        {
            return SrdoMappingRefusal.NoMapping;
        }

        if (ObjectStructure.IsCompact(parameter))
        {
            return SrdoMappingRefusal.Compact;
        }

        // The object may have become another one since the SRDO was read, a VAR without sub-objects for example.
        if (!parameter.SubObjects.TryGetValue(0, out CanOpenSubObject? number))
        {
            return SrdoMappingRefusal.NoMapping;
        }

        return document.Configuration is not null && (PdoMapping.IsReadOnly(number) || PdoMapping.Slots(parameter).Any(PdoMapping.IsReadOnly))
            ? SrdoMappingRefusal.Fixed
            : SrdoMappingRefusal.None;
    }

    /// <summary>Why an object cannot be added to <paramref name="srdo"/>.</summary>
    /// <param name="document">The document.</param>
    /// <param name="srdo">An SRDO that was read from the document as it is now.</param>
    /// <param name="index">The object with the plain data.</param>
    /// <param name="subIndex">The sub-object; 0 for an object without any.</param>
    public static SrdoMappingRefusal WhyNot(DeviceDocument document, Srdo srdo, ushort index, byte subIndex)
    {
        SrdoMappingRefusal refusal = WhyFixed(document, srdo);
        if (refusal != SrdoMappingRefusal.None)
        {
            return refusal;
        }

        if (PdoMapping.Find(document, index, subIndex) is not { } plain || !IsAllowed(document, index, subIndex) || PdoMapping.BitLength(plain.DataType) is not { } bits)
        {
            return SrdoMappingRefusal.NotMappable;
        }

        if (InvertedOf(document, index, subIndex) is not { } address
            || PdoMapping.Find(document, address.Index, address.SubIndex) is not { } inverted
            || !MayBeMapped(document, address.Index, address.SubIndex)
            || PdoMapping.BitLength(inverted.DataType) != bits)
        {
            return SrdoMappingRefusal.NoInverted;
        }

        if (!Fits(plain.Access, srdo.Direction) || !Fits(inverted.Access, srdo.Direction))
        {
            return SrdoMappingRefusal.WrongDirection;
        }

        if (bits > srdo.FreeBits)
        {
            return SrdoMappingRefusal.NoRoom;
        }

        CanOpenObject parameter = Parameter(document, srdo)!;
        int used = 2 * srdo.Pairs.Count, slots = PdoMapping.Slots(parameter).Count;
        return PdoMapping.AllowsCount(parameter, used + 2) && Enumerable.Range(used + 1, 2).Where(entry => entry > slots).All(entry => PdoMapping.CanTakeEntry(document, parameter, entry))
            ? SrdoMappingRefusal.None
            : SrdoMappingRefusal.NoEntryLeft;
    }

    /// <summary>The object that carries the inverted data of another one, as its <c>InvertedSRAD</c> says.</summary>
    /// <param name="document">The document.</param>
    /// <param name="index">The object with the plain data.</param>
    /// <param name="subIndex">The sub-object; 0 for an object without any.</param>
    public static InvertedSrad? InvertedOf(DeviceDocument document, ushort index, byte subIndex)
    {
        ArgumentNullException.ThrowIfNull(document);
        CanOpenObject? holder = document.ObjectDictionary.Objects.GetValueOrDefault(index);
        return InvertedSrad.Parse(holder?.SubObjects.GetValueOrDefault(subIndex)?.InvertedSrad ?? holder?.InvertedSrad);
    }

    /// <summary>Maps an object and its inverted counterpart into <paramref name="srdo"/>, behind the others.</summary>
    /// <param name="document">The document.</param>
    /// <param name="srdo">An SRDO that was read from the document as it is now.</param>
    /// <param name="index">The object with the plain data.</param>
    /// <param name="subIndex">The sub-object; 0 for an object without any.</param>
    /// <exception cref="InvalidOperationException">The object cannot be added; <see cref="WhyNot"/> says why.</exception>
    public static PdoMappingChange Add(DeviceDocument document, Srdo srdo, ushort index, byte subIndex)
    {
        if (WhyNot(document, srdo, index, subIndex) is not SrdoMappingRefusal.None and var refusal)
        {
            throw new InvalidOperationException($"The object cannot be mapped: {refusal}.");
        }

        InvertedSrad inverted = InvertedOf(document, index, subIndex)!.Value;
        int bits = PdoMapping.BitLength(PdoMapping.Find(document, index, subIndex)!.Value.DataType)!.Value;
        List<string> entries = [.. PdoMapping.Active(srdo.Entries), Entry(index, subIndex), Entry(inverted.Index, inverted.SubIndex)];
        return PdoMapping.Change(Parameter(document, srdo)!, document.Configuration is not null, srdo.Entries, entries, (byte)(entries.Count - 1));

        string Entry(ushort at, byte sub) => string.Create(CultureInfo.InvariantCulture, $"0x{at:X4}{sub:X2}{bits:X2}");
    }

    /// <summary>Takes a pair out of the mapping; the ones behind it move up.</summary>
    /// <param name="document">The document.</param>
    /// <param name="srdo">An SRDO that was read from the document as it is now.</param>
    /// <param name="pair">The number of the pair, from 1.</param>
    /// <exception cref="InvalidOperationException">The mapping cannot be changed; <see cref="WhyFixed"/> says why.</exception>
    public static PdoMappingChange Remove(DeviceDocument document, Srdo srdo, int pair)
    {
        if (WhyFixed(document, srdo) is not SrdoMappingRefusal.None and var refusal)
        {
            throw new InvalidOperationException($"The mapping cannot be changed: {refusal}.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(pair, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pair, srdo.Pairs.Count);
        List<string> entries = PdoMapping.Active(srdo.Entries);
        entries.RemoveRange(2 * (pair - 1), 2);
        CanOpenObject parameter = Parameter(document, srdo)!;
        var first = (byte)((2 * pair) - 1);
        return document.Configuration is not null
            ? PdoMapping.Change(parameter, configured: true, srdo.Entries, entries, first)
            : PdoMapping.TakeOut(parameter, first, 2, entries.Count);
    }

    /// <summary>Moves a pair to another place in the same mapping.</summary>
    /// <param name="document">The document.</param>
    /// <param name="srdo">An SRDO that was read from the document as it is now.</param>
    /// <param name="pair">The number of the pair, from 1.</param>
    /// <param name="to">The number it has afterwards.</param>
    /// <exception cref="InvalidOperationException">The mapping cannot be changed; <see cref="WhyFixed"/> says why.</exception>
    public static PdoMappingChange Move(DeviceDocument document, Srdo srdo, int pair, int to)
    {
        if (WhyFixed(document, srdo) is not SrdoMappingRefusal.None and var refusal)
        {
            throw new InvalidOperationException($"The mapping cannot be changed: {refusal}.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(pair, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pair, srdo.Pairs.Count);
        ArgumentOutOfRangeException.ThrowIfLessThan(to, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(to, srdo.Pairs.Count);
        List<string> entries = PdoMapping.Active(srdo.Entries);
        List<string> moved = entries.GetRange(2 * (pair - 1), 2);
        entries.RemoveRange(2 * (pair - 1), 2);
        entries.InsertRange(2 * (to - 1), moved);
        return PdoMapping.Change(Parameter(document, srdo)!, document.Configuration is not null, srdo.Entries, entries, (byte)((2 * to) - 1));
    }

    private static CanOpenObject? Parameter(DeviceDocument document, Srdo srdo) => document.ObjectDictionary.Objects.GetValueOrDefault(srdo.MappingIndex);

    /// <summary>Whether nothing in the file forbids to map an object into an SRDO: a file that does not have the key <c>SRDOMapping</c> says nothing.</summary>
    internal static bool MayBeMapped(DeviceDocument document, ushort index, byte subIndex)
    {
        CanOpenObject holder = document.ObjectDictionary.Objects[index];
        return holder.SubObjects.TryGetValue(subIndex, out CanOpenSubObject? sub)
            ? sub.SrdoMapping || !sub.SrdoMappingSpecified
            : holder.SrdoMapping || !holder.SrdoMappingSpecified;
    }

    private static bool IsAllowed(DeviceDocument document, ushort index, byte subIndex)
    {
        CanOpenObject holder = document.ObjectDictionary.Objects[index];
        return holder.SubObjects.TryGetValue(subIndex, out CanOpenSubObject? sub) ? sub.SrdoMapping : holder.SrdoMapping;
    }

    // For an SRDO that says no direction, both will do.
    internal static bool Fits(AccessType access, SrdoDirection direction) => direction switch
    {
        SrdoDirection.Transmit => PdoMapping.Fits(access, PdoMappingMode.Optional, PdoDirection.Transmit),
        SrdoDirection.Receive => PdoMapping.Fits(access, PdoMappingMode.Optional, PdoDirection.Receive),
        _ => true,
    };
}

using System.Globalization;
using System.Numerics;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>Why an object cannot be mapped into a PDO, or a mapping cannot be changed.</summary>
public enum PdoMappingRefusal
{
    /// <summary>Nothing speaks against it.</summary>
    None,

    /// <summary>The file has no mapping parameter for the PDO, or one whose entries cannot be told: no number of them, or one is missing in between.</summary>
    NoMapping,

    /// <summary>The PDO is a multiplexed one: its entries are not objects at fixed places.</summary>
    Multiplexed,

    /// <summary>The mapping parameter is stored with <c>CompactSubObj</c>: its entries have no values of their own to change.</summary>
    Compact,

    /// <summary>The device does not let its mapping be written, so a configuration cannot change it.</summary>
    Fixed,

    /// <summary>There is no such object, or it is not marked as mappable.</summary>
    NotMappable,

    /// <summary>The access type or the kind of mapping does not fit the direction of the PDO.</summary>
    WrongDirection,

    /// <summary>The data type has no fixed number of bits.</summary>
    NoFixedLength,

    /// <summary>Fewer bits of the frame are free than the object takes.</summary>
    NoRoom,

    /// <summary>All entries of the mapping parameter are in use, and it can be given no other one.</summary>
    NoEntryLeft,
}

/// <summary>A change of a mapping parameter that can be made and taken back.</summary>
public sealed class PdoMappingChange
{
    private readonly List<(Action Apply, Action Revert)> _steps = [];

    internal PdoMappingChange(ushort mappingIndex, byte subIndex) => (MappingIndex, SubIndex) = (mappingIndex, subIndex);

    /// <summary>The index of the mapping parameter.</summary>
    public ushort MappingIndex { get; }

    /// <summary>The entry the change is about: the one that was added, or the place of the one that was removed or moved.</summary>
    public byte SubIndex { get; }

    /// <summary>The sub-indices whose values change.</summary>
    public IReadOnlyList<byte> Changed => _changed;

    private readonly List<byte> _changed = [];

    /// <summary>The last entry the mapping parameter is given for this change; <see langword="null"/> when the ones it has are enough.</summary>
    public byte? Added { get; private set; }

    /// <summary>The first of the entries that are taken from the mapping parameter with this change, which are its last ones; <see langword="null"/> when it keeps all.</summary>
    public byte? Removed { get; private set; }

    internal void Add(CanOpenObject parameter, CanOpenSubObject entry)
    {
        Added = entry.SubIndex;
        AddStep(parameter, entry.SubIndex, () => parameter.SubObjects.Add(entry.SubIndex, entry), () => parameter.SubObjects.Remove(entry.SubIndex));
    }

    internal void Remove(CanOpenObject parameter, CanOpenSubObject entry)
    {
        Removed = entry.SubIndex;
        AddStep(parameter, entry.SubIndex, () => parameter.SubObjects.Remove(entry.SubIndex), () => parameter.SubObjects.Add(entry.SubIndex, entry));
    }

    // SubNumber counts the sub-objects; a file without it stays without it. FFh is not counted (CiA 306).
    private void AddStep(CanOpenObject parameter, byte subIndex, Action change, Action undo)
    {
        byte? subNumber = parameter.SubNumber;
        _changed.Add(subIndex);
        _steps.Add((
            () =>
            {
                change();
                if (subNumber is not null)
                {
                    parameter.SubNumber = (byte)parameter.SubObjects.Keys.Count(k => k != 0xFF);
                }
            },
            () =>
            {
                undo();
                parameter.SubNumber = subNumber;
            }
        ));
    }

    internal void Set(CanOpenSubObject entry, bool configured, string value)
    {
        string? previous = configured ? entry.ParameterValue : entry.DefaultValue;
        if (previous == value)
        {
            return;
        }

        _changed.Add(entry.SubIndex);
        _steps.Add(configured
            ? (() => entry.ParameterValue = value, () => entry.ParameterValue = previous)
            : (() => entry.DefaultValue = value, () => entry.DefaultValue = previous));
    }

    /// <summary>Makes the change.</summary>
    public void Apply()
    {
        foreach ((Action apply, _) in _steps)
        {
            apply();
        }
    }

    /// <summary>Takes the change back exactly.</summary>
    public void Revert()
    {
        foreach ((_, Action revert) in _steps)
        {
            revert();
        }
    }
}

/// <summary>
/// Maps objects into PDOs. In a device type the default values of the mapping parameter change, in a
/// configuration the configured ones. The entries that sub-index 0 counts always follow one another.
/// When all entries are in use and bits of the frame are still free, the mapping parameter is given
/// one more. An entry that is taken out leaves a device type altogether; in a configuration, whose
/// sub-objects are those of a device that exists, the one that is no longer used becomes 0.
/// </summary>
public static class PdoMapping
{
    /// <summary>Why the mapping of <paramref name="pdo"/> cannot be changed at all.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pdo">A PDO that was read from the document as it is now.</param>
    public static PdoMappingRefusal WhyFixed(DeviceDocument document, Pdo pdo)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(pdo);
        if (pdo.State == PdoMappingState.Multiplexed)
        {
            return PdoMappingRefusal.Multiplexed;
        }

        if (pdo.State is not (PdoMappingState.Mapped or PdoMappingState.Off)
            || Parameter(document, pdo) is not { } parameter
            || !parameter.SubObjects.TryGetValue(0, out CanOpenSubObject? count)
            || pdo.Entries.Where(e => e.IsActive).Where((e, i) => e.SubIndex != i + 1).Any())
        {
            return PdoMappingRefusal.NoMapping;
        }

        if (ObjectStructure.IsCompact(parameter))
        {
            return PdoMappingRefusal.Compact;
        }

        // The author of a device type states what the device has; a configuration writes to it.
        return document.Configuration is not null && (IsReadOnly(count) || Slots(parameter).Any(IsReadOnly))
            ? PdoMappingRefusal.Fixed
            : PdoMappingRefusal.None;
    }

    /// <summary>Why an object cannot be added to <paramref name="pdo"/>.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pdo">A PDO that was read from the document as it is now.</param>
    /// <param name="index">The object.</param>
    /// <param name="subIndex">The sub-object; 0 for an object without any.</param>
    public static PdoMappingRefusal WhyNot(DeviceDocument document, Pdo pdo, ushort index, byte subIndex)
    {
        PdoMappingRefusal refusal = WhyFixed(document, pdo);
        if (refusal != PdoMappingRefusal.None)
        {
            return refusal;
        }

        if (Find(document, index, subIndex) is not { } target || target.Mode == PdoMappingMode.No)
        {
            return PdoMappingRefusal.NotMappable;
        }

        if (!Fits(target.Access, target.Mode, pdo.Direction))
        {
            return PdoMappingRefusal.WrongDirection;
        }

        if (BitLength(target.DataType) is not { } bits)
        {
            return PdoMappingRefusal.NoFixedLength;
        }

        if (bits > pdo.FreeBits)
        {
            return PdoMappingRefusal.NoRoom;
        }

        CanOpenObject parameter = Parameter(document, pdo)!;
        return !AllowsCount(parameter, pdo.Entries.Count(e => e.IsActive) + 1) || (NeedsEntry(pdo, parameter) && NextEntry(document, parameter) is null)
            ? PdoMappingRefusal.NoEntryLeft
            : PdoMappingRefusal.None;
    }

    /// <summary>
    /// The sub-index of the entry the mapping parameter is given when one more object is mapped;
    /// <see langword="null"/> when it has an unused one, or can be given none.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="pdo">A PDO that was read from the document as it is now.</param>
    public static byte? EntryToAdd(DeviceDocument document, Pdo pdo)
        => WhyFixed(document, pdo) == PdoMappingRefusal.None && Parameter(document, pdo) is { } parameter && NeedsEntry(pdo, parameter)
            ? NextEntry(document, parameter)
            : null;

    private static bool NeedsEntry(Pdo pdo, CanOpenObject parameter) => pdo.Entries.Count(e => e.IsActive) >= Slots(parameter).Count;

    private static byte? NextEntry(DeviceDocument document, CanOpenObject parameter)
    {
        int next = Slots(parameter).Count + 1;
        return next <= Pdo.FrameBits && CanTakeEntry(document, parameter, next) ? (byte)next : null;
    }

    internal static bool CanTakeEntry(DeviceDocument document, CanOpenObject parameter, int subIndex)
        => ObjectStructure.CanInsertSubObject(document, parameter, (byte)subIndex) && AllowsCount(parameter, subIndex);

    // A limit of sub-index 0 says how many entries the device can take, whether or not there are more sub-objects.
    internal static bool AllowsCount(CanOpenObject parameter, int count)
        => !(ValueNotation.TryParseInteger(parameter.SubObjects[0].HighLimit ?? string.Empty, out BigInteger limit) && count > limit);

    /// <summary>Whether an object can be mapped into a PDO of one direction, whatever room there is.</summary>
    /// <param name="document">The document.</param>
    /// <param name="index">The object.</param>
    /// <param name="subIndex">The sub-object; 0 for an object without any.</param>
    /// <param name="direction">The direction of the PDO.</param>
    public static bool IsMappable(DeviceDocument document, ushort index, byte subIndex, PdoDirection direction)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Find(document, index, subIndex) is { } target
            && target.Mode != PdoMappingMode.No
            && BitLength(target.DataType) is not null
            && Fits(target.Access, target.Mode, direction);
    }

    /// <summary>Maps an object into <paramref name="pdo"/>, behind the others or before one of them.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pdo">A PDO that was read from the document as it is now.</param>
    /// <param name="index">The object.</param>
    /// <param name="subIndex">The sub-object; 0 for an object without any.</param>
    /// <param name="before">The entry it goes before; <see langword="null"/> puts it at the end.</param>
    /// <exception cref="InvalidOperationException">The object cannot be added; <see cref="WhyNot"/> says why.</exception>
    public static PdoMappingChange Add(DeviceDocument document, Pdo pdo, ushort index, byte subIndex, byte? before = null)
    {
        if (WhyNot(document, pdo, index, subIndex) is not PdoMappingRefusal.None and var refusal)
        {
            throw new InvalidOperationException($"The object cannot be mapped: {refusal}.");
        }

        List<string> entries = Active(pdo);
        int at = before is { } place ? Math.Clamp(place - 1, 0, entries.Count) : entries.Count;
        uint value = ((uint)index << 16) | ((uint)subIndex << 8) | (uint)BitLength(Find(document, index, subIndex)!.Value.DataType)!.Value;
        entries.Insert(at, string.Create(CultureInfo.InvariantCulture, $"0x{value:X8}"));
        return Change(document, pdo, entries, (byte)(at + 1));
    }

    /// <summary>Takes an entry out of the mapping; the ones behind it move up.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pdo">A PDO that was read from the document as it is now.</param>
    /// <param name="entry">The sub-index of the entry, one that sub-index 0 counts.</param>
    public static PdoMappingChange Remove(DeviceDocument document, Pdo pdo, byte entry)
    {
        List<string> entries = Editable(document, pdo, entry);
        entries.RemoveAt(entry - 1);
        return document.Configuration is not null
            ? Change(document, pdo, entries, entry)
            : TakeOut(Parameter(document, pdo)!, entry, 1, entries.Count);
    }

    // Takes sub-objects out of the mapping parameter of a device type. All behind them move up, the
    // ones sub-index 0 does not count too, and the last sub-objects go.
    internal static PdoMappingChange TakeOut(CanOpenObject parameter, byte first, int number, int countAfter)
    {
        List<CanOpenSubObject> slots = Slots(parameter);
        PdoMappingChange change = new(parameter.Index, first);
        for (int i = first - 1 + number; i < slots.Count; i++)
        {
            change.Set(slots[i - number], configured: false, slots[i].DefaultValue ?? "0");
        }

        foreach (CanOpenSubObject last in slots.TakeLast(number).Reverse())
        {
            change.Remove(parameter, last);
        }

        SetCount(change, parameter, configured: false, countAfter);
        return change;
    }

    /// <summary>Moves an entry to another place in the same mapping.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pdo">A PDO that was read from the document as it is now.</param>
    /// <param name="entry">The sub-index of the entry, one that sub-index 0 counts.</param>
    /// <param name="to">The sub-index it has afterwards; one behind the last entry stands for the last.</param>
    public static PdoMappingChange Move(DeviceDocument document, Pdo pdo, byte entry, byte to)
    {
        List<string> entries = Editable(document, pdo, entry);
        string moved = entries[entry - 1];
        entries.RemoveAt(entry - 1);
        int at = Math.Clamp(to - 1, 0, entries.Count);
        entries.Insert(at, moved);
        return Change(document, pdo, entries, (byte)(at + 1));
    }

    private static List<string> Editable(DeviceDocument document, Pdo pdo, byte entry)
    {
        if (WhyFixed(document, pdo) is not PdoMappingRefusal.None and var refusal)
        {
            throw new InvalidOperationException($"The mapping cannot be changed: {refusal}.");
        }

        List<string> entries = Active(pdo);
        ArgumentOutOfRangeException.ThrowIfZero(entry);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(entry, entries.Count);
        return entries;
    }

    // As the file writes them, so that an entry that only moves keeps its notation.
    private static List<string> Active(Pdo pdo) => Active(pdo.Entries);

    internal static List<string> Active(IEnumerable<PdoEntry> entries) => [.. entries.Where(e => e.IsActive).Select(e => e.Raw.Length > 0 ? e.Raw : "0")];

    private static PdoMappingChange Change(DeviceDocument document, Pdo pdo, List<string> entries, byte about)
        => Change(Parameter(document, pdo)!, document.Configuration is not null, pdo.Entries, entries, about);

    // Writes the entries that sub-index 0 counts; what was one before and is none any more becomes 0.
    internal static PdoMappingChange Change(CanOpenObject parameter, bool configured, IReadOnlyList<PdoEntry> now, List<string> entries, byte about)
    {
        PdoMappingChange change = new(parameter.Index, about);
        int before = now.Count(e => e.IsActive);
        CanOpenSubObject? added = null;
        for (int i = 0; i < Math.Max(before, entries.Count); i++)
        {
            if (!parameter.SubObjects.TryGetValue((byte)(i + 1), out CanOpenSubObject? slot))
            {
                added = NewEntry(added ?? parameter.SubObjects.GetValueOrDefault((byte)i), (byte)(i + 1), entries[i], configured);
                change.Add(parameter, added);
                continue;
            }

            string value = i < entries.Count ? entries[i] : "0";
            if (now.First(e => e.SubIndex == i + 1).Raw != value)
            {
                change.Set(slot, configured, value);
            }
        }

        if (before != entries.Count)
        {
            SetCount(change, parameter, configured, entries.Count);
        }

        return change;
    }

    private static void SetCount(PdoMappingChange change, CanOpenObject parameter, bool configured, int value)
    {
        CanOpenSubObject count = parameter.SubObjects[0];
        string like = (configured ? count.ParameterValue : null) ?? count.DefaultValue ?? string.Empty;
        change.Set(count, configured, ValueNotation.WriteLike(value, like, CanOpenDataType.Unsigned8));
    }

    // Like the entry before it. In a configuration nothing is mapped there by default.
    private static CanOpenSubObject NewEntry(CanOpenSubObject? before, byte subIndex, string value, bool configured)
    {
        CanOpenSubObject? like = subIndex > 1 ? before : null;
        string number = (subIndex - 1).ToString(CultureInfo.InvariantCulture);
        string name = like?.ParameterName ?? string.Empty;
        bool isNumbered = name.EndsWith(number, StringComparison.Ordinal)
            && (name.Length == number.Length || !char.IsAsciiDigit(name[^(number.Length + 1)]));
        return new CanOpenSubObject
        {
            SubIndex = subIndex,
            ParameterName = string.Create(CultureInfo.InvariantCulture, $"{(isNumbered ? name[..^number.Length] : "Mapped object ")}{subIndex}"),
            ObjectType = CanOpenObjectType.Var,
            DataType = CanOpenDataType.Unsigned32,
            AccessType = like?.AccessType ?? AccessType.ReadWrite,
            DefaultValue = configured ? "0x00000000" : value,
            ParameterValue = configured ? value : null,
        };
    }

    private static CanOpenObject? Parameter(DeviceDocument document, Pdo pdo)
        => document.ObjectDictionary.Objects.GetValueOrDefault(pdo.MappingIndex);

    // The entries from 1 on, up to the first one that is missing.
    internal static List<CanOpenSubObject> Slots(CanOpenObject parameter)
        => [.. Enumerable.Range(1, SrdoReader.MaxEntries)
            .Select(i => parameter.SubObjects.GetValueOrDefault((byte)i))
            .TakeWhile(s => s is not null)
            .Select(s => s!)];

    internal static bool IsReadOnly(CanOpenSubObject entry) => entry.AccessType is AccessType.ReadOnly or AccessType.Constant;

    internal readonly record struct Target(ushort? DataType, AccessType Access, PdoMappingMode Mode);

    // An object with sub-objects is mapped by them, one without by itself.
    internal static Target? Find(DeviceDocument document, ushort index, byte subIndex)
    {
        if (!document.ObjectDictionary.Objects.TryGetValue(index, out CanOpenObject? holder))
        {
            return null;
        }

        if (holder.SubObjects.Count == 0)
        {
            return subIndex == 0 ? new Target(holder.DataType, holder.AccessType, holder.PdoMappingMode) : null;
        }

        return holder.SubObjects.TryGetValue(subIndex, out CanOpenSubObject? sub)
            ? new Target(sub.DataType, sub.AccessType, sub.PdoMappingMode)
            : null;
    }

    internal static bool Fits(AccessType access, PdoMappingMode mode, PdoDirection direction)
        => direction == PdoDirection.Receive
            ? access is AccessType.ReadWrite or AccessType.WriteOnly or AccessType.ReadWriteOutput && mode != PdoMappingMode.Tpdo
            : access is AccessType.ReadWrite or AccessType.ReadOnly or AccessType.ReadWriteInput or AccessType.Constant && mode != PdoMappingMode.Rpdo;

    internal static int? BitLength(ushort? dataType)
        => dataType is { } type && CanOpenDataType.TryGetBitLength(type) is { } bits and > 0 and <= Pdo.FrameBits ? bits : null;
}

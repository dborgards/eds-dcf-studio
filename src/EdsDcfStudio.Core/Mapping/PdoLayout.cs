using System.Globalization;
using System.Numerics;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>How the bits of a mapped object are read.</summary>
public enum PdoValueKind
{
    /// <summary>The bits themselves: the data type is unknown, or has no number to show.</summary>
    Bits,

    /// <summary>BOOLEAN and UNSIGNEDn.</summary>
    Unsigned,

    /// <summary>INTEGERn, in two's complement.</summary>
    Signed,

    /// <summary>REAL32 and REAL64.</summary>
    Real,
}

/// <summary>Why a text is not the value of a mapped object.</summary>
public enum PdoValueError
{
    /// <summary>It is one.</summary>
    None,

    /// <summary>It is no number.</summary>
    NotANumber,

    /// <summary>The number does not fit into the bits, or not with the data type.</summary>
    OutOfRange,
}

/// <summary>An object at its place in the frame of a PDO, with how its bits are read.</summary>
/// <param name="EntrySubIndex">The sub-index of the entry in the mapping parameter.</param>
/// <param name="Index">The index of the object; below 0x1000 a data type that fills a gap.</param>
/// <param name="SubIndex">The sub-index of the object.</param>
/// <param name="Occurrence">0, or how many times the same object is mapped before it in this PDO.</param>
/// <param name="StartBit">The first bit; bit 0 is the lowest of byte 0.</param>
/// <param name="BitLength">How many bits, 1 to 64.</param>
/// <param name="DataType">The data type; <see langword="null"/> when the file does not say.</param>
public sealed record PdoSignal(byte EntrySubIndex, ushort Index, byte SubIndex, int Occurrence, int StartBit, int BitLength, ushort? DataType)
{
    /// <summary>Scaling and unit; <see langword="null"/> when the file states none.</summary>
    public PdoScaling? Scaling { get; init; }

    /// <summary>Whether the bits belong to no object.</summary>
    public bool IsGap => Index < 0x1000;

    /// <summary>The object, <c>0x6041:00</c>.</summary>
    public string Address => string.Create(CultureInfo.InvariantCulture, $"{ObjectDescriptions.Index(Index)}:{SubIndex:X2}");

    /// <summary>How the bits are read. REAL needs its exact length; an integer is read in the length that is mapped.</summary>
    public PdoValueKind Kind => DataType switch
    {
        CanOpenDataType.Real32 when BitLength == 32 => PdoValueKind.Real,
        CanOpenDataType.Real64 when BitLength == 64 => PdoValueKind.Real,
        { } type when CanOpenDataType.IsSigned(type) => PdoValueKind.Signed,
        { } type when type == CanOpenDataType.Boolean || CanOpenDataType.IsUnsigned(type) => PdoValueKind.Unsigned,
        _ => PdoValueKind.Bits,
    };

    private ulong Mask => BitLength == 64 ? ulong.MaxValue : (1UL << BitLength) - 1;

    /// <summary>The value in <paramref name="data"/>; <see langword="null"/> when the frame ends before it does.</summary>
    /// <param name="data">The bytes of a frame, up to eight.</param>
    public PdoValue? Read(IReadOnlyList<byte> data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return StartBit + BitLength > data.Count * 8 ? null : new PdoValue(Kind, BitLength, (Word(data) >> StartBit) & Mask);
    }

    /// <summary>The frame with the value put in its place. A frame that ends before the object grows by zeros.</summary>
    /// <param name="data">The bytes of a frame, up to eight.</param>
    /// <param name="value">The value.</param>
    public IReadOnlyList<byte> Write(IReadOnlyList<byte> data, PdoValue value)
    {
        ArgumentNullException.ThrowIfNull(data);
        ulong word = (Word(data) & ~(Mask << StartBit)) | ((value.Pattern & Mask) << StartBit);
        int length = Math.Max(data.Count, (StartBit + BitLength + 7) / 8);
        return [.. Enumerable.Range(0, length).Select(i => (byte)(word >> (8 * i)))];
    }

    /// <summary>
    /// Reads a number as it is typed: decimal, or as <c>0x…</c> the pattern of the bits. A REAL takes
    /// a point or a comma.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The value, when it is one.</param>
    public PdoValueError TryParse(string? text, out PdoValue value)
    {
        value = default;
        string trimmed = text?.Trim() ?? string.Empty;
        bool isPattern = trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        if (Kind == PdoValueKind.Real && !isPattern)
        {
            return TryParseReal(trimmed.Replace(',', '.'), out value);
        }

        // Not as in a device description, where a leading zero makes a number octal.
        if (!(isPattern
            ? ValueNotation.TryParseInteger(trimmed, out BigInteger number)
            : BigInteger.TryParse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number)))
        {
            return PdoValueError.NotANumber;
        }

        bool isSigned = Kind == PdoValueKind.Signed && !isPattern;
        BigInteger lowest = isSigned ? -(BigInteger.One << (BitLength - 1)) : BigInteger.Zero;
        BigInteger highest = (BigInteger.One << (isSigned ? BitLength - 1 : BitLength)) - 1;
        if (number < lowest || number > highest)
        {
            return PdoValueError.OutOfRange;
        }

        value = new PdoValue(Kind, BitLength, (ulong)(number.Sign < 0 ? number + (BigInteger.One << BitLength) : number));
        return PdoValueError.None;
    }

    private PdoValueError TryParseReal(string text, out PdoValue value)
    {
        value = default;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
        {
            return PdoValueError.NotANumber;
        }

        bool isInfinityMeant = text.Contains("inf", StringComparison.OrdinalIgnoreCase);
        ulong pattern = BitConverter.DoubleToUInt64Bits(number);
        bool isInfinite = double.IsInfinity(number);
        if (BitLength == 32)
        {
            // Read as REAL32 straight away: by way of REAL64 it could be rounded twice.
            float single = float.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
            (pattern, isInfinite) = (BitConverter.SingleToUInt32Bits(single), float.IsInfinity(single));
        }

        if (isInfinite && !isInfinityMeant)
        {
            return PdoValueError.OutOfRange;
        }

        value = new PdoValue(Kind, BitLength, pattern);
        return PdoValueError.None;
    }

    // CiA 301: the first object starts at the lowest bit of the first byte, and the lowest byte goes first.
    private static ulong Word(IReadOnlyList<byte> data)
    {
        ulong word = 0;
        for (int i = 0; i < Math.Min(data.Count, CanFrame.MaxLength); i++)
        {
            word |= (ulong)data[i] << (8 * i);
        }

        return word;
    }
}

/// <summary>The value of a mapped object in a frame.</summary>
/// <param name="Kind">How the bits are read.</param>
/// <param name="BitLength">How many bits there are.</param>
/// <param name="Pattern">The bits.</param>
public readonly record struct PdoValue(PdoValueKind Kind, int BitLength, ulong Pattern)
{
    /// <summary>The bits as <c>0x…</c>, in the width of the object.</summary>
    public string Hex => "0x" + Pattern.ToString("X" + ((BitLength + 3) / 4).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    /// <summary>The value as text, which <see cref="PdoSignal.TryParse"/> reads back to the same bits, except for the payload of a NaN.</summary>
    public string Text => Kind switch
    {
        PdoValueKind.Unsigned => Pattern.ToString(CultureInfo.InvariantCulture),
        PdoValueKind.Signed => Signed.ToString(CultureInfo.InvariantCulture),
        PdoValueKind.Real when BitLength == 32 => BitConverter.UInt32BitsToSingle((uint)Pattern).ToString("R", CultureInfo.InvariantCulture),
        PdoValueKind.Real => Real.ToString("R", CultureInfo.InvariantCulture),
        _ => Hex,
    };

    // A REAL has a zero of either sign, so its sign bit does not count.
    internal bool IsZero => (Kind == PdoValueKind.Real ? Pattern << (65 - BitLength) : Pattern) == 0;

    private long Signed => (long)(Pattern << (64 - BitLength)) >> (64 - BitLength);

    private double Real => BitLength == 32 ? BitConverter.UInt32BitsToSingle((uint)Pattern) : BitConverter.UInt64BitsToDouble(Pattern);

    /// <summary>
    /// Whether the two stand for the same number, however many bits carry it. Bits without a known
    /// data type count as an unsigned number.
    /// </summary>
    /// <param name="other">The other value.</param>
    public bool MeansTheSameAs(PdoValue other) => (Kind, other.Kind) switch
    {
        (PdoValueKind.Real, PdoValueKind.Real) => Real.Equals(other.Real),
        (PdoValueKind.Real, _) => IsWhole(Real, other.Whole),
        (_, PdoValueKind.Real) => IsWhole(other.Real, Whole),
        _ => Whole == other.Whole,
    };

    // A round-trip float string can be a different integer that rounds to the same float.
    internal string ExpectedText => Kind == PdoValueKind.Real && double.IsInteger(Real)
        ? new BigInteger(Real).ToString(CultureInfo.InvariantCulture)
        : Text;

    private BigInteger Whole => Kind == PdoValueKind.Signed ? Signed : Pattern;

    private static bool IsWhole(double real, BigInteger whole) => double.IsInteger(real) && new BigInteger(real) == whole;
}

/// <summary>The frame of a PDO with the objects at their places: what is needed to read and to write one.</summary>
/// <param name="Pdo">The PDO.</param>
/// <param name="Signals">The entries of the mapping, gaps included, from the first bit to the last.</param>
public sealed record PdoLayout(Pdo Pdo, IReadOnlyList<PdoSignal> Signals)
{
    /// <summary>How many bytes the PDO has.</summary>
    public int Length => (Pdo.UsedBits + 7) / 8;

    /// <summary>Whether <paramref name="frame"/> is long enough for the value of at least one object.</summary>
    /// <param name="frame">The bytes.</param>
    public bool HasValueIn(IReadOnlyList<byte> frame) => Signals.Any(s => !s.IsGap && s.Read(frame) is not null);

    /// <summary>A test case that holds what this PDO reads out of a frame now.</summary>
    /// <param name="name">What to call it.</param>
    /// <param name="frame">The bytes. An object behind their end is not part of the test case.</param>
    /// <exception cref="ArgumentException">The frame has the value of no object, so there is nothing to test.</exception>
    public PdoTestCase Record(string name, IReadOnlyList<byte> frame)
    {
        if (!HasValueIn(frame))
        {
            throw new ArgumentException("The frame has the value of no object.", nameof(frame));
        }

        return new PdoTestCase(
            name, Pdo.Direction, Pdo.Number, frame,
            [.. Signals.Where(s => !s.IsGap).Select(s => (Signal: s, Value: s.Read(frame))).Where(v => v.Value is not null).Select(v => new PdoExpectation(v.Signal.Index, v.Signal.SubIndex, v.Value!.Value.ExpectedText))]);
    }

    /// <summary>
    /// The layout of <paramref name="pdo"/>; <see langword="null"/> when there is no frame to read: no
    /// mapping, a multiplexed one, entries that are missing or cannot be read, or more than a frame
    /// carries. Behind an entry whose length is not known no place is certain.
    /// </summary>
    /// <param name="document">The document the PDO was read from; it knows the data types.</param>
    /// <param name="pdo">The PDO.</param>
    public static PdoLayout? Of(DeviceDocument document, Pdo pdo)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(pdo);
        PdoEntry[] entries = [.. pdo.Entries.Where(e => e.IsActive)];
        if (!HasFrame(pdo))
        {
            return null;
        }

        Dictionary<(ushort, byte), int> seen = [];
        List<PdoSignal> signals = [];
        foreach (PdoEntry entry in entries)
        {
            PdoMappingEntry target = entry.Target!.Value;
            int occurrence = seen.GetValueOrDefault((target.Index, target.SubIndex));
            seen[(target.Index, target.SubIndex)] = occurrence + 1;
            (ushort? dataType, string? parameter) = target.IsDummy ? (target.Index, null) : TargetOf(document, target);
            PdoSignal signal = new(entry.SubIndex, target.Index, target.SubIndex, occurrence, entry.StartBit!.Value, entry.BitLength, dataType);

            // Bits that are read as no number have nothing to scale.
            signals.Add(signal.Kind == PdoValueKind.Bits ? signal : signal with { Scaling = target.IsDummy ? null : ScalingOf(document, target, parameter) });
        }

        return new PdoLayout(pdo, signals);
    }

    /// <summary>Whether the mapping of <paramref name="pdo"/> gives a frame: every entry it counts is there and has a length, and together they fit.</summary>
    /// <param name="pdo">The PDO.</param>
    internal static bool HasFrame(Pdo pdo)
    {
        PdoEntry[] entries = [.. pdo.Entries.Where(e => e.IsActive)];
        return pdo.State == PdoMappingState.Mapped && pdo.UsedBits <= Pdo.FrameBits && entries.All(e => e.BitLength > 0)
            && entries.Select(e => (int)e.SubIndex).SequenceEqual(Enumerable.Range(1, pdo.MappedCount));
    }

    /// <summary>All PDOs of <paramref name="document"/> that have a frame to read.</summary>
    /// <param name="document">The document.</param>
    public static IReadOnlyList<PdoLayout> ReadAll(DeviceDocument document)
        => [.. PdoReader.Read(document).Select(p => Of(document, p)).OfType<PdoLayout>()];

    /// <summary>
    /// The PDO that is sent with a CAN identifier, or received with it. Without a node-ID in the
    /// document, a COB-ID such as <c>$NODEID+0x180</c> is tried with every node-ID.
    /// </summary>
    /// <param name="layouts">The PDOs to look among.</param>
    /// <param name="frame">A frame with its identifier.</param>
    /// <param name="preferred">The PDO to take when several have the identifier.</param>
    /// <returns>The PDO, and the node-ID that had to be assumed; <see langword="null"/> when none has the identifier.</returns>
    public static (PdoLayout Layout, byte? NodeId)? Find(IReadOnlyList<PdoLayout> layouts, CanFrame frame, PdoLayout? preferred = null)
    {
        ArgumentNullException.ThrowIfNull(layouts);
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.Identifier is not { } identifier)
        {
            return null;
        }

        // One that is switched off sends nothing, but is better than no answer.
        PdoLayout[] candidates =
        [
            .. layouts
                .Where(l => l.Pdo.CobId?.IsExtended == frame.IsExtended)
                .OrderBy(l => l.Pdo.CobId!.IsSwitchedOff)
                .ThenBy(l => !ReferenceEquals(l, preferred)),
        ];
        foreach (PdoLayout layout in candidates)
        {
            PdoCobId cobId = layout.Pdo.CobId!;
            if (cobId.Identifier is { } known)
            {
                if (known == identifier)
                {
                    return (layout, null);
                }
            }
            else if (PdoReader.NodeIdFor(cobId, identifier) is { } nodeId)
            {
                return (layout, nodeId);
            }
        }

        return null;
    }

    // What the parameter of an XDD states goes before the objects of the device profile.
    private static PdoScaling? ScalingOf(DeviceDocument document, PdoMappingEntry target, string? parameter)
    {
        PdoScaling? stated = PdoScaling.Of(document, parameter);
        return stated is { IsStated: true } ? stated : ProfileScaling.Of(document, target) ?? stated;
    }

    // The data type of the object, and the parameter of an XDD it refers to.
    private static (ushort? DataType, string? Parameter) TargetOf(DeviceDocument document, PdoMappingEntry target)
    {
        if (document.ObjectDictionary.Objects.GetValueOrDefault(target.Index) is not { } found)
        {
            return (null, null);
        }

        if (found.SubObjects.Count == 0)
        {
            return target.SubIndex == 0 ? (found.DataType, found.UniqueIdRef) : (null, null);
        }

        CanOpenSubObject? sub = found.SubObjects.GetValueOrDefault(target.SubIndex);
        return (sub?.DataType, sub?.UniqueIdRef);
    }
}

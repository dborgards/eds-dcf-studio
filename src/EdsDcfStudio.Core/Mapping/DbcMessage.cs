namespace EdsDcfStudio.Core.Mapping;

/// <summary>A message of a CAN database.</summary>
/// <param name="Identifier">The identifier as a DBC file has it: bit 31 marks one of 29 bits.</param>
/// <param name="Name">Its name.</param>
/// <param name="Length">How many bytes it has.</param>
/// <param name="Signals">The values in it.</param>
public sealed record DbcMessage(uint Identifier, string Name, int Length, IReadOnlyList<DbcSignal> Signals)
{
    internal const uint ExtendedMark = 1u << 31;

    /// <summary>The time between two frames in milliseconds; <see langword="null"/> when none is stated.</summary>
    public uint? Cycle { get; init; }

    /// <summary>The PDO it was made from; <see langword="null"/> for one that was read from a DBC file.</summary>
    public Pdo? Pdo { get; init; }
}

/// <summary>A value in a message.</summary>
/// <param name="Name">Its name.</param>
/// <param name="StartBit">The start bit as a DBC file has it: the lowest bit, for a big-endian signal the highest one.</param>
/// <param name="BitLength">How many bits it has, 1 to 64.</param>
/// <param name="IsBigEndian">Whether the highest byte goes first.</param>
/// <param name="Kind">How the bits are read; <see cref="PdoValueKind.Bits"/> when that is not known.</param>
/// <param name="Factor">What the number is multiplied by.</param>
/// <param name="Offset">What is added afterwards.</param>
/// <param name="Low">The lowest value. When it is the highest one too, no range is stated.</param>
/// <param name="High">The highest value.</param>
/// <param name="Unit">The unit; empty when there is none.</param>
public sealed record DbcSignal(
    string Name, int StartBit, int BitLength, bool IsBigEndian, PdoValueKind Kind, decimal Factor, decimal Offset, decimal Low, decimal High, string Unit)
{
    /// <summary>Whether it is only in some of the frames.</summary>
    public bool IsMultiplexed { get; init; }

    /// <summary>Whether factor and offset are stated. A device description often has none.</summary>
    public bool HasScaling { get; init; } = true;

    /// <summary>The mapped object it was made from; <see langword="null"/> for one that was read from a DBC file.</summary>
    public PdoSignal? Object { get; init; }

    /// <summary>The full name of that object, without the limits a DBC file has.</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>Whether a range is stated.</summary>
    public bool HasRange => Low != High;

    /// <summary>The places of its bits in the frame, from the lowest one. Bit 0 is the lowest of byte 0.</summary>
    public IReadOnlyList<int> Bits { get; } = Places(StartBit, BitLength, IsBigEndian);

    private static int[] Places(int start, int length, bool isBigEndian)
    {
        if (!isBigEndian)
        {
            return [.. Enumerable.Range(start, length)];
        }

        // Down to bit 0 of a byte, then on at bit 7 of the next one.
        var places = new int[length];
        for (int i = length - 1, bit = start; i >= 0; i--, bit += bit % 8 == 0 ? 15 : -1)
        {
            places[i] = bit;
        }

        return places;
    }
}

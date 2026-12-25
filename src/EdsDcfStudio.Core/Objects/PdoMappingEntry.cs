using System.Numerics;
using EdsDcfNet;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// What one entry of a PDO mapping parameter (0x1600…0x17FF, 0x1A00…0x1BFF) or of an SRDO mapping
/// parameter (0x1381…0x13C0), which is written the same way, points at: CiA 301
/// packs index, sub-index and bit length into its 32 bits, <c>0x60410010</c> being 16 bits of
/// 0x6041:00.
/// </summary>
/// <param name="Index">The index of the mapped object; below 0x1000 a data type used as a gap.</param>
/// <param name="SubIndex">The sub-index of the mapped object.</param>
/// <param name="BitLength">How many bits of the PDO the object takes.</param>
public readonly record struct PdoMappingEntry(ushort Index, byte SubIndex, byte BitLength)
{
    /// <summary><see langword="true"/> for a data type that fills a gap in the PDO instead of an object.</summary>
    public bool IsDummy => Index < 0x1000;

    /// <summary><see langword="true"/> for the index of an RPDO or TPDO mapping parameter.</summary>
    public static bool IsMappingParameter(ushort index) => index is (>= 0x1600 and <= 0x17FF) or (>= 0x1A00 and <= 0x1BFF);

    /// <summary><see langword="true"/> for the index of an SRDO mapping parameter.</summary>
    public static bool IsSrdoMappingParameter(ushort index) => index is >= 0x1381 and <= 0x13C0;

    /// <summary><see langword="true"/> for the index of a mapping parameter, of a PDO or of an SRDO.</summary>
    public static bool IsAnyMappingParameter(ushort index) => IsMappingParameter(index) || IsSrdoMappingParameter(index);

    /// <summary>
    /// Reads the value of a mapping entry; <see langword="null"/> for no value, for 0 (an unused
    /// entry) and for text that is not a 32-bit number.
    /// </summary>
    /// <param name="raw">The value as the file writes it.</param>
    /// <param name="nodeId">
    /// The node-ID of a commissioned DCF, with which a <c>$NODEID</c> expression is resolved;
    /// without it such an expression maps nothing that could be named.
    /// </param>
    public static PdoMappingEntry? Parse(string? raw, byte? nodeId = null)
    {
        // An expression is read as the number the details show beside it.
        if (!ValueNotation.TryParseInteger(raw, out BigInteger number))
        {
            number = raw is not null && nodeId is { } id
                ? ValueNotation.ResolveNodeIdNumber(raw.Trim(), CanOpenDataType.Unsigned32, id) ?? BigInteger.Zero
                : BigInteger.Zero;
        }

        if (number <= 0 || number > uint.MaxValue)
        {
            return null;
        }

        uint value = (uint)number;
        return new PdoMappingEntry((ushort)(value >> 16), (byte)(value >> 8), (byte)value);
    }
}

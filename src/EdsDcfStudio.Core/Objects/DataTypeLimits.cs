using System.Globalization;
using EdsDcfNet;

namespace EdsDcfStudio.Core.Objects;

/// <summary>The bit length of a data type and, for integers, the range of its values.</summary>
/// <param name="BitLength">The width in bits.</param>
/// <param name="Range">
/// <c>0 … 65535</c> for UNSIGNED16; <see langword="null"/> for the types that have no integer range (REAL32, REAL64).
/// </param>
public sealed record DataTypeLimits(int BitLength, string? Range)
{
    /// <summary>
    /// The limits of <paramref name="dataType"/>, or <see langword="null"/> when they are not well
    /// defined: strings, DOMAIN, time types and manufacturer-specific types have none here.
    /// </summary>
    /// <remarks>Covers BOOLEAN, INTEGER8–64, UNSIGNED8–64 (including 24, 40, 48 and 56 bit) and, for the bit length only, REAL32 and REAL64.</remarks>
    public static DataTypeLimits? Of(ushort? dataType)
    {
        if (dataType is not { } type)
        {
            return null;
        }

        if (type is CanOpenDataType.Real32 or CanOpenDataType.Real64)
        {
            return new DataTypeLimits(CanOpenDataType.TryGetBitLength(type) ?? 0, null);
        }

        if (!ValueNotation.IsInteger(type) || CanOpenDataType.TryGetBitLength(type) is not { } bits)
        {
            return null;
        }

        (System.Numerics.BigInteger min, System.Numerics.BigInteger max) = Bounds(type, bits);
        return new DataTypeLimits(bits, string.Create(CultureInfo.InvariantCulture, $"{min} … {max}"));
    }

    /// <summary>The smallest and largest value of an integer type of <paramref name="bits"/> bits.</summary>
    internal static (System.Numerics.BigInteger Min, System.Numerics.BigInteger Max) Bounds(ushort type, int bits)
    {
        System.Numerics.BigInteger one = System.Numerics.BigInteger.One;
        return CanOpenDataType.IsSigned(type)
            ? (-(one << (bits - 1)), (one << (bits - 1)) - 1)
            : (System.Numerics.BigInteger.Zero, (one << bits) - 1);
    }
}

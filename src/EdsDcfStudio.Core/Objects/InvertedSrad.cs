using System.Numerics;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// The value of <c>InvertedSRAD</c> (CiA 306): the address of the object that carries the bitwise
/// inverted data of a safety-relevant one, index and sub-index in one number. <c>0x612101</c> is
/// 0x6121, sub-index 0x01.
/// </summary>
/// <param name="Index">The index.</param>
/// <param name="SubIndex">The sub-index; 0 for an object without sub-objects.</param>
public readonly record struct InvertedSrad(ushort Index, byte SubIndex)
{
    /// <summary>Reads the value as the file has it; <see langword="null"/> when it names no object.</summary>
    /// <param name="raw">The value.</param>
    public static InvertedSrad? Parse(string? raw)
        => ValueNotation.TryParseInteger(raw, out BigInteger number) && number >= 0x100000 && number <= 0xFFFFFF
            ? new InvertedSrad((ushort)((uint)number >> 8), (byte)((uint)number & 0xFF))
            : null;
}

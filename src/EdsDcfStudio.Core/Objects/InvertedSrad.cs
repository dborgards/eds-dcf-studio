using System.Globalization;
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

    /// <summary>
    /// Checks what the user typed: an address as the application shows it (<c>0x6121:01</c>, or
    /// <c>0x6121</c> for sub-index 0) or the number of the file (<c>0x612101</c>), in hexadecimal
    /// with or without <c>0x</c>.
    /// </summary>
    /// <param name="input">The text; <see langword="null"/> is empty.</param>
    /// <returns>The value as the file writes it; no value for an empty text, which removes it.</returns>
    public static ValueInputResult Check(string? input)
    {
        string text = input?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return new ValueInputResult(ValueInputProblem.None, null);
        }

        (string indexText, string subIndexText) = StructureInput.SplitAddress(text) ?? (text, "0");
        if (StructureInput.HexDigits(indexText) is not { } index || StructureInput.HexDigits(subIndexText) is not { } subIndex)
        {
            return NotAnAddress;
        }

        // Six digits without a colon hold both.
        if (index.Length == 6 && !text.Contains(':', StringComparison.Ordinal))
        {
            (index, subIndex) = (index[..4], index[4..]);
        }

        return ushort.TryParse(index, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort first) && first >= ObjectStructure.LowestIndex
            && byte.TryParse(subIndex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte second)
                ? new ValueInputResult(ValueInputProblem.None, new InvertedSrad(first, second).ToString())
                : NotAnAddress;
    }

    private static ValueInputResult NotAnAddress => new(ValueInputProblem.NotAnAddress, null);

    /// <summary>The value as a file writes it, <c>0x612101</c>.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"0x{Index:X4}{SubIndex:X2}");
}

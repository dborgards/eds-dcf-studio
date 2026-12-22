using System.Globalization;
using System.Numerics;
using EdsDcfNet;
using EdsDcfNet.Exceptions;
using EdsDcfNet.Utilities;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// A value as a file writes it, plus what is worth showing beside it: the other notation of an
/// integer, or the result of a <c>$NODEID</c> expression.
/// </summary>
/// <param name="Written">The raw text, unchanged.</param>
/// <param name="Other">
/// The additional rendering, or <see langword="null"/> when there is none: <c>31</c> for
/// <c>0x1F</c>, <c>0x1F</c> for <c>31</c>, <c>0x201 · 513</c> for <c>$NODEID+0x200</c> in a DCF with
/// node-ID 1. A hexadecimal or octal literal of a signed type is its two's complement bit pattern,
/// as EdsDcfNet reads it: <c>-1</c> for <c>0xFF</c> of an INTEGER8. Protocol notation, never
/// translated.
/// </param>
public sealed record ValueNotation(string Written, string? Other)
{
    private const string NodeIdMarker = "$NODEID";

    /// <summary>
    /// Describes <paramref name="raw"/>, the text of a default value, limit or configured value.
    /// </summary>
    /// <param name="raw">The value as written in the file; <see langword="null"/> or empty yields <see langword="null"/>.</param>
    /// <param name="dataType">
    /// The CiA 301 data type index, or <see langword="null"/> when the entry has none. A value of a
    /// type that is not an integer (REAL, strings, DOMAIN, …) gets no additional rendering.
    /// </param>
    /// <param name="nodeId">
    /// The node-ID of a DCF's <c>[DeviceComissioning]</c> section. Without it a <c>$NODEID</c>
    /// expression stays unresolved: no number is invented.
    /// </param>
    public static ValueNotation? Describe(string? raw, ushort? dataType, byte? nodeId)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        if (dataType is { } type && !IsInteger(type))
        {
            return new ValueNotation(raw, null);
        }

        string text = raw.Trim();
        if (text.Contains(NodeIdMarker, StringComparison.OrdinalIgnoreCase))
        {
            return new ValueNotation(raw, nodeId is { } id ? ResolveNodeId(text, dataType, id) : null);
        }

        return TryParseLiteral(text, out BigInteger number, out LiteralBase literalBase)
            ? new ValueNotation(raw, OtherNotation(number, literalBase, dataType))
            : new ValueNotation(raw, null);
    }

    /// <summary>Whether values of <paramref name="dataType"/> are integers (BOOLEAN, INTEGERn, UNSIGNEDn).</summary>
    public static bool IsInteger(ushort dataType)
        => dataType == CanOpenDataType.Boolean || CanOpenDataType.IsSigned(dataType) || CanOpenDataType.IsUnsigned(dataType);

    /// <summary>
    /// Reads an integer as CiA 306 writes it: <c>0x1F</c>, <c>31</c> or octal <c>037</c>. No
    /// expression (<c>$NODEID</c>) is evaluated.
    /// </summary>
    internal static bool TryParseInteger(string? text, out BigInteger number)
    {
        number = BigInteger.Zero;
        return !string.IsNullOrWhiteSpace(text) && TryParseLiteral(text.Trim(), out number, out _);
    }

    private enum LiteralBase
    {
        Decimal,
        Hexadecimal,
        Octal,
    }

    private static bool TryParseLiteral(string text, out BigInteger number, out LiteralBase literalBase)
    {
        number = BigInteger.Zero;
        literalBase = LiteralBase.Decimal;

        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            literalBase = LiteralBase.Hexadecimal;
            // A leading zero keeps BigInteger from reading the digits as a negative two's complement.
            return text.Length > 2
                && text[2..].All(Uri.IsHexDigit)
                && BigInteger.TryParse("0" + text[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out number);
        }

        string digits = text.StartsWith('-') ? text[1..] : text;
        if (digits.Length == 0 || !digits.All(char.IsAsciiDigit))
        {
            return false;
        }

        // CiA 306: a leading 0 followed by digits is octal, as in C.
        if (!text.StartsWith('-') && digits.Length > 1 && digits[0] == '0')
        {
            literalBase = LiteralBase.Octal;
            if (!digits.All(c => c <= '7'))
            {
                return false;
            }

            foreach (char c in digits)
            {
                number = (number * 8) + (c - '0');
            }

            return true;
        }

        return BigInteger.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
    }

    // The number a hexadecimal or octal literal stands for. For a signed type the literal spells the
    // bit pattern, in the width of the type; null when it has bits beyond that width, which
    // EdsDcfNet refuses to read.
    private static BigInteger? ReadPattern(BigInteger pattern, ushort? dataType)
    {
        if (dataType is not { } type || !CanOpenDataType.IsSigned(type) || CanOpenDataType.TryGetBitLength(type) is not { } width)
        {
            return pattern;
        }

        if (pattern >= BigInteger.One << width)
        {
            return null;
        }

        return pattern < BigInteger.One << (width - 1) ? pattern : pattern - (BigInteger.One << width);
    }

    private static string? OtherNotation(BigInteger number, LiteralBase literalBase, ushort? dataType)
    {
        switch (literalBase)
        {
            case LiteralBase.Hexadecimal:
                return ReadPattern(number, dataType) is { } read ? Decimal(read) : null;
            case LiteralBase.Octal:
                return ReadPattern(number, dataType) is { } value ? $"{Decimal(value)} · {Hex(number)}" : null;
            default:
                if (number.Sign < 0)
                {
                    // The bit pattern of a negative number is known only when the width is.
                    int? bits = dataType is { } type ? CanOpenDataType.TryGetBitLength(type) : null;

                    // A number the type cannot hold has no bit pattern in it.
                    return bits is { } width && number >= -(BigInteger.One << (width - 1))
                        ? Hex((BigInteger.One << width) + number)
                        : null;
                }

                // Likewise a positive one above the largest of a signed type: its digits in
                // hexadecimal would read as a negative number.
                return dataType is { } signed && ReadPattern(number, signed) != number ? null : Hex(number);
        }
    }

    private static string? ResolveNodeId(string expression, ushort? dataType, byte nodeId)
        => ResolveNodeIdNumber(expression, dataType, nodeId) is { } value
            ? (value.Sign < 0 ? Decimal(value) : $"{Hex(value)} · {Decimal(value)}")
            : null;

    /// <summary>
    /// The number a <c>$NODEID</c> expression stands for with this node-ID; <see langword="null"/>
    /// for one the library cannot evaluate.
    /// </summary>
    internal static BigInteger? ResolveNodeIdNumber(string expression, ushort? dataType, byte nodeId)
    {
        try
        {
            object? result = dataType is { } type
                ? CanOpenValueConverter.Parse(expression, type, nodeId)
                : ValueConverter.ParseInteger(expression, nodeId);

            return result switch
            {
                ulong u => u,
                long l => l,
                bool b => b ? 1 : 0,
                IConvertible c => c.ToInt64(CultureInfo.InvariantCulture),
                _ => null,
            };
        }
        catch (Exception ex) when (ex is EdsParseException or FormatException or OverflowException or ArgumentException or InvalidCastException)
        {
            // An expression the library cannot evaluate is shown as written.
            return null;
        }
    }

    private static string Decimal(BigInteger number) => number.ToString(CultureInfo.InvariantCulture);

    private static string Hex(BigInteger number)
        => "0x" + number.ToString("X", CultureInfo.InvariantCulture).TrimStart('0').PadLeft(1, '0');
}

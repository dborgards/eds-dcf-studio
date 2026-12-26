using System.Globalization;
using System.Numerics;
using EdsDcfNet;

namespace EdsDcfStudio.Core.Objects;

/// <summary>Why a typed value was not accepted.</summary>
public enum ValueInputProblem
{
    /// <summary>Nothing: the value was accepted.</summary>
    None,

    /// <summary>The data type is an integer, and the text is no integer (decimal, <c>0x</c> hexadecimal, octal with a leading <c>0</c>) or <c>$NODEID</c> expression.</summary>
    NotAnInteger,

    /// <summary>The data type is REAL32 or REAL64, and the text is no finite floating-point number.</summary>
    NotAReal,

    /// <summary>The number is an integer but does not fit the data type; <see cref="ValueInputResult.Range"/> says what does.</summary>
    OutOfRange,

    /// <summary>The text has a line break; every value is one line of the file.</summary>
    NotSingleLine,

    /// <summary>The text is empty where something has to be said.</summary>
    Required,

    /// <summary>The text has a control character other than a tab, which no line of the file can hold.</summary>
    ControlCharacter,

    /// <summary>The text is longer than CiA 306 allows; <see cref="ValueInputResult.Range"/> says how long it can be.</summary>
    TooLong,

    /// <summary>The text is no address of an object or sub-object.</summary>
    NotAnAddress,

    /// <summary>The text is no list of indices.</summary>
    NotAnIndexList,
}

/// <summary>The outcome of <see cref="ValueInput.Check"/>.</summary>
/// <param name="Problem">Why the input was refused, or <see cref="ValueInputProblem.None"/>.</param>
/// <param name="Value">
/// What to store when the input is accepted: the input trimmed, but otherwise exactly as typed
/// (<c>0x10</c> stays <c>0x10</c>); <see langword="null"/> when the input was empty, which removes the value.
/// </param>
/// <param name="Range">For <see cref="ValueInputProblem.OutOfRange"/> the range of the type (<c>0 … 255</c>), for <see cref="ValueInputProblem.TooLong"/> the number of characters; otherwise <see langword="null"/>.</param>
public sealed record ValueInputResult(ValueInputProblem Problem, string? Value, string? Range = null)
{
    /// <summary><see langword="true"/> when the input may be stored.</summary>
    public bool IsValid => Problem == ValueInputProblem.None;
}

/// <summary>
/// Checks a value the user typed — a default value, a limit or a configured value — against the
/// data type of the object it belongs to. Pure: no UI, no file.
/// </summary>
/// <remarks>
/// Integer types (BOOLEAN, INTEGERn, UNSIGNEDn) take decimal, <c>0x</c> hexadecimal and, as CiA 306
/// allows, octal with a leading <c>0</c>, and any text that starts with <c>$NODEID</c>; the number
/// must fit the type. REAL32 and REAL64 take a floating-point literal. Strings, DOMAIN and every
/// other type take any text. An empty input is valid and means "no value". The text is never
/// rewritten: it is stored as typed, only trimmed.
/// </remarks>
public static class ValueInput
{
    private const string NodeIdMarker = "$NODEID";
    private const int MaxReferenceDesignator = 249;

    /// <summary>
    /// Checks a <c>FileVersion</c> or <c>FileRevision</c> (CiA 306 Unsigned8): a required decimal
    /// number from 0 to 255. No hexadecimal and no <c>$NODEID</c>; a leading <c>0</c> does not
    /// make it octal, as the reader takes these two as decimal.
    /// </summary>
    /// <param name="input">The text the user typed; <see langword="null"/> is empty.</param>
    /// <returns>For accepted input the trimmed text; <see cref="ValueInputProblem.NotAnInteger"/> also when it is empty.</returns>
    public static ValueInputResult CheckFileNumber(string? input)
    {
        string text = input?.Trim() ?? string.Empty;
        if (text.Length == 0 || !text.All(char.IsAsciiDigit))
        {
            return new ValueInputResult(ValueInputProblem.NotAnInteger, null);
        }

        return byte.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out _)
            ? Accept(text)
            : new ValueInputResult(ValueInputProblem.OutOfRange, null, "0 … 255");
    }

    /// <summary>
    /// Checks a number of <c>[DeviceInfo]</c>: required, from 0 to <paramref name="maximum"/>, in
    /// decimal or, where asked for, <c>0x</c> hexadecimal. No <c>$NODEID</c>, and no leading
    /// <c>0</c>: the reader takes such a number as octal, which is not what somebody typing it means.
    /// </summary>
    /// <param name="input">The text the user typed; <see langword="null"/> is empty.</param>
    /// <param name="maximum">The largest number the entry holds.</param>
    /// <param name="allowHexadecimal">Whether <c>0x</c> hexadecimal is accepted.</param>
    /// <returns>
    /// For accepted input the number in invariant decimal notation — the model holds a number, not
    /// the typed text; for a number that is too large the range.
    /// </returns>
    public static ValueInputResult CheckUnsigned(string? input, uint maximum, bool allowHexadecimal)
    {
        string text = input?.Trim() ?? string.Empty;
        bool spelledAllowed = IsHexadecimal(text)
            ? allowHexadecimal
            : text.All(char.IsAsciiDigit) && !(text.Length > 1 && text[0] == '0');
        if (!spelledAllowed || !ValueNotation.TryParseInteger(text, out BigInteger number))
        {
            return new ValueInputResult(ValueInputProblem.NotAnInteger, null);
        }

        return number <= maximum
            ? Accept(number.ToString(CultureInfo.InvariantCulture))
            : new ValueInputResult(ValueInputProblem.OutOfRange, null, $"0 … {maximum}");
    }

    /// <summary>
    /// Checks a free text of an entry (<c>Denotation</c>, <c>UploadFile</c>, <c>DownloadFile</c>):
    /// one line without control characters, a tab inside it aside, which is what the writer takes.
    /// </summary>
    /// <param name="input">The text the user typed; <see langword="null"/> is empty.</param>
    /// <returns>For accepted input the trimmed text; <see langword="null"/> when it is empty, which removes it.</returns>
    public static ValueInputResult CheckText(string? input)
    {
        ValueInputResult result = Check(input, null);
        return result.Value is { } text && text.Any(c => c != '\t' && c < ' ')
            ? new ValueInputResult(ValueInputProblem.ControlCharacter, null)
            : result;
    }

    /// <summary>Checks <c>ParamRefd</c>: a text as <see cref="CheckText"/> takes it, of at most 249 characters (CiA 306-1, Table 11).</summary>
    /// <param name="input">The text the user typed; <see langword="null"/> is empty.</param>
    public static ValueInputResult CheckReferenceDesignator(string? input)
    {
        ValueInputResult result = CheckText(input);
        return result.Value is { Length: > MaxReferenceDesignator }
            ? new ValueInputResult(ValueInputProblem.TooLong, null, MaxReferenceDesignator.ToString(CultureInfo.InvariantCulture))
            : result;
    }

    /// <summary>Checks <paramref name="input"/> for an entry of <paramref name="dataType"/>.</summary>
    /// <param name="input">The text the user typed; <see langword="null"/> is empty.</param>
    /// <param name="dataType">The CiA 301 data type index of the entry; <see langword="null"/> when it has none, which accepts any text.</param>
    public static ValueInputResult Check(string? input, ushort? dataType)
    {
        string text = input?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return new ValueInputResult(ValueInputProblem.None, null);
        }

        if (text.AsSpan().ContainsAny('\r', '\n'))
        {
            return new ValueInputResult(ValueInputProblem.NotSingleLine, null);
        }

        if (dataType is not { } type)
        {
            return Accept(text);
        }

        if (type is CanOpenDataType.Real32 or CanOpenDataType.Real64)
        {
            return IsReal(text, type) ? Accept(text) : new ValueInputResult(ValueInputProblem.NotAReal, null);
        }

        if (!ValueNotation.IsInteger(type))
        {
            return Accept(text);
        }

        // An expression is evaluated with the node-ID of the device in the DCF; it has no value to check here.
        // The marker comes first (CiA 306), except in what EdsDcfNet reads with a factor: 0xFF+2*$NODEID.
        if (text.StartsWith(NodeIdMarker, StringComparison.OrdinalIgnoreCase)
            || ValueNotation.ResolveNodeIdNumber(text, null, 1) is not null && text.Contains(NodeIdMarker, StringComparison.OrdinalIgnoreCase))
        {
            return Accept(text);
        }

        if (!ValueNotation.TryParseInteger(text, out BigInteger number))
        {
            return new ValueInputResult(ValueInputProblem.NotAnInteger, null);
        }

        if (DataTypeLimits.Of(type) is { Range: { } range } && CanOpenDataType.TryGetBitLength(type) is { } bits)
        {
            (BigInteger min, BigInteger max) = DataTypeLimits.Bounds(type, bits);

            // A hexadecimal or octal literal may spell the bit pattern: 0xFF for an INTEGER8 is -1 in
            // many files, and so is 0377, as EdsDcfNet reads them.
            if (IsHexadecimal(text) || IsOctal(text))
            {
                max = (BigInteger.One << bits) - 1;
            }

            if (number < min || number > max)
            {
                return new ValueInputResult(ValueInputProblem.OutOfRange, null, range);
            }
        }

        return Accept(text);
    }

    private static ValueInputResult Accept(string text) => new(ValueInputProblem.None, text);

    private static bool IsHexadecimal(string text) => text.StartsWith("0x", StringComparison.OrdinalIgnoreCase);

    private static bool IsOctal(string text) => text.Length > 1 && text[0] == '0' && !IsHexadecimal(text);

    private static bool IsReal(string text, ushort type)
    {
        // The bit pattern of the number (IEEE 754), as many files write it: 0x3F800000 is 1.0.
        if (IsHexadecimal(text))
        {
            return ValueNotation.TryParseInteger(text, out BigInteger pattern)
                && pattern < BigInteger.One << (type == CanOpenDataType.Real32 ? 32 : 64);
        }


        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number))
        {
            return false;
        }

        // REAL32 holds a single-precision number: a finite double that is too large for it would become infinity.
        return type != CanOpenDataType.Real32 || double.Abs(number) <= float.MaxValue;
    }
}

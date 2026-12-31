using System.Globalization;
using System.Numerics;
using EdsDcfNet;
using EdsDcfNet.Exceptions;
using EdsDcfNet.Utilities;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// The range <c>LowLimit</c> and <c>HighLimit</c> of an entry leave to its configured value. Values
/// are read as EdsDcfNet's validation reads them (rule VAL004), so that what is warned about here and
/// what is reported there agree.
/// </summary>
public sealed class ValueLimits
{
    private const string NodeIdMarker = "$NODEID";

    private readonly ushort _dataType;
    private readonly byte? _nodeId;
    private readonly Number? _low;
    private readonly Number? _high;

    private ValueLimits(ushort dataType, byte? nodeId, Number? low, Number? high, string range)
    {
        _dataType = dataType;
        _nodeId = nodeId;
        _low = low;
        _high = high;
        Range = range;
    }

    /// <summary>
    /// <c>0 … 1000</c>; for an integer type an end without a limit is the data type's. For a REAL
    /// type with one limit <c>≥ 0.5</c> or <c>≤ 10</c>. Notation only, never translated.
    /// </summary>
    public string Range { get; }

    /// <summary>
    /// The limits of an entry, or <see langword="null"/> when there is nothing to check a value
    /// against: no data type or one without comparable values (strings, DOMAIN, …), no limit that can
    /// be evaluated, or a low limit above the high limit.
    /// </summary>
    /// <param name="dataType">The CiA 301 data type index of the entry.</param>
    /// <param name="lowLimit"><c>LowLimit</c> as written.</param>
    /// <param name="highLimit"><c>HighLimit</c> as written.</param>
    /// <param name="nodeId">The node-ID of a DCF; without it a <c>$NODEID</c> limit is not applied.</param>
    public static ValueLimits? Of(ushort? dataType, string? lowLimit, string? highLimit, byte? nodeId)
    {
        if (dataType is not { } type || !IsComparable(type))
        {
            return null;
        }

        Number? low = Read(lowLimit, type, nodeId);
        Number? high = Read(highLimit, type, nodeId);
        if ((low is null && high is null) || (low is { } l && high is { } h && l.CompareTo(h) > 0))
        {
            return null;
        }

        return new ValueLimits(type, nodeId, low, high, Describe(type, low, high));
    }

    /// <summary>
    /// Both ends as engineering values, the lower one first, for a value that is transferred in
    /// <paramref name="bitLength"/> bits: an integer cannot leave what they hold. <see langword="null"/> when no
    /// value is left, when a REAL has one limit only, or when an end is too large to calculate with.
    /// </summary>
    /// <param name="bitLength">The bits, 1 to 64.</param>
    /// <param name="factor">What a raw value is multiplied by.</param>
    /// <param name="offset">What is added afterwards.</param>
    internal (decimal Low, decimal High)? EndsIn(int bitLength, decimal factor, decimal offset)
    {
        (Number? low, Number? high) = (_low, _high);
        if (!IsReal(_dataType))
        {
            (BigInteger min, BigInteger max) = DataTypeLimits.Bounds(_dataType, Math.Min(CanOpenDataType.TryGetBitLength(_dataType)!.Value, bitLength));
            (Number lowest, Number highest) = (new Number(min, 0), new Number(max, 0));
            low = low is { } l && l.CompareTo(lowest) > 0 ? l : lowest;
            high = high is { } h && h.CompareTo(highest) < 0 ? h : highest;
        }

        if (low is not { } from || high is not { } to || from.CompareTo(to) > 0)
        {
            return null;
        }

        try
        {
            decimal first = from.Times(factor) + offset;
            decimal last = to.Times(factor) + offset;
            return (Math.Min(first, last), Math.Max(first, last));
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether <paramref name="value"/> lies within the limits. <see langword="true"/> also for an
    /// empty value and for one that cannot be evaluated: whether it fits the data type is for
    /// <see cref="ValueInput"/> to say.
    /// </summary>
    public bool Allows(string? value)
    {
        if (Read(value, _dataType, _nodeId) is { } number)
        {
            return IsWithin(number);
        }

        // A formula whose result the data type cannot hold is outside the range, also at an end
        // that has no limit: the range shown ends at the bound of the data type there.
        return OverflowingFormula(value) is null;
    }

    private bool IsWithin(Number number)
        => (_low is not { } low || number.CompareTo(low) >= 0)
            && (_high is not { } high || number.CompareTo(high) <= 0);

    // The result of a $NODEID formula that Read could not take because the data type cannot hold it.
    private BigInteger? OverflowingFormula(string? value)
    {
        if (_nodeId is not { } id || value is null || !ValueNotation.IsInteger(_dataType))
        {
            return null;
        }

        string text = value.Trim();
        return text.Contains(NodeIdMarker, StringComparison.OrdinalIgnoreCase)
            ? ValueNotation.ResolveNodeIdNumber(text, null, id)
            : null;
    }

    private static bool IsComparable(ushort type)
        => ValueNotation.IsInteger(type) || IsReal(type);

    private static bool IsReal(ushort type) => type is CanOpenDataType.Real32 or CanOpenDataType.Real64;

    private static Number? Read(string? raw, ushort type, byte? nodeId)
    {
        string text = raw?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return null;
        }

        bool hexadecimal = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        if (text.Contains(NodeIdMarker, StringComparison.OrdinalIgnoreCase))
        {
            if (nodeId is null || IsReal(type))
            {
                return null;
            }
        }
        else if (IsReal(type) && hexadecimal)
        {
            // A bit pattern; the library does not compare it either.
            return null;
        }
        else if (type == CanOpenDataType.Boolean && hexadecimal && text is [_, _, '0' or '1'])
        {
            text = text[2..];
        }

        try
        {
            return CanOpenValueConverter.Parse(text, type, nodeId) switch
            {
                bool b => new Number(b ? 1 : 0, 0),
                float f => new Number(null, f, Single: true),
                double d => new Number(null, d),
                ulong u => new Number(u, 0),
                IConvertible c => new Number(c.ToInt64(CultureInfo.InvariantCulture), 0),
                _ => null,
            };
        }
        catch (Exception ex) when (ex is EdsParseException or FormatException or OverflowException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static string Describe(ushort type, Number? low, Number? high)
    {
        if (!IsReal(type) && CanOpenDataType.TryGetBitLength(type) is { } bits)
        {
            (BigInteger min, BigInteger max) = DataTypeLimits.Bounds(type, bits);
            low ??= new Number(min, 0);
            high ??= new Number(max, 0);
        }

        // Non-breaking spaces: the range stays on one line where the text around it wraps.
        return (low, high) switch
        {
            ({ } l, { } h) => $"{l}\u00A0…\u00A0{h}",
            ({ } l, null) => $"≥\u00A0{l}",
            _ => $"≤\u00A0{high}",
        };
    }

    // An integer of any CANopen width, or a REAL value.
    private readonly record struct Number(BigInteger? Integer, double Real, bool Single = false) : IComparable<Number>
    {
        public int CompareTo(Number other)
            => Integer is { } a && other.Integer is { } b ? a.CompareTo(b) : Real.CompareTo(other.Real);

        // A decimal has 28 places: it would round a very small REAL to zero, and cannot hold a very large one,
        // although the product is an ordinary number.
        public decimal Times(decimal factor)
        {
            string text = ToString();
            return Integer is null && Math.Abs(Real) is not (>= 1e-10 and <= 1e27)
                ? (decimal)(double.Parse(text, CultureInfo.InvariantCulture) * (double)factor)
                : decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture) * factor;
        }

        public override string ToString()
            => Integer?.ToString(CultureInfo.InvariantCulture)
                // A REAL32 is shown as the float it is; widened to double it would grow digits nobody wrote.
                ?? (Single ? ((float)Real).ToString(CultureInfo.InvariantCulture) : Real.ToString(CultureInfo.InvariantCulture));
    }
}

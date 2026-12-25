using System.Numerics;
using EdsDcfNet;
using EdsDcfNet.Exceptions;
using EdsDcfNet.Utilities;

namespace EdsDcfStudio.Core.Compatibility;

/// <summary>
/// The number a value of a file stands for. A <c>$NODEID</c> formula has another one for each node,
/// so both ends of the node-ID range are evaluated: two formulas are the same only when both agree.
/// </summary>
internal sealed class ComparedNumber
{
    /// <summary>The first end of the node-ID range.</summary>
    public const byte FirstNodeId = 1;

    /// <summary>The last end of the node-ID range.</summary>
    public const byte LastNodeId = 127;

    private readonly IComparable _first;
    private readonly IComparable _last;

    private ComparedNumber(IComparable first, IComparable last) => (_first, _last) = (first, last);

    /// <summary>Reads a value; <see langword="null"/> when there is none or it is no number of its type.</summary>
    /// <param name="text">The value, trimmed; empty when the file states none.</param>
    /// <param name="dataType">The data type of the entry; without one the value is read as the number it looks like.</param>
    /// <param name="nodeId">The node the value is for; without one it is read for both ends of the range.</param>
    public static ComparedNumber? Read(string text, ushort? dataType, byte? nodeId = null)
    {
        if (text.Length == 0)
        {
            return null;
        }

        ushort type = dataType.GetValueOrDefault() == 0 ? CanOpenDataType.Unsigned64 : dataType.GetValueOrDefault();
        if (type == CanOpenDataType.Boolean && (text.Equals("0x0", StringComparison.OrdinalIgnoreCase) || text.Equals("0x1", StringComparison.OrdinalIgnoreCase)))
        {
            // The reader accepts this notation, the converter does not.
            text = text.Substring(2);
        }

        try
        {
            IComparable? first = Number(CanOpenValueConverter.Parse(text, type, nodeId ?? FirstNodeId));
            IComparable? last = Number(CanOpenValueConverter.Parse(text, type, nodeId ?? LastNodeId));
            return first is null ? null : new ComparedNumber(first, last!);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or NotSupportedException or ArgumentException or EdsParseException)
        {
            return null;
        }
    }

    /// <summary>Whether two values say the same: the same text or the same number.</summary>
    public static bool AreSame(string before, ushort? typeBefore, string after, ushort? typeAfter, byte? nodeBefore = null, byte? nodeAfter = null)
        => string.Equals(before, after, StringComparison.Ordinal)
            || (Read(before, typeBefore, nodeBefore) is { } first && Read(after, typeAfter, nodeAfter) is { } second
                && Compare(first._first, second._first) == 0 && Compare(first._last, second._last) == 0);

    /// <summary>Whether this is below <paramref name="other"/> for any node.</summary>
    public bool IsBelow(ComparedNumber other) => Compare(_first, other._first) < 0 || Compare(_last, other._last) < 0;

    /// <summary>The number for a node as an unsigned one of up to 32 bits; <see langword="null"/> when it is none.</summary>
    public static uint? ReadUnsigned(string text, byte nodeId = FirstNodeId)
        => Read(text, CanOpenDataType.Unsigned32, nodeId) is { } number ? (uint)(BigInteger)number._first : null;

    /// <summary>The smallest or largest number of an integer type; <see langword="null"/> for any other type.</summary>
    public static ComparedNumber? BoundOf(ushort? dataType, bool upper)
    {
        ushort type = dataType.GetValueOrDefault();
        int bits = CanOpenDataType.TryGetBitLength(type).GetValueOrDefault();
        if (CanOpenDataType.IsSigned(type))
        {
            BigInteger half = BigInteger.One << (bits - 1);
            return Of(upper ? half - 1 : -half);
        }

        return CanOpenDataType.IsUnsigned(type) ? Of(upper ? (BigInteger.One << bits) - 1 : BigInteger.Zero) : null;

        static ComparedNumber Of(BigInteger bound) => new(bound, bound);
    }

    // Whole numbers exactly, others as double.
    private static int Compare(IComparable left, IComparable right)
        => left is BigInteger && right is BigInteger ? left.CompareTo(right) : Real(left).CompareTo(Real(right));

    private static double Real(IComparable number) => number is BigInteger whole ? (double)whole : (double)number;

    private static IComparable? Number(object value) => value switch
    {
        bool flag => flag ? BigInteger.One : BigInteger.Zero,
        float real => (double)real,
        double real => real,
        ulong whole => new BigInteger(whole),
        sbyte or byte or short or ushort or int or uint or long => new BigInteger(Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture)),
        _ => null,
    };
}

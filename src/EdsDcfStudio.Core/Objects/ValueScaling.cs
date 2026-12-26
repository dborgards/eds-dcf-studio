using System.Globalization;
using System.Numerics;
using EdsDcfNet;

namespace EdsDcfStudio.Core.Objects;

/// <summary>The outcome of <see cref="ValueScaling.Scale"/>.</summary>
/// <param name="Result">The new value as the file writes it, or why the data type cannot hold it.</param>
/// <param name="IsRounded">Whether the data type is an integer and the result was none.</param>
public sealed record ScaledValue(ValueInputResult Result, bool IsRounded);

/// <summary>Multiplies the number a value stands for by a factor and adds an offset, in the notation the value is written in.</summary>
public static class ValueScaling
{
    // Between these a decimal calculates exactly what is written; beyond them it would lose digits.
    private const double SmallestExact = 1e-9;
    private const double LargestExact = 1e15;

    /// <summary>
    /// The value of an entry times <paramref name="factor"/> plus <paramref name="offset"/>. For an
    /// integer type the result is rounded to the nearest whole number, halves away from zero, and
    /// written in the base of the old value.
    /// </summary>
    /// <param name="value">The value as written.</param>
    /// <param name="dataType">The CiA 301 data type index of the entry.</param>
    /// <param name="factor">What the value is multiplied by.</param>
    /// <param name="offset">What is added after that.</param>
    /// <returns>
    /// <see langword="null"/> when there is no number to calculate with: no value, a
    /// <c>$NODEID</c> expression, the bit pattern of a REAL, a BOOLEAN, a text, or a value its own
    /// data type cannot hold. A value that stays the same number is returned as written.
    /// </returns>
    public static ScaledValue? Scale(string? value, ushort? dataType, decimal factor, decimal offset)
    {
        if (string.IsNullOrWhiteSpace(value) || dataType is not { } type || type == CanOpenDataType.Boolean
            || !ValueInput.Check(value, type).IsValid)
        {
            return null;
        }

        if (type is CanOpenDataType.Real32 or CanOpenDataType.Real64)
        {
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double real)
                ? new ScaledValue(ValueInput.Check(ScaleReal(value, real, factor, offset), type), false)
                : null;
        }

        return ValueNotation.IsInteger(type) && ValueNotation.ReadInteger(value, type) is { } number
            ? ScaleInteger(value, number, type, factor, offset)
            : null;
    }

    private static ScaledValue ScaleInteger(string value, BigInteger number, ushort type, decimal factor, decimal offset)
    {
        decimal exact;
        try
        {
            exact = ((decimal)number * factor) + offset;
        }
        catch (OverflowException)
        {
            return new ScaledValue(new ValueInputResult(ValueInputProblem.OutOfRange, null, DataTypeLimits.Of(type)!.Range), false);
        }

        decimal rounded = Math.Round(exact, MidpointRounding.AwayFromZero);
        var result = (BigInteger)rounded;

        // Checked in decimal: the digits of a hexadecimal number could be taken for the pattern of another.
        ValueInputResult check = ValueInput.Check(result.ToString(CultureInfo.InvariantCulture), type);
        return new ScaledValue(
            check.IsValid ? check with { Value = result == number ? value : ValueNotation.WriteLike(result, value, type) } : check,
            rounded != exact);
    }

    private static string ScaleReal(string value, double number, decimal factor, decimal offset)
    {
        double product = number * (double)factor;
        double result = product + (double)offset;
        if (result.Equals(number))
        {
            return value;
        }

        // 0.1 times 3 is 0.3 in decimal, and 0.30000000000000004 in binary.
        return new[] { number, product, result }.All(IsExact)
            ? ((decimal.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture) * factor) + offset)
                .ToString("0.############################", CultureInfo.InvariantCulture)
            : result.ToString("R", CultureInfo.InvariantCulture);
    }

    private static bool IsExact(double number) => number == 0 || Math.Abs(number) is >= SmallestExact and < LargestExact;
}

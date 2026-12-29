using System.Globalization;
using System.Numerics;

namespace EdsDcfStudio.Core.Migration;

/// <summary>
/// A decimal number of any length, <c>Digits × 10^-Places</c>. A <see cref="decimal"/> has 28 places and
/// rounds in every step without a word, so what a rule makes of a value is calculated with this.
/// </summary>
internal readonly record struct ExactNumber(BigInteger Digits, int Places)
{
    private const int MaxPlaces = 28;

    // No data type has a larger exponent, and its power of ten would be a very long number.
    private const int MaxExponent = 1000;

    private static readonly BigInteger Largest = new(decimal.MaxValue);

    public static ExactNumber Of(decimal number)
    {
        int[] bits = decimal.GetBits(number);
        int places = (bits[3] >> 16) & 0xFF;
        BigInteger digits = ((BigInteger)(uint)bits[2] << 64) | ((BigInteger)(uint)bits[1] << 32) | (uint)bits[0];
        return new ExactNumber(number < 0 ? -digits : digits, places);
    }

    /// <summary><paramref name="number"/>; <see langword="null"/> when it is larger than any integer data type can hold by far.</summary>
    public static ExactNumber? Of(BigInteger number) => BigInteger.Abs(number) <= Largest ? new ExactNumber(number, 0) : null;

    /// <summary>Reads a real number as a device description has it, such as <c>-1.5e-3</c>; <see langword="null"/> when it is none.</summary>
    public static ExactNumber? Parse(string value)
    {
        string text = value.Trim();
        int e = text.IndexOfAny(['e', 'E']);
        string mantissa = e < 0 ? text : text[..e];
        int exponent = 0;
        if (e >= 0 && (!int.TryParse(text[(e + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent) || exponent is < -MaxExponent or > MaxExponent))
        {
            return null;
        }

        int point = mantissa.IndexOf('.', StringComparison.Ordinal);
        int places = point < 0 ? 0 : mantissa.Length - point - 1;
        return BigInteger.TryParse(point < 0 ? mantissa : mantissa.Remove(point, 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out BigInteger digits)
            ? new ExactNumber(digits, places - exponent).WithPlaces()
            : null;
    }

    public static ExactNumber operator *(ExactNumber left, ExactNumber right) => new(left.Digits * right.Digits, left.Places + right.Places);

    public static ExactNumber operator +(ExactNumber left, ExactNumber right)
    {
        int places = Math.Max(left.Places, right.Places);
        return new ExactNumber(left.DigitsAt(places) + right.DigitsAt(places), places);
    }

    /// <summary>The number when it has no fraction and a <see cref="decimal"/> has room for it; otherwise <see langword="null"/>.</summary>
    public BigInteger? ToInteger()
    {
        BigInteger whole = BigInteger.DivRem(Digits, BigInteger.Pow(10, Places), out BigInteger rest);
        return rest.IsZero && BigInteger.Abs(whole) <= Largest ? whole : null;
    }

    /// <summary>
    /// The number as a <see cref="decimal"/>; <see langword="null"/> when that would be another number:
    /// too large, or so small that digits are lost that a REAL64 still has room for.
    /// </summary>
    public decimal? ToDecimal()
    {
        BigInteger size = BigInteger.Abs(Digits);
        int length = size.ToString(CultureInfo.InvariantCulture).Length;
        int dropped = Math.Clamp(Math.Max(Places - MaxPlaces, length - MaxPlaces), 0, Places);
        BigInteger unit = BigInteger.Pow(10, dropped);
        BigInteger rounded = (size + (unit / 2)) / unit;
        if (rounded > Largest || BigInteger.Abs(size - (rounded * unit)) * 1_000_000_000_000 > size)
        {
            return null;
        }

        int[] bits = decimal.GetBits((decimal)rounded);
        return new decimal(bits[0], bits[1], bits[2], Digits.Sign < 0, (byte)(Places - dropped));
    }

    private BigInteger DigitsAt(int places) => Digits * BigInteger.Pow(10, places - Places);

    private ExactNumber WithPlaces() => Places < 0 ? new ExactNumber(DigitsAt(0), 0) : this;
}

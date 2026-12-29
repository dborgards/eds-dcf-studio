using System.Globalization;
using System.Text.RegularExpressions;

namespace EdsDcfStudio.Core.Migration;

/// <summary>One parameter of a device: an object, or one of its sub-objects.</summary>
/// <param name="Index">The index.</param>
/// <param name="SubIndex">The sub-index; 0 for an object without sub-objects, as it is on the bus.</param>
public readonly partial record struct ParameterAddress(ushort Index, byte SubIndex) : IComparable<ParameterAddress>
{
    /// <summary>Reads <c>0x2100:01</c>; the prefix and the sub-index may be left out.</summary>
    /// <param name="text">The text.</param>
    /// <param name="address">The address.</param>
    /// <returns><see langword="false"/> when the text is none.</returns>
    public static bool TryParse(string? text, out ParameterAddress address)
    {
        Match match = Pattern().Match(text?.Trim() ?? string.Empty);
        address = match.Success
            ? new ParameterAddress(
                ushort.Parse(match.Groups["index"].ValueSpan, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture),
                match.Groups["sub"].Success ? byte.Parse(match.Groups["sub"].ValueSpan, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture) : (byte)0)
            : default;
        return match.Success;
    }

    /// <inheritdoc />
    public int CompareTo(ParameterAddress other) => ((Index << 8) | SubIndex).CompareTo((other.Index << 8) | other.SubIndex);

    /// <summary><c>0x2100:01</c>.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"0x{Index:X4}:{SubIndex:X2}");

    [GeneratedRegex("^(0x)?(?<index>[0-9A-F]{4})(:(0x)?(?<sub>[0-9A-F]{1,2}))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}

/// <summary>A value that has another meaning in the new version.</summary>
/// <param name="From">The value of the old version.</param>
/// <param name="To">The value of the new version that says the same.</param>
public sealed record ValueReplacement(string From, string To);

/// <summary>
/// What the maker of a device states about one parameter between two versions, because the files
/// cannot say it. A value named in <paramref name="Values"/> is replaced; any other is multiplied by
/// <paramref name="Factor"/>, then <paramref name="Offset"/> is added.
/// </summary>
/// <param name="Object">The parameter in the old version.</param>
/// <param name="MovedTo">Where it is in the new version; <see langword="null"/> when it stayed.</param>
/// <param name="Factor">What a value is multiplied by; <see langword="null"/> for 1.</param>
/// <param name="Offset">What is added after that; <see langword="null"/> for 0.</param>
/// <param name="Values">Values with another meaning; may be empty.</param>
/// <param name="Note">Why, for the report; may be empty.</param>
public sealed record MigrationRule(
    ParameterAddress Object,
    ParameterAddress? MovedTo,
    decimal? Factor,
    decimal? Offset,
    IReadOnlyList<ValueReplacement> Values,
    string Note = "")
{
    /// <summary>Whether the rule says what becomes of the value, which settles a change of the data type.</summary>
    public bool ConvertsValue => Factor is not null || Offset is not null || Values.Count > 0;

    /// <summary>
    /// Whether <paramref name="number"/>, read from <paramref name="text"/>, is what the text says. A
    /// <see cref="decimal"/> rounds after 28 places when it is read, and the rule would be another one.
    /// </summary>
    /// <param name="text">The text, with a decimal point.</param>
    /// <param name="number">What was read from it.</param>
    public static bool IsExact(string text, decimal number)
    {
        ArgumentNullException.ThrowIfNull(text);
        return ExactNumber.Parse(text) is { } exact && (exact + ExactNumber.Of(-number)).Digits.IsZero;
    }

    /// <summary>Whether the rule says anything.</summary>
    public bool IsEmpty => MovedTo is null && !ConvertsValue;
}

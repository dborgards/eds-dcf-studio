using System.Globalization;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Documents;

/// <summary>
/// What may be typed for the entries of <c>[DeviceComissioning]</c>: the same for the "Create DCF"
/// form and for the editors of a DCF.
/// </summary>
public static class CommissioningInput
{
    /// <summary>The highest node-ID of CiA 301; the lowest is 1.</summary>
    public const byte MaxNodeId = 127;

    /// <summary>The node-ID <paramref name="text"/> names, decimal or <c>0x</c> hexadecimal; <see langword="null"/> when it is none.</summary>
    public static byte? NodeId(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Unsigned(text, MaxNodeId) is > 0 and var id ? (byte)id : null;
    }

    /// <summary>
    /// The <c>NetNumber</c> <paramref name="text"/> names, decimal or <c>0x</c> hexadecimal; 0 for
    /// an empty text and <see langword="null"/> when it is no UNSIGNED32.
    /// </summary>
    public static uint? NetNumber(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Trim().Length == 0 ? 0 : Unsigned(text, uint.MaxValue);
    }

    /// <summary>
    /// Whether <paramref name="name"/>, without the spaces around it, can be a <c>NodeName</c> or
    /// <c>NetworkName</c>: the writers refuse control characters, and CiA 306 limits the length.
    /// </summary>
    /// <param name="name">The name as typed; empty is allowed.</param>
    /// <param name="maximum">The longest the entry may be.</param>
    public static bool IsName(string name, int maximum)
    {
        ArgumentNullException.ThrowIfNull(name);
        string text = name.Trim();
        return !text.Any(char.IsControl) && text.Length <= maximum;
    }

    private static uint? Unsigned(string text, uint maximum)
        => ValueInput.CheckUnsigned(text, maximum, allowHexadecimal: true) is { IsValid: true, Value: { } value }
            ? uint.Parse(value, CultureInfo.InvariantCulture)
            : null;
}

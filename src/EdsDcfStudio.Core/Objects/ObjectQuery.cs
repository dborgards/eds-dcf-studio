using System.Globalization;
using System.Text.RegularExpressions;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// What someone typed to find an object: an index (<c>1018</c>, <c>0x1018</c>, <c>1018h</c>, a
/// prefix such as <c>10</c>), an index with a sub-index (<c>1018:1</c>, <c>0x1018:0x01</c>), or
/// part of a name.
/// </summary>
/// <param name="Text">The input without surrounding white space; what a name is searched for.</param>
/// <param name="IndexDigits">
/// The hexadecimal digits of the index part, upper-case and without <c>0x</c> (<c>1018</c>), or
/// <see langword="null"/> when the input cannot be an index.
/// </param>
/// <param name="SubIndex">The sub-index, when the input has one.</param>
public sealed record ObjectQuery(string Text, string? IndexDigits, byte? SubIndex)
{
    /// <summary>The query for no input at all; matches nothing.</summary>
    public static ObjectQuery Empty { get; } = new(string.Empty, null, null);

    /// <summary><see langword="true"/> when there is nothing to search for.</summary>
    public bool IsEmpty => Text.Length == 0;

    /// <summary>
    /// <see langword="true"/> when the input has the form of an index, so that it can name an
    /// object; it can still be part of a name as well (<c>dead</c>).
    /// </summary>
    public bool CanBeIndex => IndexDigits is not null;

    /// <summary>
    /// <see langword="true"/> when the input has a sub-index, which can only address; a name never
    /// contains it.
    /// </summary>
    public bool HasSubIndex => SubIndex is not null;

    /// <summary>The index the digits spell out (<c>0x1018</c> for <c>1018</c>, <c>0x0018</c> for <c>18</c>).</summary>
    public ushort? Index => IndexDigits is null ? null : ushort.Parse(IndexDigits, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    /// <summary>
    /// How well the address of an entry answers the query: 0 for its index, 1 for an index that
    /// starts with the digits typed, <see langword="null"/> for neither. A query with a sub-index
    /// is answered by that sub-object only.
    /// </summary>
    /// <param name="index">The index of the entry.</param>
    /// <param name="subIndex">The sub-index of a sub-object; <see langword="null"/> for an object.</param>
    public int? AddressRank(ushort index, byte? subIndex)
    {
        if (IndexDigits is not { } digits || (HasSubIndex && subIndex != SubIndex))
        {
            return null;
        }

        if (index == Index)
        {
            return 0;
        }

        return index.ToString("X4", CultureInfo.InvariantCulture).StartsWith(digits, StringComparison.Ordinal) ? 1 : null;
    }

    /// <summary>Reads what was typed. Never fails; input that is no address is a name.</summary>
    public static ObjectQuery Parse(string? input)
    {
        string text = input?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return Empty;
        }

        int colon = text.IndexOf(':', StringComparison.Ordinal);
        string indexPart = colon < 0 ? text : text[..colon];
        string subPart = colon < 0 ? string.Empty : text[(colon + 1)..].Trim();

        string? digits = HexDigits(indexPart.Trim(), maxLength: 4);
        if (digits is null)
        {
            return new ObjectQuery(text, null, null);
        }

        if (subPart.Length == 0)
        {
            // "1018:" is an index that is still being typed.
            return new ObjectQuery(text, digits, null);
        }

        return HexDigits(subPart, maxLength: 2) is { } sub
            ? new ObjectQuery(text, digits, byte.Parse(sub, NumberStyles.HexNumber, CultureInfo.InvariantCulture))
            : new ObjectQuery(text, null, null);
    }

    private static string? HexDigits(string text, int maxLength)
    {
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }

        // CiA 301 writes hexadecimal numbers as 1018h.
        if (text.EndsWith('h') || text.EndsWith('H'))
        {
            text = text[..^1];
        }

        return text.Length is > 0 && text.Length <= maxLength && text.All(char.IsAsciiHexDigit)
            ? text.ToUpperInvariant()
            : null;
    }
}

/// <summary>Reads the location of a validation finding, as EdsDcfNet writes it.</summary>
public static partial class ObjectPath
{
    /// <summary>
    /// Finds the object a finding belongs to in a path such as
    /// <c>ObjectDictionary.Objects[0x1018]</c> or <c>ObjectDictionary.Objects[0x1018].SubObjects[0x01]</c>.
    /// </summary>
    /// <returns><see langword="false"/> when the path does not name an object.</returns>
    public static bool TryParse(string? path, out ushort index, out byte? subIndex)
    {
        index = 0;
        subIndex = null;
        if (path is null || PathPattern().Match(path) is not { Success: true } match)
        {
            return false;
        }

        index = ushort.Parse(match.Groups["index"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        if (match.Groups["sub"] is { Success: true } sub)
        {
            subIndex = byte.Parse(sub.Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        return true;
    }

    [GeneratedRegex(@"^ObjectDictionary\.Objects\[0x(?<index>[0-9A-Fa-f]{1,4})\](?:\.SubObjects\[0x(?<sub>[0-9A-Fa-f]{1,2})\])?")]
    private static partial Regex PathPattern();
}

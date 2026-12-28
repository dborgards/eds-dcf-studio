using System.Text.RegularExpressions;

namespace EdsDcfStudio.Core.Objects;

/// <summary>What to look for in the texts and values of objects, and what to put in its place.</summary>
public sealed class TextReplacement
{
    private readonly string _find;
    private readonly string _with;
    private readonly StringComparison _comparison;
    private readonly bool _wholeText;
    private readonly Regex? _pattern;

    /// <summary>Says what is looked for, and compiles a regular expression.</summary>
    /// <param name="find">The text to look for; nothing is found while it is empty.</param>
    /// <param name="with">What takes its place; empty takes it out.</param>
    /// <param name="matchCase">Whether <c>a</c> and <c>A</c> are different.</param>
    /// <param name="wholeText">
    /// Whether only a text that is <paramref name="find"/> as a whole is meant, so that replacing
    /// <c>5</c> leaves <c>0x15</c> alone.
    /// </param>
    /// <param name="isPattern">
    /// Whether <paramref name="find"/> is a regular expression; <c>$1</c> or <c>${name}</c> in
    /// <paramref name="with"/> then stand for what its groups found.
    /// </param>
    public TextReplacement(string find, string with, bool matchCase = false, bool wholeText = false, bool isPattern = false)
    {
        ArgumentNullException.ThrowIfNull(find);
        ArgumentNullException.ThrowIfNull(with);
        (_find, _with, _wholeText) = (find, with, wholeText);

        // By character, not by the rules of a language: a value has none.
        _comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (isPattern && find.Length > 0)
        {
            _pattern = Compile(wholeText ? $@"\A(?:{find})\z" : find, with, matchCase);
            IsInvalid = _pattern is null;
        }
    }

    /// <summary>Whether the regular expression or its replacement cannot be used; nothing is found then.</summary>
    public bool IsInvalid { get; }

    /// <summary><paramref name="text"/> with every occurrence replaced; <see langword="null"/> when there is none.</summary>
    /// <param name="text">A name or value as the file has it.</param>
    public string? In(string? text)
    {
        if (string.IsNullOrEmpty(text) || _find.Length == 0 || IsInvalid)
        {
            return null;
        }

        if (_pattern is not null)
        {
            return _pattern.IsMatch(text) ? _pattern.Replace(text, _with) : null;
        }

        return _wholeText
            ? text.Equals(_find, _comparison) ? _with : null
            : text.Contains(_find, _comparison) ? text.Replace(_find, _with, _comparison) : null;
    }

    // The search runs with every key over thousands of texts. Without backtracking its time grows only with
    // their length; what needs backtracking (references back, lookarounds) is refused.
    private static Regex? Compile(string pattern, string with, bool matchCase)
    {
        try
        {
            var compiled = new Regex(pattern, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant | (matchCase ? RegexOptions.None : RegexOptions.IgnoreCase));

            // A replacement is read only when it is used; "$99999999999" names no group and throws.
            _ = compiled.Replace(string.Empty, with);
            return compiled;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}

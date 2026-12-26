namespace EdsDcfStudio.Core.Objects;

/// <summary>What to look for in the texts and values of objects, and what to put in its place.</summary>
/// <param name="Find">The text to look for; nothing is found while it is empty.</param>
/// <param name="With">What takes its place; empty takes it out.</param>
/// <param name="MatchCase">Whether <c>a</c> and <c>A</c> are different.</param>
/// <param name="WholeText">
/// Whether only a text that is <paramref name="Find"/> as a whole is meant, so that replacing
/// <c>5</c> leaves <c>0x15</c> alone.
/// </param>
public sealed record TextReplacement(string Find, string With, bool MatchCase = false, bool WholeText = false)
{
    /// <summary><paramref name="text"/> with every occurrence replaced; <see langword="null"/> when there is none.</summary>
    /// <param name="text">A name or value as the file has it.</param>
    public string? In(string? text)
    {
        if (string.IsNullOrEmpty(text) || Find.Length == 0)
        {
            return null;
        }

        // By character, not by the rules of a language: a value has none.
        StringComparison comparison = MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return WholeText
            ? text.Equals(Find, comparison) ? With : null
            : text.Contains(Find, comparison) ? text.Replace(Find, With, comparison) : null;
    }
}

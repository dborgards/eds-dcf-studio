using System.Globalization;
using System.Numerics;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// Finds the line of an EDS or DCF text that holds a reference no entry of the object dictionary
/// does: a range of <c>[DynamicChannels]</c>, or what the sections of a module name.
/// </summary>
public static class ReferenceLine
{
    /// <summary>
    /// The 1-based line of the key that names the object, or of the header of its section where the
    /// section has no such key; <see langword="null"/> when the text has no such section.
    /// </summary>
    /// <param name="reference">A reference of the document the text belongs to.</param>
    /// <param name="map">The sections of the text.</param>
    /// <param name="lines">The lines of the text.</param>
    public static int? Find(ObjectReference reference, SourceMap map, IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(lines);

        (string name, string key) = SectionAndKey(reference);
        if (map.Sections.FirstOrDefault(s => IsNamed(s.Name, name)) is not { } section)
        {
            return null;
        }

        for (int number = section.FirstLine + 1; number <= section.LastLine; number++)
        {
            string[] entry = lines[number - 1].Split('=', 2, StringSplitOptions.TrimEntries);
            if (entry.Length == 2 && (key.Length > 0 ? entry[0].Equals(key, StringComparison.OrdinalIgnoreCase) : Lists(entry, reference.Index)))
            {
                return number;
            }
        }

        return section.FirstLine;
    }

    // A file may pad the sub-index: [M1Fixed1A00sub01].
    private static bool IsNamed(string section, string name)
        => WithoutPadding(section).Equals(name, StringComparison.OrdinalIgnoreCase);

    private static string WithoutPadding(string section)
        => section.LastIndexOf("sub0", StringComparison.OrdinalIgnoreCase) is > 0 and var sub && section.Length == sub + "sub00".Length
            ? section.Remove(sub + "sub".Length, 1)
            : section;

    // [M1FixedObjects] and [M1SubExtends] name one object in each numbered key.
    private static bool Lists(string[] entry, ushort index)
        => int.TryParse(entry[0], NumberStyles.None, CultureInfo.InvariantCulture, out _)
            && ValueNotation.TryParseInteger(entry[1], out BigInteger listed)
            && listed == index;

    // Without an object the place is "[Section] Key" or "[Section]"; an object of a module has a
    // section of its own, [M1Fixed1A00sub1], and its links one more.
    private static (string Section, string Key) SectionAndKey(ObjectReference reference)
    {
        if (reference.HolderIndex is not { } holder)
        {
            string[] parts = reference.Place.TrimStart('[').Split(']', 2, StringSplitOptions.TrimEntries);
            return (parts[0], parts[1]);
        }

        string section = string.Create(CultureInfo.InvariantCulture, $"M{reference.Module}Fixed{holder:X4}");
        if (reference.Kind == ObjectReferenceKind.ObjectLink)
        {
            string[] link = reference.Place.Split(' ');
            return (section + link[0], link[1]);
        }

        return (reference.HolderSubIndex is { } sub ? string.Create(CultureInfo.InvariantCulture, $"{section}sub{sub:X}") : section, reference.Place);
    }
}

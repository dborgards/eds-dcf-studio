using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// The links of an object to others (<c>[6000ObjectLinks]</c>, CiA 306): whether a save can write a
/// change of them, what the user typed, and the change.
/// </summary>
public static class ObjectLinkList
{
    /// <summary>
    /// Whether the links of an object can be changed: in an EDS or DCF, where the model holds everything
    /// the file's section says. A save writes the section from the model, and what the library could not
    /// read would be lost.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="holder">The object with the links.</param>
    public static bool CanEdit(DeviceDocument document, CanOpenObject holder)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(holder);
        if (!document.Format.IsIni())
        {
            return false;
        }

        return document.SourceText is not { } text
            || SectionIn(text, holder.Index) is not { } section
            || IsReadCompletely(section);
    }

    /// <summary>The links as text: <c>0x6100, 0x6200</c>; <see langword="null"/> without any.</summary>
    /// <param name="links">The indices.</param>
    public static string? Write(IReadOnlyCollection<ushort> links)
    {
        ArgumentNullException.ThrowIfNull(links);
        return links.Count == 0 ? null : string.Join(", ", links.Select(ObjectDescriptions.Index));
    }

    /// <summary>
    /// Checks what the user typed: indices in hexadecimal, with or without <c>0x</c>, apart by commas,
    /// semicolons or spaces.
    /// </summary>
    /// <param name="input">The text; <see langword="null"/> is empty.</param>
    /// <returns>The list as <see cref="Write"/> writes it; no value for an empty one.</returns>
    public static ValueInputResult Check(string? input)
        => Parse(input) is { } links ? new ValueInputResult(ValueInputProblem.None, Write(links)) : new ValueInputResult(ValueInputProblem.NotAnIndexList, null);

    /// <summary>Reads a list as <see cref="Check"/> takes it; <see langword="null"/> when a part of it is no index.</summary>
    /// <param name="input">The text; <see langword="null"/> is empty.</param>
    public static IReadOnlyList<ushort>? Parse(string? input)
    {
        List<ushort> links = [];
        foreach (string part in (input ?? string.Empty).Split([',', ';', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!ushort.TryParse(StructureInput.HexDigits(part), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort index)
                || index < ObjectStructure.LowestIndex)
            {
                return null;
            }

            links.Add(index);
        }

        return links;
    }

    /// <summary>
    /// The change of an object's links. The model of an EDS keeps the text of the section as well, which
    /// is kept in step.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="holder">The object with the links.</param>
    /// <param name="links">The new links.</param>
    public static (Action Apply, Action Revert) Change(DeviceDocument document, CanOpenObject holder, IReadOnlyList<ushort> links)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(holder);
        ArgumentNullException.ThrowIfNull(links);
        ushort[] before = [.. holder.ObjectLinks];
        ushort[] after = [.. links];
        Dictionary<string, Dictionary<string, string>> sections = ObjectStructure.SectionsOf(document);
        (string name, Dictionary<string, string>? kept) = sections.FirstOrDefault(s => IsSection(s.Key, holder.Index));
        if (kept is null)
        {
            return (() => SetLinks(after), () => SetLinks(before));
        }

        Dictionary<string, string> written = new(kept.Comparer) { ["ObjectLinks"] = after.Length.ToString(CultureInfo.InvariantCulture) };
        for (int i = 0; i < after.Length; i++)
        {
            written[(i + 1).ToString(CultureInfo.InvariantCulture)] = ObjectDescriptions.Index(after[i]);
        }

        return (
            () =>
            {
                SetLinks(after);
                if (after.Length > 0)
                {
                    sections[name] = written;
                }
                else
                {
                    sections.Remove(name);
                }
            },
            () =>
            {
                SetLinks(before);
                sections[name] = kept;
            }
        );

        void SetLinks(ushort[] to)
        {
            holder.ObjectLinks.Clear();
            holder.ObjectLinks.AddRange(to);
        }
    }

    internal static bool IsSection(string section, ushort index)
        => section.EndsWith("ObjectLinks", StringComparison.OrdinalIgnoreCase) && ObjectStructure.BelongsTo(section, index);

    /// <summary>The entries of an object's link section in the text; <see langword="null"/> when it has none.</summary>
    internal static Dictionary<string, string>? SectionIn(string text, ushort index)
        => Read.GetValue(text, ReadSections).FirstOrDefault(s => IsSection(s.Name, index)).Entries;

    // One text is asked for many objects; it is read once, and forgotten with the text.
    private static readonly ConditionalWeakTable<string, List<(string Name, Dictionary<string, string> Entries)>> Read = [];

    private static List<(string Name, Dictionary<string, string> Entries)> ReadSections(string text)
    {
        // Most files have no such section.
        if (!text.Contains("ObjectLinks", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        string[] lines = SourceMap.SplitLines(text);
        return
        [
            .. SourceMap.Parse(lines).Sections
                .Where(s => s.Name.EndsWith("ObjectLinks", StringComparison.OrdinalIgnoreCase))
                .Select(s => (s.Name, EntriesOf(lines[s.FirstLine..s.LastLine]))),
        ];
    }

    private static Dictionary<string, string> EntriesOf(string[] lines)
    {
        Dictionary<string, string> entries = new(StringComparer.OrdinalIgnoreCase);
        foreach (string[] parts in lines
            .Select(l => l.Trim())
            .Where(l => !l.StartsWith(';'))
            .Select(l => l.Split('=', 2))
            .Where(p => p.Length == 2))
        {
            entries.TryAdd(parts[0].Trim(), parts[1].Trim());
        }

        return entries;
    }

    internal static string? KeyOf(Dictionary<string, string> section, int number)
        => section.Keys.FirstOrDefault(k => int.TryParse(k, NumberStyles.None, CultureInfo.InvariantCulture, out int found) && found == number);

    // The number of links, and as many entries as it says, numbered from 1, each an index.
    private static bool IsReadCompletely(Dictionary<string, string> section)
        => section.TryGetValue("ObjectLinks", out string? declared)
            && ValueNotation.TryParseInteger(declared, out BigInteger count)
            && count == section.Count - 1
            && Enumerable.Range(1, section.Count - 1).All(number => KeyOf(section, number) is { } key
                && ValueNotation.TryParseInteger(section[key], out BigInteger link) && link >= 0 && link <= ushort.MaxValue);
}

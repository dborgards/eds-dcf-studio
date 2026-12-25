using System.Globalization;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Documents;

/// <summary>The address of an object or sub-object in the object dictionary.</summary>
/// <param name="Index">The object's index.</param>
/// <param name="SubIndex"><see langword="null"/> for the object itself, the sub-index for a sub-object.</param>
public readonly record struct SourceObject(ushort Index, byte? SubIndex);

/// <summary>One <c>[section]</c> of an EDS or DCF file, located in its text.</summary>
/// <param name="Name">The section name as written, without the brackets, trimmed.</param>
/// <param name="FirstLine">The 1-based line of the section header.</param>
/// <param name="LastLine">
/// The 1-based last line that belongs to the section: its last entry. Blank lines and comments
/// that follow it, before the next header, are not counted.
/// </param>
/// <param name="Object">
/// The object or sub-object the section describes; <see langword="null"/> for sections like
/// <c>[FileInfo]</c> or <c>[DeviceInfo]</c>.
/// </param>
/// <param name="IsPrimary">
/// <see langword="true"/> for <c>[1018]</c> and <c>[1018sub1]</c>, <see langword="false"/> for a
/// companion section such as <c>[1018Name]</c>, <c>[1018Value]</c> or <c>[1018Denotation]</c>.
/// </param>
public sealed record SourceSection(string Name, int FirstLine, int LastLine, SourceObject? Object, bool IsPrimary);

/// <summary>
/// Where the sections of an EDS or DCF text are, and which object each of them describes; for an
/// XDD or XDC, where the elements of its objects are (<see cref="ParseXml"/>). The text is scanned once; the map answers both ways: which lines belong to an object, and which
/// object owns a line. Line numbers are 1-based, as in the findings of the INI validator.
/// </summary>
/// <remarks>
/// The scan is tolerant on purpose: it reads the text the user has, not text that passed
/// validation. Comments (<c>;</c>), blank lines, any line ending, surrounding whitespace and
/// upper or lower case in section names are accepted; a section it does not recognise is kept
/// without an object. When a section occurs twice, the first one answers
/// <see cref="TryGetLines"/>.
/// </remarks>
public sealed class SourceMap
{
    private static readonly string[] Companions = ["name", "value", "denotation", "objectlinks"];

    // The companion sections whose numbered keys are sub-indices ([xxxxObjectLinks] numbers links).
    private static readonly string[] SubIndexLists = ["name", "value", "denotation"];

    private readonly SourceSection[] _sections;

    // Compact sub-objects have no section of their own: `3=…` in [xxxxName], [xxxxValue] or
    // [xxxxDenotation] is the line of sub-index 3.
    private readonly Dictionary<SourceObject, int> _entryLines;
    private readonly Dictionary<int, SourceObject> _lineEntries;

    // Set for the text of an XDD or XDC, and then it answers instead of the sections.
    private readonly XmlSourceLines? _xml;

    private SourceMap(SourceSection[] sections, Dictionary<SourceObject, int> entryLines, Dictionary<int, SourceObject> lineEntries, int lineCount)
    {
        _sections = sections;
        _entryLines = entryLines;
        _lineEntries = lineEntries;
        LineCount = lineCount;
    }

    private SourceMap(XmlSourceLines xml, int lineCount)
        : this([], [], [], lineCount)
        => _xml = xml;

    /// <summary>A map of a text without sections.</summary>
    public static SourceMap Empty { get; } = new([], [], [], 0);

    /// <summary>The sections in the order they appear; none for an XDD or XDC.</summary>
    public IReadOnlyList<SourceSection> Sections => _sections;

    /// <summary>The number of lines of the scanned text.</summary>
    public int LineCount { get; }

    /// <summary>
    /// Splits <paramref name="text"/> into lines at <c>\r\n</c>, <c>\n</c> or <c>\r</c>. A line
    /// ending at the very end of the text does not start another line; empty text has no lines.
    /// </summary>
    public static string[] SplitLines(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        List<string> lines = [];
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is not ('\n' or '\r'))
            {
                continue;
            }

            lines.Add(text[start..i]);
            if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                i++;
            }

            start = i + 1;
        }

        if (start < text.Length)
        {
            lines.Add(text[start..]);
        }

        return [.. lines];
    }

    /// <summary>Scans EDS or DCF text.</summary>
    public static SourceMap Parse(string text) => Parse(SplitLines(text));

    /// <summary>Scans EDS or DCF text that is split into lines already (see <see cref="SplitLines"/>).</summary>
    public static SourceMap Parse(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        List<SourceSection> sections = [];
        Dictionary<SourceObject, int> entryLines = [];
        Dictionary<int, SourceObject> lineEntries = [];
        ushort? listOf = null;
        string? name = null;
        int first = 0;
        int last = 0;

        for (int i = 0; i < lines.Count; i++)
        {
            ReadOnlySpan<char> line = lines[i].AsSpan().Trim();
            if (TryReadHeader(line, out string header))
            {
                Close();
                name = header;
                first = last = i + 1;
                listOf = SubIndexListOwner(header);
            }
            else if (name is not null && line.Length > 0 && line[0] != ';')
            {
                last = i + 1;
                if (listOf is { } owner && TryReadSubIndexKey(line, out byte subIndex))
                {
                    var entry = new SourceObject(owner, subIndex);
                    entryLines.TryAdd(entry, i + 1);
                    lineEntries[i + 1] = entry;
                }
            }
        }

        Close();
        return new SourceMap([.. sections], entryLines, lineEntries, lines.Count);

        void Close()
        {
            if (name is not null)
            {
                bool known = TryParseSectionName(name, out SourceObject address, out bool primary);
                sections.Add(new SourceSection(name, first, last, known ? address : null, known && primary));
            }
        }
    }

    /// <summary>Reads XDD or XDC text; text that is not well-formed XML has an empty map.</summary>
    /// <param name="text">The text.</param>
    /// <param name="lineCount">The number of its lines (see <see cref="SplitLines"/>).</param>
    public static SourceMap ParseXml(string text, int lineCount)
    {
        ArgumentNullException.ThrowIfNull(text);

        return XmlSourceLines.Parse(text) is { } xml ? new SourceMap(xml, lineCount) : Empty;
    }

    /// <summary>
    /// The line of what a path of the model names, such as <c>ObjectDictionary.Objects[0x1018].DefaultValue</c>.
    /// In an EDS or DCF that is the header of the object's section. In an XDD or XDC it is the
    /// attribute or element that holds the value or, when the file has none, the element it belongs in.
    /// </summary>
    /// <returns><see langword="null"/> when the text has no line for it.</returns>
    public int? LineOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        return _xml is not null ? _xml.LineOf(path)
            : ObjectPath.TryParse(path, out ushort index, out byte? subIndex) && TryGetLines(index, subIndex, out int first, out _) ? first
            : null;
    }

    /// <summary>
    /// The lines of the section that describes the object or sub-object: its own section
    /// (<c>[1018]</c>, <c>[1018sub1]</c>) or, when the file has none, its first companion section.
    /// In an XDD or XDC, the lines of its element; those of an object include its sub-objects.
    /// </summary>
    /// <returns><see langword="false"/> when no section describes it.</returns>
    public bool TryGetLines(ushort index, byte? subIndex, out int firstLine, out int lastLine)
    {
        if (_xml is not null)
        {
            return _xml.TryGetLines(index, subIndex, out firstLine, out lastLine);
        }

        var wanted = new SourceObject(index, subIndex);
        SourceSection? found = null;
        foreach (SourceSection section in _sections)
        {
            if (section.Object != wanted)
            {
                continue;
            }

            if (section.IsPrimary)
            {
                found = section;
                break;
            }

            found ??= section;
        }

        if (found is null && subIndex is not null)
        {
            // A compact sub-object: its line in a companion list, else the object it is part of.
            if (_entryLines.TryGetValue(wanted, out int line))
            {
                firstLine = lastLine = line;
                return true;
            }

            return TryGetLines(index, null, out firstLine, out lastLine);
        }

        firstLine = found?.FirstLine ?? 0;
        lastLine = found?.LastLine ?? 0;
        return found is not null;
    }

    /// <summary>The object or sub-object whose section contains <paramref name="line"/>.</summary>
    /// <param name="line">A 1-based line number.</param>
    /// <param name="address">The object, or the sub-object when the line is in a sub-object's section.</param>
    /// <returns>
    /// <see langword="false"/> for a line in a section that describes no object (<c>[FileInfo]</c>),
    /// before the first section, in a comment or blank line between sections, or outside the text,
    /// and for a line of an XDD or XDC on which several objects are written.
    /// </returns>
    public bool TryGetObject(int line, out SourceObject address)
    {
        if (_xml is not null)
        {
            return _xml.TryGetObject(line, out address);
        }

        if (_lineEntries.TryGetValue(line, out address))
        {
            return true;
        }

        int low = 0;
        int high = _sections.Length - 1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            SourceSection section = _sections[middle];
            if (line < section.FirstLine)
            {
                high = middle - 1;
            }
            else if (line > section.LastLine)
            {
                low = middle + 1;
            }
            else
            {
                address = section.Object ?? default;
                return section.Object is not null;
            }
        }

        address = default;
        return false;
    }

    private static bool TryReadHeader(ReadOnlySpan<char> line, out string name)
    {
        name = string.Empty;
        if (line.Length < 2 || line[0] != '[')
        {
            return false;
        }

        int end = line.IndexOf(']');
        if (end < 0)
        {
            return false;
        }

        name = line[1..end].Trim().ToString();
        return true;
    }

    // 1018 · 1018sub1 · 1018Sub01 · 1018Name · 1018Value · 1018Denotation · 1018ObjectLinks
    private static bool TryParseSectionName(string name, out SourceObject address, out bool primary)
    {
        address = default;
        primary = true;
        if (name.Length < 4 || !ushort.TryParse(name.AsSpan(0, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort index)
            || !IsHex(name.AsSpan(0, 4)))
        {
            return false;
        }

        ReadOnlySpan<char> rest = name.AsSpan(4);
        if (rest.IsEmpty)
        {
            address = new SourceObject(index, null);
            return true;
        }

        if (ObjectStructure.TryParseSubSuffix(rest, out byte sub))
        {
            address = new SourceObject(index, sub);
            return true;
        }

        foreach (string companion in Companions)
        {
            if (rest.Equals(companion, StringComparison.OrdinalIgnoreCase))
            {
                address = new SourceObject(index, null);
                primary = false;
                return true;
            }
        }

        return false;
    }

    // The object a compact sub-object list belongs to: 1018Name, 1018Value, 1018Denotation.
    private static ushort? SubIndexListOwner(string sectionName)
    {
        if (sectionName.Length <= 4 || !IsHex(sectionName.AsSpan(0, 4)))
        {
            return null;
        }

        ReadOnlySpan<char> rest = sectionName.AsSpan(4);
        foreach (string list in SubIndexLists)
        {
            if (rest.Equals(list, StringComparison.OrdinalIgnoreCase))
            {
                return ushort.Parse(sectionName.AsSpan(0, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            }
        }

        return null;
    }

    // `3=…` or `0x3=…`; NrOfEntries and anything else is no sub-index.
    private static bool TryReadSubIndexKey(ReadOnlySpan<char> line, out byte subIndex)
    {
        subIndex = 0;
        int equals = line.IndexOf('=');
        if (equals <= 0)
        {
            return false;
        }

        ReadOnlySpan<char> key = line[..equals].Trim();
        return key.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? byte.TryParse(key[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out subIndex)
            : byte.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out subIndex);
    }

    private static bool IsHex(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }
}

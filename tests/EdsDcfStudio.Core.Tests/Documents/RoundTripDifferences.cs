using System.Text;
using System.Text.RegularExpressions;
using EdsDcfNet;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>What changed between a file and what the library writes for the model it read from it.</summary>
[Flags]
internal enum WriteDifferences
{
    None = 0,

    /// <summary>The kind of line ending differs.</summary>
    LineEndings = 1,

    /// <summary>The byte-order mark was dropped or added.</summary>
    Bom = 2,

    /// <summary>The bytes are in another encoding.</summary>
    Encoding = 4,

    /// <summary>The final newline was added or dropped.</summary>
    FinalNewline = 8,

    /// <summary>A comment that the file declares as preserved is gone.</summary>
    Comments = 16,

    /// <summary>A vendor section or an unknown key that the file declares as preserved is gone.</summary>
    UnknownContent = 32,

    /// <summary>Entries that both texts have appear in another order.</summary>
    KeyOrder = 64,

    /// <summary>An entry that both texts have is spelled differently (hex digits, case, spacing, indentation), or the blank lines differ.</summary>
    Formatting = 128,

    /// <summary>Lines of the file that are neither comments nor declared unknown content are not in the written text.</summary>
    EntriesLost = 256,

    /// <summary>The written text has lines that the file does not.</summary>
    EntriesAdded = 512,
}

/// <summary>Writes a corpus file back with the library and says what differs from the original bytes.</summary>
internal static partial class RoundTripDifferencesFinder
{
    /// <summary>The bytes the library writes for the model of <paramref name="document"/>, with default options.</summary>
    public static byte[] Write(DeviceDocument document)
    {
        using var stream = new MemoryStream();
        switch (document.Format)
        {
            case DeviceDescriptionFormat.Eds:
                CanOpenFile.Eds.WriteStream(document.DataSheet!, stream);
                break;
            case DeviceDescriptionFormat.Dcf:
                CanOpenFile.Dcf.WriteStream(document.Configuration!, stream);
                break;
            case DeviceDescriptionFormat.Xdd:
                CanOpenFile.Xdd.WriteStream(document.DataSheet!, stream);
                break;
            default:
                CanOpenFile.Xdc.WriteStream(document.Configuration!, stream);
                break;
        }

        return stream.ToArray();
    }

    /// <summary>Everything that differs between <paramref name="original"/> and <paramref name="written"/>, except the line ending, which is <see cref="LineEndingOf"/>.</summary>
    public static WriteDifferences Compare(CorpusFile file, byte[] original, byte[] written)
    {
        Decoded o = Decode(original, file.IsXml);
        Decoded w = Decode(written, file.IsXml);
        WriteDifferences result = WriteDifferences.None;

        if (RoundTripCorpus.KindOf(o.Text) != RoundTripCorpus.KindOf(w.Text))
        {
            result |= WriteDifferences.LineEndings;
        }

        if (o.HasBom != w.HasBom)
        {
            result |= WriteDifferences.Bom;
        }

        if (o.Encoding != w.Encoding)
        {
            result |= WriteDifferences.Encoding;
        }

        if (EndsWithNewline(o.Text) != EndsWithNewline(w.Text))
        {
            result |= WriteDifferences.FinalNewline;
        }

        string[] writtenLines = Lines(w.Text).Select(l => l.Trim()).ToArray();
        foreach (string gone in file.Preserved.Where(p => !writtenLines.Contains(p)))
        {
            result |= IsComment(gone) ? WriteDifferences.Comments : WriteDifferences.UnknownContent;
        }

        List<Entry> oe = Entries(o.Text, file.IsXml);
        List<Entry> we = Entries(w.Text, file.IsXml);
        var preservedSet = new HashSet<string>(file.Preserved);

        Dictionary<string, string> wr = we.GroupBy(e => e.Canon).ToDictionary(g => g.Key, g => g.First().Raw);
        Dictionary<string, string> or = oe.GroupBy(e => e.Canon).ToDictionary(g => g.Key, g => g.First().Raw);

        if (oe.Any(e => !wr.ContainsKey(e.Canon) && !preservedSet.Contains(e.Raw.Trim())))
        {
            result |= WriteDifferences.EntriesLost;
        }

        if (we.Any(e => !or.ContainsKey(e.Canon)))
        {
            result |= WriteDifferences.EntriesAdded;
        }

        if (!oe.Where(e => wr.ContainsKey(e.Canon)).Select(e => e.Canon).SequenceEqual(we.Where(e => or.ContainsKey(e.Canon)).Select(e => e.Canon)))
        {
            result |= WriteDifferences.KeyOrder;
        }

        bool spelled = oe.Any(e => wr.TryGetValue(e.Canon, out string? raw) && raw != e.Raw);
        bool blanks = !file.IsXml && BlankLines(o.Text) != BlankLines(w.Text);
        if (spelled || blanks)
        {
            result |= WriteDifferences.Formatting;
        }

        return result;
    }

    public static CorpusLineEnding? LineEndingOf(byte[] bytes, bool isXml) => RoundTripCorpus.KindOf(Decode(bytes, isXml).Text);

    private sealed record Decoded(string Text, bool HasBom, CorpusEncoding Encoding);

    private sealed record Entry(string Canon, string Raw);

    // Independent of the studio's own decoder on purpose: the tests must not agree with the code by construction.
    private static Decoded Decode(byte[] bytes, bool isXml)
    {
        if (bytes is [0xFF, 0xFE, ..])
        {
            return new Decoded(new UnicodeEncoding(false, false).GetString(bytes, 2, bytes.Length - 2), true, CorpusEncoding.Utf16Le);
        }

        bool bom = bytes is [0xEF, 0xBB, 0xBF, ..];
        byte[] content = bom ? bytes[3..] : bytes;
        bool ascii = content.All(b => b < 0x80);
        string head = Encoding.ASCII.GetString(content, 0, Math.Min(content.Length, 200));
        bool declaresLatin1 = isXml && DeclaresLatin1().IsMatch(head);

        if (!declaresLatin1)
        {
            try
            {
                string text = new UTF8Encoding(false, true).GetString(content);
                return new Decoded(text, bom, ascii ? CorpusEncoding.Ascii : CorpusEncoding.Utf8);
            }
            catch (DecoderFallbackException)
            {
                // Not UTF-8: ISO-8859-1, below.
            }
        }

        return new Decoded(Encoding.Latin1.GetString(content), bom, ascii && !declaresLatin1 ? CorpusEncoding.Ascii : CorpusEncoding.Latin1);
    }

    private static bool EndsWithNewline(string text) => text.EndsWith('\n') || text.EndsWith('\r');

    private static bool IsComment(string line) => line.StartsWith(';') || line.StartsWith("<!--", StringComparison.Ordinal);

    // The empty piece after a final line ending is not a blank line; the final newline has its own flag.
    private static int BlankLines(string text)
        => Lines(text).Count(string.IsNullOrWhiteSpace) - (EndsWithNewline(text) ? 1 : 0);

    private static string[] Lines(string text) => text.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);

    private static List<Entry> Entries(string text, bool isXml)
    {
        var entries = new List<Entry>();
        if (isXml)
        {
            foreach (string line in Lines(XmlComment().Replace(text, string.Empty)).Where(l => !string.IsNullOrWhiteSpace(l)))
            {
                entries.Add(new Entry(line.Trim(), line));
            }

            return entries;
        }

        string section = string.Empty;
        foreach (string line in Lines(text))
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith(';'))
            {
                continue;
            }

            if (trimmed.StartsWith('['))
            {
                section = trimmed.Trim('[', ']').Trim().ToLowerInvariant();
                entries.Add(new Entry($"[{section}]", line));
            }
            else
            {
                int eq = trimmed.IndexOf('=', StringComparison.Ordinal);
                string key = eq < 0 ? trimmed : trimmed[..eq].Trim();
                entries.Add(new Entry($"{section}|{key.ToLowerInvariant()}", line));
            }
        }

        return entries;
    }

    [GeneratedRegex("""^\s*<\?xml[^>]*encoding\s*=\s*["']iso-8859-1["']""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DeclaresLatin1();

    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex XmlComment();
}

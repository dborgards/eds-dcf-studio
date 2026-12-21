using System.Text;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>The line ending a corpus file uses.</summary>
internal enum CorpusLineEnding
{
    /// <summary>Every line ends in CR LF.</summary>
    Crlf,

    /// <summary>Every line ends in LF.</summary>
    Lf,

    /// <summary>Every line ends in a bare CR.</summary>
    Cr,

    /// <summary>CR LF and LF both occur, deliberately.</summary>
    Mixed,
}

/// <summary>The encoding of a corpus file's bytes.</summary>
internal enum CorpusEncoding
{
    /// <summary>Only bytes below 0x80; UTF-8 and ISO-8859-1 read it the same.</summary>
    Ascii,

    /// <summary>UTF-8 with non-ASCII text.</summary>
    Utf8,

    /// <summary>ISO-8859-1 with non-ASCII text (not valid UTF-8).</summary>
    Latin1,

    /// <summary>UTF-16 little endian with non-ASCII text.</summary>
    Utf16Le,
}

/// <summary>What a corpus file declares about its own bytes.</summary>
/// <param name="Name">File name in <c>TestData/roundtrip</c>; the name says what the file is for.</param>
/// <param name="LineEnding">The line ending of the whole file.</param>
/// <param name="Encoding">The encoding. Files with a non-ASCII encoding contain the word "Größe".</param>
/// <param name="HasBom">Whether the bytes start with a byte-order mark.</param>
/// <param name="FinalNewline">Whether the last line ends with a line ending.</param>
/// <param name="Preserved">
/// Text that is not part of the library's model and that a faithful save must keep: comments, vendor
/// sections and keys. Empty for files that hold nothing of the kind.
/// </param>
internal sealed record CorpusFile(
    string Name,
    CorpusLineEnding LineEnding,
    CorpusEncoding Encoding,
    bool HasBom,
    bool FinalNewline = true,
    params string[] Preserved)
{
    public DeviceDescriptionFormat Format
    {
        get
        {
            _ = DeviceDescriptionFormats.TryFromPath(Name, out DeviceDescriptionFormat format);
            return format;
        }
    }

    public bool IsXml => !Format.IsIni();

    public string Path => TestFiles.PathOf(System.IO.Path.Join("roundtrip", Name));

    /// <summary>The text encoding that turns the file's text into its bytes, with or without the mark.</summary>
    public System.Text.Encoding TextEncoding => Encoding switch
    {
        CorpusEncoding.Utf8 => new UTF8Encoding(false),
        CorpusEncoding.Latin1 => System.Text.Encoding.Latin1,
        CorpusEncoding.Utf16Le => new UnicodeEncoding(false, false),
        _ => new UTF8Encoding(false), // ASCII is the same in UTF-8; only a mark tells the two apart
    };

    /// <summary>The bytes of the mark the file starts with.</summary>
    public byte[] Bom => !HasBom ? [] : Encoding == CorpusEncoding.Utf16Le ? [0xFF, 0xFE] : [0xEF, 0xBB, 0xBF];

    public override string ToString() => Name;
}

/// <summary>The files of <c>TestData/roundtrip</c> and what they declare; see the README there.</summary>
internal static class RoundTripCorpus
{
    public const string NonAsciiWord = "Größe";

    public static IReadOnlyList<CorpusFile> All { get; } =
    [
        new("lf.eds", CorpusLineEnding.Lf, CorpusEncoding.Ascii, false),
        new("crlf.eds", CorpusLineEnding.Crlf, CorpusEncoding.Ascii, false),
        new("mixed-endings.eds", CorpusLineEnding.Mixed, CorpusEncoding.Ascii, false),
        new("cr-only.eds", CorpusLineEnding.Cr, CorpusEncoding.Ascii, false),
        new("utf8-no-bom.eds", CorpusLineEnding.Lf, CorpusEncoding.Utf8, false),
        new("utf8-bom.eds", CorpusLineEnding.Lf, CorpusEncoding.Utf8, true),
        new("latin1.eds", CorpusLineEnding.Lf, CorpusEncoding.Latin1, false),
        new("utf16le-bom.eds", CorpusLineEnding.Lf, CorpusEncoding.Utf16Le, true),
        new(
            "comments.eds", CorpusLineEnding.Lf, CorpusEncoding.Ascii, false, true,
            "; Comment before the first section", "; The vendor block", "; between keys", "; indented comment before a section", "; comment at the end"),
        new(
            "unknown-section.eds", CorpusLineEnding.Lf, CorpusEncoding.Ascii, false, true,
            "VendorFileTag=abc-123", "VendorSpecificFlag=1", "VendorHint=keep me", "[AcmeToolSettings]", "Retries=3", "[AcmeVendorExtras]", "Level=2"),
        new("formatting.eds", CorpusLineEnding.Lf, CorpusEncoding.Ascii, false, false),

        new("lf.dcf", CorpusLineEnding.Lf, CorpusEncoding.Ascii, false),
        new("crlf.dcf", CorpusLineEnding.Crlf, CorpusEncoding.Ascii, false),
        new("comments.dcf", CorpusLineEnding.Lf, CorpusEncoding.Ascii, false, true, "; Configuration with comments", "; commissioning data", "; the net", "; heartbeat in ms", "; end of file"),

        new("lf.xdd", CorpusLineEnding.Lf, CorpusEncoding.Ascii, false, false),
        new("crlf.xdd", CorpusLineEnding.Crlf, CorpusEncoding.Ascii, false, false),
        new("utf8-bom.xdd", CorpusLineEnding.Lf, CorpusEncoding.Utf8, true, false),
        new("latin1.xdd", CorpusLineEnding.Lf, CorpusEncoding.Latin1, false, false),
        new(
            "comments.xdd", CorpusLineEnding.Lf, CorpusEncoding.Ascii, false, true,
            "<!-- Comment before the root element -->", "<!-- header of the profile -->", "<!-- no device manager -->", "<!-- comment after the root element -->"),
        new("crlf.xdc", CorpusLineEnding.Crlf, CorpusEncoding.Ascii, false, false),
    ];

    public static CorpusFile Get(string name) => All.Single(f => f.Name == name);

    public static string Directory => System.IO.Path.GetDirectoryName(TestFiles.PathOf(System.IO.Path.Join("roundtrip", "x")))!;

    public static TheoryData<string> Names()
    {
        var data = new TheoryData<string>();
        foreach (CorpusFile file in All)
        {
            data.Add(file.Name);
        }

        return data;
    }

    /// <summary>The line ending of the platform, which is what the library writes when it is not told otherwise.</summary>
    public static CorpusLineEnding PlatformLineEnding => Environment.NewLine == "\r\n" ? CorpusLineEnding.Crlf : CorpusLineEnding.Lf;

    /// <summary>Counts of CR LF, bare LF and bare CR in <paramref name="text"/>.</summary>
    public static (int Crlf, int BareLf, int BareCr) CountLineEndings(string text)
    {
        int crlf = 0, lf = 0, cr = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    crlf++;
                    i++;
                }
                else
                {
                    cr++;
                }
            }
            else if (text[i] == '\n')
            {
                lf++;
            }
        }

        return (crlf, lf, cr);
    }

    /// <summary>The line ending kind of <paramref name="text"/>, or <see langword="null"/> when it has no line ending.</summary>
    public static CorpusLineEnding? KindOf(string text)
    {
        (int crlf, int lf, int cr) = CountLineEndings(text);
        return (crlf, lf, cr) switch
        {
            (0, 0, 0) => null,
            (_, 0, 0) => CorpusLineEnding.Crlf,
            (0, _, 0) => CorpusLineEnding.Lf,
            (0, 0, _) => CorpusLineEnding.Cr,
            _ => CorpusLineEnding.Mixed,
        };
    }
}

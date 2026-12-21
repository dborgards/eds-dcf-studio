using System.Text;
using System.Text.RegularExpressions;

namespace EdsDcfStudio.Core.Documents;

/// <summary>
/// Turns the bytes of a device description into text the way EdsDcfNet reads them, so that the
/// text the studio shows is the text the model was read from.
/// </summary>
/// <remarks>
/// INI files (EDS, DCF): a byte-order mark selects UTF-8, UTF-16 or UTF-32; otherwise strict
/// UTF-8, and when the bytes are not valid UTF-8, ISO-8859-1. XML files (XDD, XDC): a byte-order
/// mark, else the encoding the XML declaration names, else UTF-8. The mark itself is not part of
/// the text. What the encoding was is returned with the text (<see cref="SourceEncoding"/>), so the
/// file can be written back the same way.
/// </remarks>
internal static partial class SourceTextDecoder
{
    public static DecodedSource Decode(byte[] bytes, bool isXml)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        if (TryFindMark(bytes, out Encoding? marked, out int markLength))
        {
            return new(marked.GetString(bytes, markLength, bytes.Length - markLength), new SourceEncoding(marked, hasByteOrderMark: true));
        }

        if (!isXml)
        {
            try
            {
                return new(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes), SourceEncoding.Utf8);
            }
            catch (DecoderFallbackException)
            {
                // Neither marked nor UTF-8: a single-byte code page. Windows-1252 is what the tools
                // of this field write, and it equals ISO-8859-1 except for 0x80 to 0x9F, where
                // ISO-8859-1 has control characters that no description holds and Windows-1252
                // has the euro sign, typographic quotes and dashes. Every byte decodes and encodes
                // back to itself, so an unchanged file is still written as it was read.
                return new(Windows1252.GetString(bytes), new SourceEncoding(Windows1252, hasByteOrderMark: false, isAssumed: true));
            }
        }

        Encoding declared = DeclaredEncoding(bytes);
        return new(declared.GetString(bytes), new SourceEncoding(declared, hasByteOrderMark: false));
    }

    // Code pages are not built into .NET; the provider ships with the runtime.
    private static Encoding Windows1252 { get; } = CodePagesEncodingProvider.Instance.GetEncoding(1252)
        ?? throw new InvalidOperationException("The runtime has no Windows-1252 code page.");

    private static bool TryFindMark(byte[] bytes, out Encoding encoding, out int length)
    {
        (encoding, length) = bytes switch
        {
            [0xEF, 0xBB, 0xBF, ..] => (new UTF8Encoding(true), 3),
            [0xFF, 0xFE, 0x00, 0x00, ..] => (new UTF32Encoding(false, true), 4),
            [0x00, 0x00, 0xFE, 0xFF, ..] => (new UTF32Encoding(true, true), 4),
            [0xFF, 0xFE, ..] => (new UnicodeEncoding(false, true), 2),
            [0xFE, 0xFF, ..] => (new UnicodeEncoding(true, true), 2),
            _ => (Encoding.UTF8, 0),
        };

        return length > 0;
    }

    private static Encoding DeclaredEncoding(byte[] bytes)
    {
        string head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 200));
        if (DeclarationEncoding().Match(head) is { Success: true } match)
        {
            try
            {
                return Encoding.GetEncoding(match.Groups[1].Value);
            }
            catch (ArgumentException)
            {
                // The library has refused such a file already; UTF-8 is the best way to show it.
            }
        }

        return new UTF8Encoding(false);
    }

    [GeneratedRegex("""^\s*<\?xml[^>]*?encoding\s*=\s*["']([^"']+)["']""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DeclarationEncoding();
}

/// <summary>A file's text together with the encoding it was decoded with.</summary>
/// <param name="Text">The text, without the byte-order mark.</param>
/// <param name="Encoding">How to turn the text back into bytes.</param>
internal sealed record DecodedSource(string Text, SourceEncoding Encoding);

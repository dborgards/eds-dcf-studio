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
/// the text.
/// </remarks>
internal static partial class SourceTextDecoder
{
    public static string Decode(byte[] bytes, bool isXml)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        if (TryFindMark(bytes, out Encoding? marked, out int markLength))
        {
            return marked.GetString(bytes, markLength, bytes.Length - markLength);
        }

        if (!isXml)
        {
            try
            {
                return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Latin1.GetString(bytes);
            }
        }

        return DeclaredEncoding(bytes).GetString(bytes);
    }

    private static bool TryFindMark(byte[] bytes, out Encoding encoding, out int length)
    {
        (encoding, length) = bytes switch
        {
            [0xEF, 0xBB, 0xBF, ..] => (new UTF8Encoding(false), 3),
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

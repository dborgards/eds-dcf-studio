using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace EdsDcfStudio.Core.Documents;

/// <summary>
/// Turns the bytes of a device description into text the way EdsDcfNet reads them, so that the
/// text the studio shows is the text the model was read from.
/// </summary>
/// <remarks>
/// INI files (EDS, DCF): a byte-order mark selects UTF-8, UTF-16 or UTF-32; otherwise strict
/// UTF-8, and when the bytes are not valid UTF-8, Windows-1252. XML files (XDD, XDC): a byte-order
/// mark, else UTF-16 when the bytes begin like it, else the encoding the XML declaration names,
/// else UTF-8. The mark itself is not part of
/// the text. What the encoding was is returned with the text (<see cref="SourceEncoding"/>), so the
/// file can be written back the same way. A file whose bytes do not fit the encoding its mark
/// names is refused: replacing them would change the file with the next save.
/// </remarks>
internal static partial class SourceTextDecoder
{
    /// <summary>Decodes the bytes of a file.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <param name="isXml">Whether it is an XDD or XDC file.</param>
    /// <exception cref="DeviceDocumentException">
    /// The file begins with a byte-order mark and holds bytes that are not valid in its encoding
    /// (<see cref="DeviceDocumentError.Malformed"/>).
    /// </exception>
    public static DecodedSource Decode(byte[] bytes, bool isXml)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        if (TryFindMark(bytes, out Encoding? marked, out int markLength))
        {
            var encoding = new SourceEncoding(marked, hasByteOrderMark: true);
            try
            {
                return new(encoding.Encoding.GetString(bytes, markLength, bytes.Length - markLength), encoding);
            }
            catch (DecoderFallbackException ex)
            {
                // The exception's own index is not the position of the bytes for every encoding.
                int offset = FirstInvalidByte(marked, bytes, markLength);
                throw new DeviceDocumentException(
                    DeviceDocumentError.Malformed,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The byte order mark says {encoding.Name}, but the bytes are not valid {encoding.Name} from byte offset {offset}."),
                    ex);
            }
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

        var declared = new SourceEncoding(DeclaredEncoding(bytes), hasByteOrderMark: false);
        try
        {
            return new(declared.Encoding.GetString(bytes), declared);
        }
        catch (DecoderFallbackException ex)
        {
            // Replacing the bytes would change the file with the next save.
            throw new DeviceDocumentException(
                DeviceDocumentError.Malformed, $"The bytes are not valid {declared.Name}: {ex.Message}", ex);
        }
    }

    // Where the first sequence begins that the encoding cannot hold, counted from the start of the file.
    private static int FirstInvalidByte(Encoding encoding, byte[] bytes, int start)
    {
        int offset = start;
        while (offset < bytes.Length)
        {
            ReadOnlySpan<byte> rest = bytes.AsSpan(offset);
            int length = encoding switch
            {
                UTF8Encoding => Rune.DecodeFromUtf8(rest, out _, out int consumed) == OperationStatus.Done ? consumed : 0,
                UTF32Encoding => rest.Length >= 4 && Rune.IsValid(ReadUInt32(rest, encoding.CodePage == Utf32BigEndian)) ? 4 : 0,
                _ => Utf16Length(rest, encoding.CodePage == Utf16BigEndian),
            };
            if (length == 0)
            {
                break;
            }

            offset += length;
        }

        return offset;
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> bytes, bool bigEndian)
        => bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(bytes) : BinaryPrimitives.ReadUInt32LittleEndian(bytes);

    // The bytes of the character that begins here; 0 for half a code unit or an unpaired surrogate.
    private static int Utf16Length(ReadOnlySpan<byte> bytes, bool bigEndian)
    {
        if (bytes.Length < 2)
        {
            return 0;
        }

        char first = ReadChar(bytes, bigEndian);
        if (!char.IsSurrogate(first))
        {
            return 2;
        }

        return char.IsHighSurrogate(first) && bytes.Length >= 4 && char.IsLowSurrogate(ReadChar(bytes[2..], bigEndian)) ? 4 : 0;
    }

    private static char ReadChar(ReadOnlySpan<byte> bytes, bool bigEndian)
        => (char)(bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(bytes) : BinaryPrimitives.ReadUInt16LittleEndian(bytes));

    private const int Utf16BigEndian = 1201;

    private const int Utf32BigEndian = 12001;

    // Code pages are not built into .NET; the provider ships with the runtime.
    internal static Encoding Windows1252 { get; } = CodePagesEncodingProvider.Instance.GetEncoding(1252)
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
        // UTF-16 without a mark: an XML document begins with '<', and the library tells by that.
        if (bytes is [0x3C, 0x00, ..])
        {
            return new UnicodeEncoding(bigEndian: false, byteOrderMark: false);
        }

        if (bytes is [0x00, 0x3C, ..])
        {
            return new UnicodeEncoding(bigEndian: true, byteOrderMark: false);
        }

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

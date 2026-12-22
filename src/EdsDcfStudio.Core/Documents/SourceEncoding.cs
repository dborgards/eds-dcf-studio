using System.Text;

namespace EdsDcfStudio.Core.Documents;

/// <summary>
/// How the bytes of a file were turned into text, so that text can be turned back into the same
/// kind of bytes: the encoding that decoded the file and whether the file began with a
/// byte-order mark.
/// </summary>
public sealed class SourceEncoding
{
    private readonly Encoding _strict;

    /// <summary>Creates the description of an encoding.</summary>
    /// <param name="encoding">The encoding that decoded the file.</param>
    /// <param name="hasByteOrderMark">Whether the file began with a byte-order mark; it is written again.</param>
    public SourceEncoding(Encoding encoding, bool hasByteOrderMark)
        : this(encoding, hasByteOrderMark, isAssumed: false)
    {
    }

    /// <summary>Describes how a file's bytes were decoded.</summary>
    /// <param name="encoding">The encoding of the file.</param>
    /// <param name="hasByteOrderMark">Whether the file starts with the encoding's byte-order mark.</param>
    /// <param name="isAssumed">
    /// Whether nothing in the file names the encoding, so that it was chosen because the bytes are
    /// not UTF-8; see <see cref="IsAssumed"/>.
    /// </param>
    public SourceEncoding(Encoding encoding, bool hasByteOrderMark, bool isAssumed)
    {
        ArgumentNullException.ThrowIfNull(encoding);

        // A copy that refuses what it cannot represent, instead of writing '?' into the file.
        _strict = (Encoding)encoding.Clone();
        _strict.EncoderFallback = EncoderFallback.ExceptionFallback;
        _strict.DecoderFallback = DecoderFallback.ExceptionFallback;
        HasByteOrderMark = hasByteOrderMark;
        IsAssumed = isAssumed;
    }

    /// <summary>UTF-8 without a byte-order mark; what a file of plain ASCII is read as.</summary>
    public static SourceEncoding Utf8 { get; } = new(new UTF8Encoding(false), hasByteOrderMark: false);

    /// <summary>The encoding that decoded the file.</summary>
    public Encoding Encoding => _strict;

    /// <summary>Whether the file began with a byte-order mark.</summary>
    public bool HasByteOrderMark { get; }

    /// <summary>
    /// Whether the encoding is a guess: an EDS or DCF names none, and one that is neither marked
    /// nor valid UTF-8 is read as Windows-1252, the usual code page of the tools that wrote it.
    /// </summary>
    public bool IsAssumed { get; }

    /// <summary>The name of the encoding as it is commonly written, for example <c>UTF-8</c> or <c>Windows-1252</c>.</summary>
    public string Name => _strict switch
    {
        UTF8Encoding => "UTF-8",
        UnicodeEncoding { CodePage: 1201 } => "UTF-16 BE",
        UnicodeEncoding => "UTF-16 LE",
        UTF32Encoding { CodePage: 12001 } => "UTF-32 BE",
        UTF32Encoding => "UTF-32 LE",
        { CodePage: 1252 } => "Windows-1252",
        { CodePage: 28591 } => "ISO-8859-1",
        { CodePage: 20127 } => "ASCII",
        _ => _strict.WebName,
    };

    /// <summary>
    /// The bytes of <paramref name="text"/>: the byte-order mark when the file had one, then the
    /// text in the encoding of the file.
    /// </summary>
    /// <exception cref="EncoderFallbackException">
    /// The text holds a character the encoding cannot represent (a letter outside Windows-1252 in a
    /// file of that code page, for example); nothing is substituted.
    /// </exception>
    public byte[] GetBytes(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        byte[] preamble = HasByteOrderMark ? _strict.GetPreamble() : [];
        byte[] body = _strict.GetBytes(text);
        if (preamble.Length == 0)
        {
            return body;
        }

        byte[] bytes = new byte[preamble.Length + body.Length];
        preamble.CopyTo(bytes, 0);
        body.CopyTo(bytes, preamble.Length);
        return bytes;
    }
}

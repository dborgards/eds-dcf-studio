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
    {
        ArgumentNullException.ThrowIfNull(encoding);

        // A copy that refuses what it cannot represent, instead of writing '?' into the file.
        _strict = (Encoding)encoding.Clone();
        _strict.EncoderFallback = EncoderFallback.ExceptionFallback;
        _strict.DecoderFallback = DecoderFallback.ExceptionFallback;
        HasByteOrderMark = hasByteOrderMark;
    }

    /// <summary>UTF-8 without a byte-order mark; what a file of plain ASCII is read as.</summary>
    public static SourceEncoding Utf8 { get; } = new(new UTF8Encoding(false), hasByteOrderMark: false);

    /// <summary>The encoding that decoded the file.</summary>
    public Encoding Encoding => _strict;

    /// <summary>Whether the file began with a byte-order mark.</summary>
    public bool HasByteOrderMark { get; }

    /// <summary>
    /// The bytes of <paramref name="text"/>: the byte-order mark when the file had one, then the
    /// text in the encoding of the file.
    /// </summary>
    /// <exception cref="EncoderFallbackException">
    /// The text holds a character the encoding cannot represent (a letter outside ISO-8859-1 in a
    /// Latin-1 file, for example); nothing is substituted.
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

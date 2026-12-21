using System.Text;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>How the bytes of a file become text, and which encoding is said to have been used.</summary>
public sealed class SourceTextDecoderTests
{
    [Fact]
    public void Text_that_is_neither_marked_nor_utf8_is_read_as_windows_1252_and_said_to_be_assumed()
    {
        // 0x80 is the euro sign, 0x93 and 0x94 typographic quotes, 0x96 a dash; ISO-8859-1 has
        // control characters there. 0xF6 is "ö" in both.
        byte[] bytes = [.. "ParameterName=Preis in "u8, 0x80, (byte)' ', 0x93, (byte)'G', (byte)'r', 0xF6, 0xDF, (byte)'e', 0x94, (byte)' ', 0x96];

        DecodedSource decoded = SourceTextDecoder.Decode(bytes, isXml: false);

        decoded.Text.Should().Be("ParameterName=Preis in € “Größe” –");
        decoded.Encoding.Name.Should().Be("Windows-1252");
        decoded.Encoding.IsAssumed.Should().BeTrue();
        decoded.Encoding.HasByteOrderMark.Should().BeFalse();
        decoded.Encoding.GetBytes(decoded.Text).Should().Equal(bytes);
    }

    [Fact]
    public void Every_byte_of_an_assumed_file_is_written_back_as_it_was_read()
    {
        // Also the five bytes Windows-1252 leaves undefined (0x81, 0x8D, 0x8F, 0x90, 0x9D), and
        // 0xFF first so that the bytes are not UTF-8.
        byte[] bytes = [0xFF, .. Enumerable.Range(0, 256).Select(b => (byte)b)];

        DecodedSource decoded = SourceTextDecoder.Decode(bytes, isXml: false);

        decoded.Encoding.IsAssumed.Should().BeTrue();
        decoded.Encoding.GetBytes(decoded.Text).Should().Equal(bytes);
    }

    [Fact]
    public void A_character_windows_1252_lacks_is_refused_instead_of_written_as_a_question_mark()
    {
        DecodedSource decoded = SourceTextDecoder.Decode([(byte)'a', 0xE4], isXml: false);

        decoded.Encoding.Invoking(e => e.GetBytes("日本")).Should().Throw<EncoderFallbackException>();
        decoded.Encoding.GetBytes("€").Should().Equal(0x80);
    }

    [Theory]
    [InlineData(new byte[] { (byte)'a', (byte)'b' }, "UTF-8", false)]
    [InlineData(new byte[] { (byte)'a', 0xC3, 0xA4 }, "UTF-8", false)]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'a' }, "UTF-8", true)]
    [InlineData(new byte[] { 0xFF, 0xFE, (byte)'a', 0 }, "UTF-16 LE", true)]
    [InlineData(new byte[] { 0xFE, 0xFF, 0, (byte)'a' }, "UTF-16 BE", true)]
    public void An_encoding_the_bytes_show_is_not_an_assumption(byte[] bytes, string name, bool marked)
    {
        DecodedSource decoded = SourceTextDecoder.Decode(bytes, isXml: false);

        decoded.Text.Should().StartWith("a");
        decoded.Encoding.Name.Should().Be(name);
        decoded.Encoding.HasByteOrderMark.Should().Be(marked);
        decoded.Encoding.IsAssumed.Should().BeFalse();
    }

    [Fact]
    public void An_xml_file_is_read_with_the_encoding_it_declares()
    {
        byte[] bytes = [.. "<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?><a b=\""u8, 0xF6, .. "\"/>"u8];

        DecodedSource decoded = SourceTextDecoder.Decode(bytes, isXml: true);

        decoded.Text.Should().Contain("b=\"ö\"");
        decoded.Encoding.Name.Should().Be("ISO-8859-1");
        decoded.Encoding.IsAssumed.Should().BeFalse("the file names it");
    }
}

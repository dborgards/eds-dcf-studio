using System.Text;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>
/// The round-trip corpus (<c>TestData/roundtrip</c>, see the README there): what its files are, that they
/// open, and what writing them back with the library does to them today.
/// </summary>
public sealed class RoundTripCorpusTests
{
    private readonly DeviceDocumentService _service = new();

    public static TheoryData<string> Names() => RoundTripCorpus.Names();

    [Fact]
    public void Every_file_in_the_folder_is_in_the_catalogue_and_every_catalogue_entry_has_a_file()
    {
        string[] onDisk = [.. Directory.GetFiles(RoundTripCorpus.Directory)
            .Select(Path.GetFileName)
            .Where(n => n != "README.md")
            .Order(StringComparer.Ordinal)
            .Cast<string>()];
        string[] catalogued = [.. RoundTripCorpus.All.Select(f => f.Name).Order(StringComparer.Ordinal)];

        onDisk.Should().Equal(catalogued);
        catalogued.Should().OnlyHaveUniqueItems();
        Characterisation.Keys.Order(StringComparer.Ordinal).Should().Equal(catalogued, "every file has a row in the table of differences");
    }

    // The tripwire against Git or an editor normalising a file: the bytes must be what the catalogue says.
    [Theory]
    [MemberData(nameof(Names))]
    public async Task The_bytes_of_a_file_are_what_the_catalogue_declares(string name)
    {
        CorpusFile file = RoundTripCorpus.Get(name);
        byte[] bytes = await File.ReadAllBytesAsync(file.Path, TestContext.Current.CancellationToken);

        bytes.Take(file.Bom.Length).Should().Equal(file.Bom, "the mark is declared as {0}", file.HasBom);
        if (!file.HasBom)
        {
            bytes.Take(2).Should().NotEqual(new byte[] { 0xFF, 0xFE }).And.NotEqual(new byte[] { 0xFE, 0xFF });
            bytes.Take(3).Should().NotEqual(new byte[] { 0xEF, 0xBB, 0xBF });
        }

        string text = file.TextEncoding.GetString(bytes, file.Bom.Length, bytes.Length - file.Bom.Length);

        (int crlf, int lf, int cr) = RoundTripCorpus.CountLineEndings(text);
        switch (file.LineEnding)
        {
            case CorpusLineEnding.Crlf:
                crlf.Should().BePositive();
                (lf, cr).Should().Be((0, 0));
                break;
            case CorpusLineEnding.Lf:
                lf.Should().BePositive();
                (crlf, cr).Should().Be((0, 0));
                break;
            case CorpusLineEnding.Cr:
                cr.Should().BePositive();
                (crlf, lf).Should().Be((0, 0));
                break;
            default:
                crlf.Should().BePositive();
                lf.Should().BePositive();
                cr.Should().Be(0);
                break;
        }

        (text.EndsWith('\n') || text.EndsWith('\r')).Should().Be(file.FinalNewline);

        switch (file.Encoding)
        {
            case CorpusEncoding.Ascii:
                bytes.Skip(file.Bom.Length).Should().OnlyContain(b => b < 0x80);
                break;
            case CorpusEncoding.Utf8:
                text.Should().Contain(RoundTripCorpus.NonAsciiWord);
                bytes.Should().ContainInConsecutiveOrder(Encoding.UTF8.GetBytes(RoundTripCorpus.NonAsciiWord), "UTF-8 spells ö and ß with two bytes each");
                Func<string> strict = () => new UTF8Encoding(false, true).GetString(bytes, file.Bom.Length, bytes.Length - file.Bom.Length);
                strict.Should().NotThrow();
                break;
            case CorpusEncoding.Latin1:
                bytes.Should().ContainInConsecutiveOrder(Encoding.Latin1.GetBytes(RoundTripCorpus.NonAsciiWord));
                Func<string> invalid = () => new UTF8Encoding(false, true).GetString(bytes);
                invalid.Should().Throw<DecoderFallbackException>("the bytes of a Latin-1 file are not UTF-8");
                break;
            default:
                bytes.Should().ContainInConsecutiveOrder(Encoding.Unicode.GetBytes(RoundTripCorpus.NonAsciiWord));
                break;
        }

        foreach (string preserved in file.Preserved)
        {
            text.Split(["\r\n", "\n", "\r"], StringSplitOptions.None).Select(l => l.Trim()).Should().Contain(preserved);
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task A_file_opens_and_its_text_is_its_bytes(string name)
    {
        CorpusFile file = RoundTripCorpus.Get(name);

        DeviceDocument document = await _service.OpenAsync(file.Path, TestContext.Current.CancellationToken);

        document.Format.Should().Be(file.Format);
        document.DeviceInfo.ProductName.Should().NotBeNullOrEmpty();
        document.ObjectDictionary.Objects.Should().NotBeEmpty();

        // Encoding the text the studio shows gives back the file, so nothing about the bytes is lost on the way in.
        byte[] original = await File.ReadAllBytesAsync(file.Path, TestContext.Current.CancellationToken);
        byte[] encoded = [.. file.Bom, .. file.TextEncoding.GetBytes(document.SourceText!)];
        encoded.Should().Equal(original);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task The_library_writes_the_line_ending_of_the_platform(string name)
    {
        CorpusFile file = RoundTripCorpus.Get(name);
        DeviceDocument document = await _service.OpenAsync(file.Path, TestContext.Current.CancellationToken);

        byte[] written = RoundTripDifferencesFinder.Write(document);

        RoundTripDifferencesFinder.LineEndingOf(written, file.IsXml).Should().Be(RoundTripCorpus.PlatformLineEnding);
    }

    // Where writing stands today. Each row is what the library's own writer changes in a file it has read:
    // the measured truth, not the goal. The editor work must drive every row to None; a row changes only
    // when the behaviour really changes, and never to hide a regression. The line endings are not in the
    // table because they depend on the platform (the library writes Environment.NewLine): they differ
    // exactly when the file's own line ending is not the platform's.
    private static readonly Dictionary<string, WriteDifferences> Characterisation = new()
    {
        ["lf.eds"] = WriteDifferences.KeyOrder | WriteDifferences.Formatting | WriteDifferences.EntriesLost,
        ["crlf.eds"] = WriteDifferences.KeyOrder | WriteDifferences.Formatting | WriteDifferences.EntriesLost,
        ["mixed-endings.eds"] = WriteDifferences.KeyOrder | WriteDifferences.Formatting | WriteDifferences.EntriesLost,
        ["cr-only.eds"] = WriteDifferences.KeyOrder | WriteDifferences.Formatting | WriteDifferences.EntriesLost,
        ["utf8-no-bom.eds"] = WriteDifferences.KeyOrder | WriteDifferences.Formatting | WriteDifferences.EntriesLost,
        ["utf8-bom.eds"] = WriteDifferences.Bom | WriteDifferences.KeyOrder | WriteDifferences.Formatting | WriteDifferences.EntriesLost,
        ["latin1.eds"] = WriteDifferences.Encoding | WriteDifferences.KeyOrder | WriteDifferences.Formatting | WriteDifferences.EntriesLost,
        ["utf16le-bom.eds"] = WriteDifferences.Bom | WriteDifferences.Encoding | WriteDifferences.KeyOrder | WriteDifferences.Formatting | WriteDifferences.EntriesLost,
        ["comments.eds"] = WriteDifferences.Comments | WriteDifferences.KeyOrder | WriteDifferences.Formatting | WriteDifferences.EntriesLost,
        ["unknown-section.eds"] = WriteDifferences.KeyOrder | WriteDifferences.Formatting | WriteDifferences.EntriesLost,
        ["formatting.eds"] = WriteDifferences.FinalNewline | WriteDifferences.KeyOrder | WriteDifferences.Formatting | WriteDifferences.EntriesLost,
        ["lf.dcf"] = WriteDifferences.KeyOrder | WriteDifferences.Formatting | WriteDifferences.EntriesLost,
        ["crlf.dcf"] = WriteDifferences.KeyOrder | WriteDifferences.Formatting | WriteDifferences.EntriesLost,
        ["comments.dcf"] = WriteDifferences.Comments | WriteDifferences.KeyOrder | WriteDifferences.Formatting | WriteDifferences.EntriesLost,
        ["lf.xdd"] = WriteDifferences.None,
        ["crlf.xdd"] = WriteDifferences.None,
        ["utf8-bom.xdd"] = WriteDifferences.Bom,
        ["latin1.xdd"] = WriteDifferences.Encoding | WriteDifferences.EntriesLost | WriteDifferences.EntriesAdded,
        ["comments.xdd"] = WriteDifferences.FinalNewline | WriteDifferences.Comments | WriteDifferences.Formatting | WriteDifferences.EntriesLost | WriteDifferences.EntriesAdded,
        ["crlf.xdc"] = WriteDifferences.None,
    };

    [Theory]
    [MemberData(nameof(Names))]
    public async Task Writing_a_file_back_with_the_library_changes_what_the_table_says(string name)
    {
        CorpusFile file = RoundTripCorpus.Get(name);
        DeviceDocument document = await _service.OpenAsync(file.Path, TestContext.Current.CancellationToken);
        byte[] original = await File.ReadAllBytesAsync(file.Path, TestContext.Current.CancellationToken);

        byte[] written = RoundTripDifferencesFinder.Write(document);
        WriteDifferences actual = RoundTripDifferencesFinder.Compare(file, original, written);

        WriteDifferences expected = Characterisation[name];
        if (file.LineEnding != RoundTripCorpus.PlatformLineEnding)
        {
            expected |= WriteDifferences.LineEndings;
        }

        actual.Should().Be(expected, "bytes equal: {0}", original.AsSpan().SequenceEqual(written));
    }
}

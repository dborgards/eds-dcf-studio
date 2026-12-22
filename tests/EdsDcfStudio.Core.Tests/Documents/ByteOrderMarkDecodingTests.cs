using System.Text;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>A byte-order mark names the encoding: bytes that do not fit it are refused, not replaced.</summary>
public sealed class ByteOrderMarkDecodingTests : IDisposable
{
    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
    private readonly DeviceDocumentService _service = new();

    public ByteOrderMarkDecodingTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public async Task A_utf8_marked_file_with_a_byte_that_is_not_utf8_is_refused_and_left_as_it_is()
    {
        // The mark, "; ", a lone 0xE4 and a line feed, in front of the sample.
        byte[] bytes = [0xEF, 0xBB, 0xBF, 0x3B, 0x20, 0xE4, 0x0A, .. await Sample()];
        string path = await Write(bytes);

        Func<Task> open = () => _service.OpenAsync(path, TestContext.Current.CancellationToken);

        DeviceDocumentException refused = (await open.Should().ThrowAsync<DeviceDocumentException>()).Which;
        refused.Error.Should().Be(DeviceDocumentError.Malformed);
        refused.Message.Should().Contain("UTF-8").And.Contain("byte offset 5");
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(bytes);
    }

    [Theory]
    // A high surrogate followed by a space, a low surrogate on its own, a high one at the end, half a code unit.
    [InlineData(new byte[] { 0xFF, 0xFE, 0x3B, 0, 0x00, 0xD8, 0x20, 0 }, "UTF-16 LE", 4)]
    [InlineData(new byte[] { 0xFF, 0xFE, 0x3B, 0, 0x00, 0xDC, 0x20, 0 }, "UTF-16 LE", 4)]
    [InlineData(new byte[] { 0xFF, 0xFE, 0x3B, 0, 0x00, 0xD8 }, "UTF-16 LE", 4)]
    [InlineData(new byte[] { 0xFF, 0xFE, 0x3B, 0, 0x20 }, "UTF-16 LE", 4)]
    [InlineData(new byte[] { 0xFE, 0xFF, 0, 0x3B, 0xD8, 0x00 }, "UTF-16 BE", 4)]
    [InlineData(new byte[] { 0xFF, 0xFE, 0, 0, 0x3B, 0, 0, 0, 0, 0, 0x11, 0 }, "UTF-32 LE", 8)]
    [InlineData(new byte[] { 0x00, 0x00, 0xFE, 0xFF, 0, 0, 0xD8, 0 }, "UTF-32 BE", 4)]
    [InlineData(new byte[] { 0x00, 0x00, 0xFE, 0xFF, 0, 0 }, "UTF-32 BE", 4)]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0xC3, 0xA4, 0xE4 }, "UTF-8", 5)]
    public async Task The_refusal_names_the_encoding_and_where_the_first_invalid_bytes_are(byte[] bytes, string encoding, int offset)
    {
        string path = await Write(bytes);

        Func<Task> open = () => _service.OpenAsync(path, TestContext.Current.CancellationToken);

        (await open.Should().ThrowAsync<DeviceDocumentException>())
            .Which.Message.Should().Contain(encoding).And.EndWith($"byte offset {offset}.");
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-16")]
    [InlineData("utf-16BE")]
    [InlineData("utf-32")]
    [InlineData("utf-32BE")]
    public async Task A_valid_marked_file_is_saved_as_the_bytes_it_was(string name)
    {
        var encoding = Encoding.GetEncoding(name);
        // U+FFFD written by whoever made the file is a character like any other.
        string text = "; ä € 𝄞 \uFFFD\n" + Encoding.UTF8.GetString(await Sample());
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(text)];
        string path = await Write(bytes);

        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        opened.SourceText.Should().Be(text);
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(bytes);
        File.Exists(path + ".bak").Should().BeFalse();
    }

    [Fact]
    public async Task An_unmarked_file_that_is_not_utf8_is_still_read_as_windows_1252()
    {
        byte[] bytes = [0x3B, 0x20, 0xE4, 0x0A, .. await Sample()];
        string path = await Write(bytes);

        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        opened.SourceEncoding!.Name.Should().Be("Windows-1252");
        opened.SourceText.Should().StartWith("; ä\n");
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(bytes);
    }

    [Fact]
    public async Task A_folder_check_reports_such_a_file_as_malformed()
    {
        string path = await Write([0xEF, 0xBB, 0xBF, 0x3B, 0x20, 0xE4, 0x0A, .. await Sample()]);
        var validator = new FolderValidator(_service);

        FolderFileResult result = await validator.CheckFileAsync(
            new FolderFile(path, "device.eds"), null, "0.0.0", DateTimeOffset.UnixEpoch, cancellationToken: TestContext.Current.CancellationToken);

        result.Failure.Should().Be(DeviceDocumentError.Malformed);
        result.FailureMessage.Should().Contain("byte offset 5");
    }

    private static Task<byte[]> Sample() => File.ReadAllBytesAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken);

    private async Task<string> Write(byte[] bytes)
    {
        string path = Path.Join(_directory, "device.eds");
        await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);
        return path;
    }
}

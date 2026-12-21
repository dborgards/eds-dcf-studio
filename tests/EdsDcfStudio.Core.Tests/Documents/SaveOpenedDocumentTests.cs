using System.Text;
using EdsDcfNet;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Templates;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>Saving a file that was opened: lossless, in its own encoding, with a backup.</summary>
public sealed class SaveOpenedDocumentTests : IDisposable
{
    private const string NewName = "Renamed device type";

    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
    private readonly DeviceDocumentService _service = new();

    public SaveOpenedDocumentTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    public static TheoryData<string> IniNames()
    {
        var data = new TheoryData<string>();
        foreach (CorpusFile file in RoundTripCorpus.All.Where(f => f.Format.IsIni()))
        {
            data.Add(file.Name);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task An_unchanged_document_is_saved_byte_for_byte_without_a_backup(string name)
    {
        string path = Copy(name);
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

        DeviceDocument saved = await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
        File.Exists(path + ".bak").Should().BeFalse();
        Directory.GetFiles(_directory).Should().HaveCount(1, "no temporary file stays behind");
        saved.SourceText.Should().Be(opened.SourceText);
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task One_changed_value_changes_one_line_and_nothing_else(string name)
    {
        string path = Copy(name);
        CorpusFile corpus = RoundTripCorpus.Get(name);
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = NewName;

        DeviceDocument saved = await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        byte[] after = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        File.ReadAllBytes(path + ".bak").Should().Equal(before, "the previous content survives as .bak");

        // Same encoding and byte-order mark: the file starts with the mark it had, and decodes with the same encoding.
        after.Take(corpus.Bom.Length).Should().Equal(corpus.Bom);
        Encoding encoding = corpus.TextEncoding;
        string beforeText = encoding.GetString(before, corpus.Bom.Length, before.Length - corpus.Bom.Length);
        string afterText = encoding.GetString(after, corpus.Bom.Length, after.Length - corpus.Bom.Length);
        afterText.Should().Contain(NewName);
        if (corpus.Encoding == CorpusEncoding.Latin1)
        {
            after.Should().Contain(b => b >= 0x80, "the Latin-1 bytes are still Latin-1");
        }

        List<string> beforeLines = SplitKeepingTerminators(beforeText);
        List<string> afterLines = SplitKeepingTerminators(afterText);
        afterLines.Should().HaveCount(beforeLines.Count);
        int differing = 0;
        for (int i = 0; i < beforeLines.Count; i++)
        {
            if (beforeLines[i] == afterLines[i])
            {
                continue;
            }

            differing++;
            afterLines[i].TrimEnd('\r', '\n').Should().EndWith(NewName);
            LineTerminator(afterLines[i]).Should().Be(LineTerminator(beforeLines[i]), "the line keeps its own terminator");
        }

        differing.Should().Be(1);

        DeviceDocument reopened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        reopened.ObjectDictionary.Objects[0x1000].ParameterName.Should().Be(NewName);
        saved.SourceText.Should().Be(reopened.SourceText);
        saved.SourceEncoding!.HasByteOrderMark.Should().Be(corpus.HasBom);
    }

    [Fact]
    public async Task A_second_save_overwrites_the_older_backup()
    {
        string path = Copy("lf.eds");
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = "First";
        DeviceDocument first = await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);
        byte[] afterFirst = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        first.ObjectDictionary.Objects[0x1000].ParameterName = "Second";

        await _service.SaveAsync(first, path, TestContext.Current.CancellationToken);

        (await File.ReadAllBytesAsync(path + ".bak", TestContext.Current.CancellationToken)).Should().Equal(afterFirst);
        (await _service.OpenAsync(path, TestContext.Current.CancellationToken)).ObjectDictionary.Objects[0x1000].ParameterName.Should().Be("Second");
    }

    [Theory]
    [InlineData("latin1.eds")]
    [InlineData("utf8-bom.eds")]
    [InlineData("utf16le-bom.eds")]
    public async Task A_character_the_encoding_can_hold_is_written_in_that_encoding(string name)
    {
        string path = Copy(name);
        CorpusFile corpus = RoundTripCorpus.Get(name);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = "Größe ä";

        await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        byte[] after = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        after.Take(corpus.Bom.Length).Should().Equal(corpus.Bom);
        corpus.TextEncoding.GetString(after, corpus.Bom.Length, after.Length - corpus.Bom.Length).Should().Contain("ParameterName=Größe ä");
    }

    [Fact]
    public async Task A_character_a_latin1_file_cannot_hold_is_refused_and_nothing_is_written()
    {
        string path = Copy("latin1.eds");
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = "Ventil 日本語";

        Func<Task> save = () => _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        (await save.Should().ThrowAsync<DeviceDocumentException>()).Which.Error.Should().Be(DeviceDocumentError.UnencodableText);
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
        Directory.GetFiles(_directory).Should().Equal([path], "neither a backup nor a temporary file");
    }

    [Theory]
    [InlineData("lf.xdd")]
    [InlineData("crlf.xdc")]
    public async Task An_opened_xml_document_is_refused_and_the_message_names_the_library_issue(string name)
    {
        string path = Copy(name);
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

        Func<Task> save = () => _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        (await save.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("dborgards/eds-dcf-net#763");
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
    }

    [Fact]
    public async Task An_opened_document_is_not_saved_to_another_path()
    {
        string path = Copy("lf.eds");
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

        Func<Task> save = () => _service.SaveAsync(opened, Path.Join(_directory, "other.eds"), TestContext.Current.CancellationToken);

        await save.Should().ThrowAsync<InvalidOperationException>();
        File.Exists(Path.Join(_directory, "other.eds")).Should().BeFalse();
    }

    [Fact]
    public async Task A_failing_replace_leaves_the_original_intact_and_no_temporary_file()
    {
        string path = Copy("crlf.eds");
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = NewName;

        // A non-empty directory where the backup belongs: the replace cannot succeed on any platform.
        Directory.CreateDirectory(path + ".bak");
        await File.WriteAllTextAsync(Path.Join(path + ".bak", "keep.txt"), "x", TestContext.Current.CancellationToken);

        Func<Task> save = () => _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        (await save.Should().ThrowAsync<DeviceDocumentException>()).Which.Error.Should().Be(DeviceDocumentError.Unwritable);
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
        Directory.GetFiles(_directory).Should().Equal([path]);
    }

    [Fact]
    public async Task A_link_stays_a_link_and_the_file_it_points_to_is_replaced()
    {
        string target = Copy(RoundTripCorpus.All.First(f => f.Format.IsIni()).Name);
        byte[] before = await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken);
        string links = Directory.CreateDirectory(Path.Join(_directory, "links")).FullName;
        string link = Path.Join(links, "link" + Path.GetExtension(target));
        try
        {
            File.CreateSymbolicLink(link, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("This account cannot create symbolic links: " + ex.Message);
        }

        DeviceDocument opened = await _service.OpenAsync(link, TestContext.Current.CancellationToken);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = NewName;

        await _service.SaveAsync(opened, link, TestContext.Current.CancellationToken);

        new FileInfo(link).LinkTarget.Should().Be(target);
        (await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken)).Should().NotEqual(before);
        File.ReadAllBytes(target + ".bak").Should().Equal(before);
        Directory.GetFiles(links).Should().HaveCount(1, "backup and temporary file belong beside the real file");
    }

    [Fact]
    public async Task A_new_eds_is_written_with_crlf_and_without_a_byte_order_mark()
    {
        DeviceDocument created = _service.CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == "cia301"), new NewDeviceOptions("Vendor", "Größe"));
        string path = Path.Join(_directory, "new.eds");

        await _service.SaveAsync(created, path, TestContext.Current.CancellationToken);

        byte[] bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        bytes.Take(3).Should().NotEqual([0xEF, 0xBB, 0xBF]);
        string text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        text.Should().Contain("Größe");
        (int crlf, int lf, int cr) = RoundTripCorpus.CountLineEndings(text);
        crlf.Should().BeGreaterThan(10);
        (lf, cr).Should().Be((0, 0));
    }

    [Fact]
    public async Task A_new_xdd_keeps_the_library_default_line_ending_which_is_the_platforms()
    {
        DeviceDocument created = _service.CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == "cia301"), new NewDeviceOptions("Vendor", "Device"));
        string path = Path.Join(_directory, "new.xdd");

        await _service.SaveAsync(created, path, TestContext.Current.CancellationToken);

        RoundTripCorpus.KindOf(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Should().Be(RoundTripCorpus.PlatformLineEnding);
    }

    [Fact]
    public async Task Saving_a_new_document_over_an_existing_file_keeps_a_backup()
    {
        string path = Path.Join(_directory, "new.eds");
        await File.WriteAllTextAsync(path, "old", TestContext.Current.CancellationToken);
        DeviceDocument created = _service.CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == "cia301"), new NewDeviceOptions("Vendor", "Device"));

        await _service.SaveAsync(created, path, TestContext.Current.CancellationToken);

        (await File.ReadAllTextAsync(path + ".bak", TestContext.Current.CancellationToken)).Should().Be("old");
        (await _service.OpenAsync(path, TestContext.Current.CancellationToken)).DeviceInfo.ProductName.Should().Be("Device");
    }

    private string Copy(string name)
    {
        string path = Path.Join(_directory, name);
        File.Copy(RoundTripCorpus.Get(name).Path, path);
        return path;
    }

    private static List<string> SplitKeepingTerminators(string text)
    {
        var lines = new List<string>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r' || text[i] == '\n')
            {
                if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                lines.Add(text[start..(i + 1)]);
                start = i + 1;
            }
        }

        if (start < text.Length)
        {
            lines.Add(text[start..]);
        }

        return lines;
    }

    private static string LineTerminator(string line) => line[line.TrimEnd('\r', '\n').Length..];
}

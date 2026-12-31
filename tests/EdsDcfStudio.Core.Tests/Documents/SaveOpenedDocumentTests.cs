using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EdsDcfNet;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Templates;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>Saving a file that was opened: lossless, in its own encoding, with a backup.</summary>
public sealed class SaveOpenedDocumentTests : IDisposable
{
    private const string NewName = "Renamed device type";

    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
    // Later than, and different from, every date and time the corpus files state.
    private static readonly DateTimeOffset Now = new(2027, 3, 4, 15, 6, 0, TimeSpan.Zero);

    private const string DateLine = "ModificationDate=03-04-2027";
    private const string TimeLine = "ModificationTime=03:06PM";

    private readonly DeviceDocumentService _service = new(new FixedTime(Now));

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
    public async Task One_changed_value_changes_its_line_and_the_modification_date_and_time(string name)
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

        ChangedLines(beforeText, afterText).Should().BeEquivalentTo([ParameterNameLine(beforeText), TimeLine, DateLine]);

        DeviceDocument reopened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        reopened.ObjectDictionary.Objects[0x1000].ParameterName.Should().Be(NewName);
        saved.SourceText.Should().Be(reopened.SourceText);
        saved.SourceEncoding!.HasByteOrderMark.Should().Be(corpus.HasBom);
    }

    [Theory]
    [InlineData("lf.eds")]
    [InlineData("lf.dcf")]
    public async Task A_save_leaves_who_modified_the_file_and_its_version_and_revision_to_the_user(string name)
    {
        string path = Path.Join(_directory, name);
        string text = (await File.ReadAllTextAsync(RoundTripCorpus.Get(name).Path, TestContext.Current.CancellationToken))
            .Replace("ModifiedBy=EdsDcf Studio", "ModifiedBy=Somebody", StringComparison.Ordinal)
            .Replace("FileRevision=0", "FileRevision=7", StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = NewName;

        DeviceDocument saved = await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        saved.SourceText.Should().Contain("ModifiedBy=Somebody\n").And.Contain("FileRevision=7\n").And.Contain("FileVersion=1\n")
            .And.Contain(DateLine).And.Contain(TimeLine);
        saved.FileInfo.ModificationDate.Should().Be("03-04-2027");
    }

    [Fact]
    public async Task A_save_after_a_save_without_a_further_change_changes_nothing()
    {
        string path = Copy("lf.eds");
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = NewName;
        DeviceDocument saved = await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);
        byte[] first = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        var later = new DeviceDocumentService(new FixedTime(Now.AddDays(1)));

        await later.SaveAsync(saved, path, TestContext.Current.CancellationToken);

        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(first);
    }

    [Fact]
    public async Task A_file_without_modification_date_and_time_gets_them_at_the_end_of_FileInfo()
    {
        string path = Path.Join(_directory, "bare.eds");
        string text = (await File.ReadAllTextAsync(RoundTripCorpus.Get("lf.eds").Path, TestContext.Current.CancellationToken))
            .Replace("ModificationTime=10:00AM\n", string.Empty, StringComparison.Ordinal)
            .Replace("ModificationDate=12-20-2026\n", string.Empty, StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = NewName;

        DeviceDocument saved = await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        List<string> added = [.. SplitKeepingTerminators(saved.SourceText!).Except(SplitKeepingTerminators(text))];
        added.Select(l => l.TrimEnd()).Should().BeEquivalentTo([$"ParameterName={NewName}", TimeLine, DateLine]);
        saved.SourceText!.IndexOf(DateLine, StringComparison.Ordinal).Should().BeLessThan(saved.SourceText.IndexOf("[DeviceInfo]", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("crlf.eds")]
    [InlineData("crlf.dcf")]
    public async Task A_failed_replace_leaves_the_modification_date_time_and_file_name_of_the_model(string name)
    {
        string path = Copy(name);
        string other = Path.Join(_directory, "other" + Path.GetExtension(name));
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = NewName;
        var before = (opened.FileInfo.ModificationDate, opened.FileInfo.ModificationTime, opened.FileInfo.FileName);

        foreach (string target in new[] { path, other })
        {
            // A target that is a folder cannot be written; neither can a file whose backup is a non-empty folder.
            Directory.CreateDirectory(target == path ? path + ".bak" : other);
            await File.WriteAllTextAsync(Path.Join(target == path ? path + ".bak" : other, "keep.txt"), "x", TestContext.Current.CancellationToken);

            Func<Task> save = () => _service.SaveAsync(opened, target, TestContext.Current.CancellationToken);

            (await save.Should().ThrowAsync<DeviceDocumentException>()).Which.Error.Should().Be(DeviceDocumentError.Unwritable);
            (opened.FileInfo.ModificationDate, opened.FileInfo.ModificationTime, opened.FileInfo.FileName).Should().Be(before);
        }
    }

    [Fact]
    public async Task A_cancelled_save_leaves_the_model_as_it_was()
    {
        string path = Copy("lf.eds");
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = NewName;
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        Func<Task> save = () => _service.SaveAsync(opened, Path.Join(_directory, "other.eds"), cancelled.Token);

        await save.Should().ThrowAsync<OperationCanceledException>();
        opened.FileInfo.FileName.Should().Be("sample-device.eds");
        opened.FileInfo.ModificationDate.Should().Be("12-20-2026");
        opened.FileInfo.ModificationTime.Should().Be("10:00AM");
    }

    [Fact]
    public async Task A_file_name_the_encoding_cannot_hold_is_refused_and_the_model_keeps_its_own()
    {
        DeviceDocument opened = await _service.OpenAsync(Copy("latin1.eds"), TestContext.Current.CancellationToken);
        string other = Path.Join(_directory, "日本.eds");

        Func<Task> save = () => _service.SaveAsync(opened, other, TestContext.Current.CancellationToken);

        (await save.Should().ThrowAsync<DeviceDocumentException>()).Which.Error.Should().Be(DeviceDocumentError.UnencodableText);
        opened.FileInfo.FileName.Should().Be("sample-device.eds");
        opened.FileInfo.ModificationDate.Should().Be("12-20-2026");
        File.Exists(other).Should().BeFalse();
    }

    [Theory]
    [InlineData("1.0", 2)]
    [InlineData("010", 11)]
    public async Task A_changed_file_version_is_written_as_the_number_whatever_the_file_spelled(string spelled, byte version)
    {
        string path = Path.Join(_directory, "version.eds");
        string text = (await File.ReadAllTextAsync(RoundTripCorpus.Get("lf.eds").Path, TestContext.Current.CancellationToken))
            .Replace("FileVersion=1\n", $"FileVersion={spelled}\n", StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        opened.FileInfo.FileVersion = version;

        DeviceDocument saved = await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        saved.SourceText.Should().Contain($"FileVersion={version}\n");
    }

    [Fact]
    public async Task A_new_device_keeps_who_the_user_says_modified_it()
    {
        DeviceDocument created = _service.CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == "cia301"), new NewDeviceOptions("Vendor", "Device"));
        created.FileInfo.ModifiedBy.Should().Be(DeviceDocumentService.ToolName);
        created.FileInfo.ModifiedBy = "Somebody";

        DeviceDocument saved = await _service.SaveAsync(created, Path.Join(_directory, "new.eds"), TestContext.Current.CancellationToken);

        saved.SourceText.Should().Contain("ModifiedBy=Somebody");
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
    public async Task An_unchanged_opened_xml_document_saves_to_the_same_bytes(string name)
    {
        string path = Copy(name);
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

        await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
        Directory.GetFiles(_directory).Should().Equal([path]);
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task Save_as_of_an_unchanged_document_changes_the_file_name_and_the_modification_date_and_time(string name)
    {
        string path = Copy(name);
        string other = Path.Join(_directory, "other" + Path.GetExtension(name));
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

        DeviceDocument saved = await _service.SaveAsync(opened, other, TestContext.Current.CancellationToken);

        CorpusFile corpus = RoundTripCorpus.Get(name);
        byte[] after = await File.ReadAllBytesAsync(other, TestContext.Current.CancellationToken);
        after.Take(corpus.Bom.Length).Should().Equal(corpus.Bom);
        ChangedLines(Decode(corpus, before), Decode(corpus, after)).Should().BeEquivalentTo(
            [FileNameLine(Decode(corpus, before), Path.GetFileName(other)), TimeLine, DateLine]);
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
        Directory.GetFiles(_directory).Should().BeEquivalentTo([path, other], "no backup and no temporary file");
        saved.FilePath.Should().Be(other);
        saved.FileName.Should().Be(Path.GetFileName(other));
        saved.SourceText.Should().Be(Decode(corpus, after));
        saved.FileInfo.FileName.Should().Be(Path.GetFileName(other));
        saved.SourceEncoding.Should().Be(opened.SourceEncoding);
    }

    [Theory]
    [MemberData(nameof(IniNames))]
    public async Task Save_as_of_a_changed_document_adds_only_the_changed_value_to_that_and_keeps_the_encoding(string name)
    {
        string path = Copy(name);
        string other = Path.Join(_directory, "other" + Path.GetExtension(name));
        CorpusFile corpus = RoundTripCorpus.Get(name);
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = NewName;

        await _service.SaveAsync(opened, other, TestContext.Current.CancellationToken);

        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before, "the original is not touched");
        File.Exists(path + ".bak").Should().BeFalse();
        byte[] after = await File.ReadAllBytesAsync(other, TestContext.Current.CancellationToken);
        after.Take(corpus.Bom.Length).Should().Equal(corpus.Bom);
        Encoding encoding = corpus.TextEncoding;
        string beforeText = Decode(corpus, before);
        ChangedLines(beforeText, encoding.GetString(after, corpus.Bom.Length, after.Length - corpus.Bom.Length)).Should().BeEquivalentTo(
            [ParameterNameLine(beforeText), FileNameLine(beforeText, "other" + Path.GetExtension(name)), TimeLine, DateLine]);
        if (corpus.Encoding == CorpusEncoding.Latin1)
        {
            after.Should().Contain(b => b >= 0x80, "the Latin-1 bytes are still Latin-1");
        }
    }

    [Fact]
    public async Task Save_as_over_an_existing_file_keeps_it_as_a_backup()
    {
        string path = Copy("lf.eds");
        string other = Path.Join(_directory, "other.eds");
        await File.WriteAllTextAsync(other, "old", TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

        DeviceDocument saved = await _service.SaveAsync(opened, other, TestContext.Current.CancellationToken);

        (await File.ReadAllTextAsync(other + ".bak", TestContext.Current.CancellationToken)).Should().Be("old");
        (await File.ReadAllTextAsync(other, TestContext.Current.CancellationToken)).Should().Be(saved.SourceText);
    }

    [Theory]
    [InlineData("other.dcf")]
    [InlineData("other.xdd")]
    [InlineData("other.txt")]
    public async Task Save_as_into_another_format_is_refused(string otherName)
    {
        string path = Copy("lf.eds");
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

        Func<Task> save = () => _service.SaveAsync(opened, Path.Join(_directory, otherName), TestContext.Current.CancellationToken);

        (await save.Should().ThrowAsync<DeviceDocumentException>()).Which.Error.Should().Be(DeviceDocumentError.UnsupportedFormat);
        Directory.GetFiles(_directory).Should().Equal([path]);
    }

    [Fact]
    public async Task An_opened_xml_document_is_saved_under_another_name_and_leaves_the_original()
    {
        string path = Copy("lf.xdd");
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        string other = Path.Join(_directory, "other.xdd");

        DeviceDocument saved = await _service.SaveAsync(opened, other, TestContext.Current.CancellationToken);

        saved.FilePath.Should().Be(other);
        saved.FileInfo.FileName.Should().Be("other.xdd");
        (await File.ReadAllTextAsync(other, TestContext.Current.CancellationToken)).Should().Contain("fileName=\"other.xdd\"");
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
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
    public async Task A_link_whose_file_is_gone_stays_a_link_and_the_file_is_written_again()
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
        File.Delete(target);

        await _service.SaveAsync(opened, link, TestContext.Current.CancellationToken);

        new FileInfo(link).LinkTarget.Should().Be(target);
        (await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken)).Should().Equal(before);
    }

    [Fact]
    public async Task A_write_protected_file_is_not_replaced()
    {
        string path = Copy(RoundTripCorpus.All.First(f => f.Format.IsIni()).Name);
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = NewName;
        File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
        try
        {
            Func<Task> save = () => _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

            (await save.Should().ThrowAsync<DeviceDocumentException>()).Which.Error.Should().Be(DeviceDocumentError.Unwritable);
            (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
            Directory.GetFiles(_directory).Should().HaveCount(1, "neither a backup nor a temporary file is left");
        }
        finally
        {
            File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
        }
    }

    [Fact]
    public async Task Latin1_text_that_would_also_be_valid_utf8_is_kept_as_it_was_written()
    {
        // "Ã©" in ISO-8859-1 is the byte pair that UTF-8 reads as "é". Once it is the only
        // non-ASCII text in the file, detecting the encoding again would decide for UTF-8.
        string path = Path.Join(_directory, "latin1.eds");
        string ascii = Encoding.ASCII.GetString(File.ReadAllBytes(RoundTripCorpus.Get("crlf.eds").Path));
        string name = CanOpenFile.Eds.ReadString(ascii).ObjectDictionary.Objects[0x1000].ParameterName;
        int at = ascii.IndexOf("ParameterName=" + name, ascii.IndexOf("[1000]", StringComparison.Ordinal), StringComparison.Ordinal);
        string latin1 = ascii[..at] + "ParameterName=Gr\u00F6\u00DFe" + ascii[(at + "ParameterName=".Length + name.Length)..];
        await File.WriteAllBytesAsync(path, Encoding.Latin1.GetBytes(latin1), TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = "\u00C3\u00A9";

        DeviceDocument saved = await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        saved.SourceText.Should().Contain("ParameterName=\u00C3\u00A9");
        saved.SourceEncoding!.Name.Should().Be("Windows-1252", "which writes these characters as ISO-8859-1 does");
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(Encoding.Latin1.GetBytes(saved.SourceText!));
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
    public async Task A_new_xdd_is_written_with_crlf_and_utf8_without_a_mark_on_every_platform()
    {
        DeviceDocument created = _service.CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == "cia301"), new NewDeviceOptions("Vendor", "Device"));
        string path = Path.Join(_directory, "new.xdd");

        await _service.SaveAsync(created, path, TestContext.Current.CancellationToken);

        byte[] bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        bytes.Take(5).Should().Equal("<?xml"u8.ToArray(), "no byte-order mark");
        string text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        text.Should().StartWith("<?xml version=\"1.0\" encoding=\"utf-8\"", "the declaration names the encoding the bytes have");
        RoundTripCorpus.KindOf(text).Should().Be(CorpusLineEnding.Crlf);
        (await _service.OpenAsync(path, TestContext.Current.CancellationToken)).DeviceInfo.ProductName.Should().Be("Device");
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

    [Fact]
    public async Task A_new_file_is_only_made_where_there_is_none()
    {
        string path = Path.Join(_directory, "new.eds"), other = Path.Join(_directory, "other.eds");
        await File.WriteAllTextAsync(path, "old", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(path + ".bak", "older", TestContext.Current.CancellationToken);
        DeviceDocument created = _service.CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == "cia301"), new NewDeviceOptions("Vendor", "Device"));

        (await _service.SaveAsNewFileAsync(created, path, TestContext.Current.CancellationToken)).Should().BeNull();

        (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Should().Be("old");
        (await File.ReadAllTextAsync(path + ".bak", TestContext.Current.CancellationToken)).Should().Be("older");
        created.IsNew.Should().BeTrue();

        DeviceDocument saved = (await _service.SaveAsNewFileAsync(created, other, TestContext.Current.CancellationToken))!;

        saved.FilePath.Should().Be(other);
        saved.DeviceInfo.ProductName = "Changed";
        await _service.SaveAsync(saved, other, TestContext.Current.CancellationToken); // it knows what the file holds
        (await _service.OpenAsync(other, TestContext.Current.CancellationToken)).DeviceInfo.ProductName.Should().Be("Changed");
        Directory.GetFiles(_directory).Select(Path.GetFileName).Should().BeEquivalentTo("new.eds", "new.eds.bak", "other.eds", "other.eds.bak");
        await _service.Invoking(s => s.SaveAsNewFileAsync(saved, path, TestContext.Current.CancellationToken)).Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task A_new_file_that_cannot_be_written_is_an_error_and_not_one_that_exists()
    {
        DeviceDocument created = _service.CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == "cia301"), new NewDeviceOptions("Vendor", "Device"));

        (await _service.Invoking(s => s.SaveAsNewFileAsync(created, Path.Join(_directory, "missing", "new.eds"), TestContext.Current.CancellationToken))
            .Should().ThrowAsync<DeviceDocumentException>()).Which.Error.Should().Be(DeviceDocumentError.Unwritable);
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

    private static string Decode(CorpusFile corpus, byte[] bytes)
        => corpus.TextEncoding.GetString(bytes, corpus.Bom.Length, bytes.Length - corpus.Bom.Length);

    // The new content of every line that differs; no line may appear, disappear or change its terminator.
    private static List<string> ChangedLines(string before, string after)
    {
        List<string> beforeLines = SplitKeepingTerminators(before);
        List<string> afterLines = SplitKeepingTerminators(after);
        afterLines.Should().HaveCount(beforeLines.Count);
        var changed = beforeLines.Zip(afterLines).Where(p => p.First != p.Second).ToList();
        changed.Should().OnlyContain(p => LineTerminator(p.First) == LineTerminator(p.Second), "each line keeps its own terminator");
        return [.. changed.Select(p => p.Second.TrimEnd('\r', '\n'))];
    }

    // The line of object 0x1000's name, and of FileName, as the file spells its key.
    private static string ParameterNameLine(string before)
    {
        int section = before.IndexOf("[1000]", StringComparison.OrdinalIgnoreCase);
        return LineWithValue(before[section..], "ParameterName", NewName);
    }

    private static string FileNameLine(string before, string fileName) => LineWithValue(before, "FileName", fileName);

    private static string LineWithValue(string text, string key, string value)
    {
        string line = SplitKeepingTerminators(text)
            .Select(l => l.TrimEnd('\r', '\n'))
            .First(l => l.TrimStart().StartsWith(key, StringComparison.OrdinalIgnoreCase));
        int at = line.IndexOf('=', StringComparison.Ordinal) + 1;
        while (at < line.Length && line[at] == ' ')
        {
            at++;
        }

        return line[..at] + value;
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    // ISO-2022-JP can switch to ASCII where it is on already: other bytes, the same text.
    [Fact]
    public async Task Bytes_that_another_program_wrote_for_the_same_text_stay_and_are_what_is_hashed()
    {
        string text = (await File.ReadAllTextAsync(TestFiles.PathOf("convert-device.xdd"), TestContext.Current.CancellationToken))
            .Replace("utf-8", "iso-2022-jp", StringComparison.OrdinalIgnoreCase).Replace("?>", "?>\n<!--^-->", StringComparison.Ordinal);
        byte[] plain = Encoding.ASCII.GetBytes(text);
        int at = Array.IndexOf(plain, (byte)'^');
        byte[] before = [.. plain[..at], 0x1B, 0x28, 0x42, 0x41, .. plain[(at + 1)..]];
        string path = Path.Join(_directory, "jp.xdd");
        await File.WriteAllBytesAsync(path, before, TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        string hash = Convert.ToHexStringLower(SHA256.HashData(before));
        Hash(opened).Should().Be(hash);

        DeviceDocument saved = await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
        Hash(saved).Should().Be(hash);

        // Another file gets the text, and its own hash.
        string other = Path.Join(_directory, "other.xdd");
        Hash(await _service.SaveAsync(saved, other, TestContext.Current.CancellationToken))
            .Should().Be(Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(other, TestContext.Current.CancellationToken))));

        static string? Hash(DeviceDocument document)
        {
            var review = new DeviceReview(document, ValidationReport.Create(document, null, [], "1", DateTimeOffset.UnixEpoch), false, null);
            using JsonDocument json = JsonDocument.Parse(review.Render(ReviewExport.Archive, ReportFormat.Json));
            return json.RootElement.GetProperty("sha256").GetString();
        }
    }
}

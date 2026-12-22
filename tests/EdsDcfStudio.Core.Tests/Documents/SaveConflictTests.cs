using System.Text;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Templates;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>Saving to a file that somebody else has changed since the document was read or saved.</summary>
public sealed class SaveConflictTests : IDisposable
{
    private const string NewName = "Renamed device type";

    private static readonly byte[] OlderBackup = Encoding.ASCII.GetBytes("an older backup");

    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    private readonly DeviceDocumentService _service = new();

    public SaveConflictTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    public static TheoryData<string> Names() => [.. RoundTripCorpus.All.Select(f => f.Name)];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Copy(string name)
    {
        string path = Path.Join(_directory, name);
        File.Copy(RoundTripCorpus.Get(name).Path, path);
        return path;
    }

    // What another editor does: a line more at the end, in place.
    private static async Task<byte[]> ChangeOutsideAsync(string path)
    {
        byte[] changed = [.. await File.ReadAllBytesAsync(path, Token), .. "\r\n"u8];
        await File.WriteAllBytesAsync(path, changed, Token);
        return changed;
    }

    private async Task AssertRefusedAsync(DeviceDocument document, string saveTo, string file, byte[] onDisk)
    {
        string[] files = Directory.GetFiles(_directory);
        string date = document.FileInfo.ModificationDate;
        string time = document.FileInfo.ModificationTime;

        Func<Task> save = () => _service.SaveAsync(document, saveTo, Token);

        (await save.Should().ThrowAsync<DeviceDocumentException>()).Which.Error.Should().Be(DeviceDocumentError.ChangedOnDisk);
        (await File.ReadAllBytesAsync(file, Token)).Should().Equal(onDisk, "the other change stays in the file");
        Directory.GetFiles(_directory).Should().BeEquivalentTo(files, "neither a backup nor a temporary file is left");
        document.FileInfo.ModificationDate.Should().Be(date);
        document.FileInfo.ModificationTime.Should().Be(time);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task A_file_changed_since_it_was_opened_is_not_overwritten(string name)
    {
        string path = Copy(name);
        await File.WriteAllBytesAsync(path + ".bak", OlderBackup, Token);
        DeviceDocument opened = await _service.OpenAsync(path, Token);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = NewName;
        byte[] changed = await ChangeOutsideAsync(path);

        await AssertRefusedAsync(opened, path, path, changed);

        (await File.ReadAllBytesAsync(path + ".bak", Token)).Should().Equal(OlderBackup);
        opened.ObjectDictionary.Objects[0x1000].ParameterName.Should().Be(NewName, "the unsaved change stays in the document");
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task An_unchanged_document_does_not_take_the_other_change_back(string name)
    {
        string path = Copy(name);
        DeviceDocument opened = await _service.OpenAsync(path, Token);
        byte[] changed = await ChangeOutsideAsync(path);

        await AssertRefusedAsync(opened, path, path, changed);
    }

    [Fact]
    public async Task A_change_of_the_same_length_with_the_old_time_stamp_is_noticed()
    {
        string path = Copy("lf.eds");
        DateTime written = File.GetLastWriteTimeUtc(path);
        DeviceDocument opened = await _service.OpenAsync(path, Token);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = NewName;
        byte[] changed = await File.ReadAllBytesAsync(path, Token);
        changed[^2] ^= 1;
        await File.WriteAllBytesAsync(path, changed, Token);
        File.SetLastWriteTimeUtc(path, written);

        await AssertRefusedAsync(opened, path, path, changed);
    }

    [Fact]
    public async Task A_file_changed_since_the_last_save_is_not_overwritten()
    {
        string path = Copy("crlf.eds");
        DeviceDocument opened = await _service.OpenAsync(path, Token);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = "First";
        DeviceDocument saved = await _service.SaveAsync(opened, path, Token);
        byte[] backup = await File.ReadAllBytesAsync(path + ".bak", Token);
        saved.ObjectDictionary.Objects[0x1000].ParameterName = NewName;
        byte[] changed = await ChangeOutsideAsync(path);

        await AssertRefusedAsync(saved, path, path, changed);

        (await File.ReadAllBytesAsync(path + ".bak", Token)).Should().Equal(backup);
    }

    [Theory]
    [InlineData("created.eds")]
    [InlineData("created.xdd")]
    public async Task A_new_document_is_protected_from_its_first_save_on(string name)
    {
        string path = Path.Join(_directory, name);
        DeviceDocument created = _service.CreateFromTemplate(DeviceTemplates.All[0], new NewDeviceOptions("Vendor", "Product"));
        DeviceDocument saved = await _service.SaveAsync(created, path, Token);
        saved.ObjectDictionary.Objects[0x1000].ParameterName = NewName;
        byte[] changed = await ChangeOutsideAsync(path);

        await AssertRefusedAsync(saved, path, path, changed);
    }

    [Fact]
    public async Task The_own_file_named_through_a_link_is_protected_as_well()
    {
        string path = Copy("lf.eds");
        string link = Path.Join(Directory.CreateDirectory(Path.Join(_directory, "links")).FullName, "link.eds");
        try
        {
            File.CreateSymbolicLink(link, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("This account cannot create symbolic links: " + ex.Message);
        }

        DeviceDocument opened = await _service.OpenAsync(path, Token);
        byte[] changed = await ChangeOutsideAsync(path);

        await AssertRefusedAsync(opened, link, path, changed);
    }

    [Fact]
    public async Task After_a_refusal_the_document_can_be_saved_under_another_name()
    {
        string path = Copy("lf.eds");
        DeviceDocument opened = await _service.OpenAsync(path, Token);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = NewName;
        byte[] changed = await ChangeOutsideAsync(path);
        await AssertRefusedAsync(opened, path, path, changed);
        string other = Path.Join(_directory, "other.eds");

        await _service.SaveAsync(opened, other, Token);

        (await _service.OpenAsync(other, Token)).ObjectDictionary.Objects[0x1000].ParameterName.Should().Be(NewName);
        (await File.ReadAllBytesAsync(path, Token)).Should().Equal(changed);
    }

    [Fact]
    public async Task A_file_rewritten_with_the_same_bytes_is_no_conflict()
    {
        string path = Copy("lf.eds");
        DeviceDocument opened = await _service.OpenAsync(path, Token);
        opened.ObjectDictionary.Objects[0x1000].ParameterName = NewName;
        await File.WriteAllBytesAsync(path, await File.ReadAllBytesAsync(path, Token), Token);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(1));

        await _service.SaveAsync(opened, path, Token);

        (await File.ReadAllTextAsync(path, Token)).Should().Contain(NewName);
    }

    [Fact]
    public async Task A_file_that_was_deleted_is_written_again()
    {
        string path = Copy("lf.eds");
        DeviceDocument opened = await _service.OpenAsync(path, Token);
        File.Delete(path);

        await _service.SaveAsync(opened, path, Token);

        File.Exists(path).Should().BeTrue();
    }
}

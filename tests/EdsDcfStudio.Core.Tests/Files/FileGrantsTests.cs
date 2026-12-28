using System.Text;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Files;

namespace EdsDcfStudio.Core.Tests.Files;

/// <summary>What a sandboxed application keeps of the files it was given, and how it replaces them.</summary>
[Collection(SandboxCollection.Name)]
public sealed class FileGrantsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;
    private readonly FakeScope _scope = new();

    private string Own => Path.Join(_folder, "own");

    public void Dispose()
    {
        FileGrants.Current = null;
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void A_file_is_opened_again_by_a_later_run_and_only_once()
    {
        string file = Path.Join(_folder, "a.eds");
        var first = new FileGrants(Own, _scope);
        first.Remember(file);
        first.Reopen(file);
        _scope.Opened.Should().BeEmpty("this run has the access already");

        var second = new FileGrants(Own, _scope);
        second.Reopen(file);
        second.Reopen(file);
        second.Reopen(Path.Join(_folder, "b.eds"));

        _scope.Opened.Should().Equal(file);
    }

    [Fact]
    public void A_folder_opens_the_files_below_it_and_no_others()
    {
        string folder = Path.Join(_folder, "project");
        new FileGrants(Own, _scope).Remember(folder + Path.DirectorySeparatorChar);

        var later = new FileGrants(Own, _scope);
        later.Reopen(folder + "-2" + Path.DirectorySeparatorChar + "a.eds");
        _scope.Opened.Should().BeEmpty();

        later.Reopen(Path.Join(folder, "nodes", "a.dcf"));
        _scope.Opened.Should().Equal(folder);
    }

    [Fact]
    public void A_grant_that_does_not_open_is_tried_again()
    {
        string file = Path.Join(_folder, "a.eds");
        new FileGrants(Own, _scope).Remember(file);
        var later = new FileGrants(Own, _scope);

        _scope.Opens = false;
        later.Reopen(file);
        _scope.Opens = true;
        later.Reopen(file);

        _scope.Opened.Should().Equal(file, file);
    }

    [Fact]
    public void Nothing_is_kept_of_a_file_the_system_gives_no_token_for()
    {
        _scope.GivesBookmarks = false;
        new FileGrants(Own, _scope).Remember(Path.Join(_folder, "a.eds"));

        Directory.Exists(Own).Should().BeFalse();
    }

    [Fact]
    public void The_file_not_used_for_the_longest_time_leaves_the_full_list()
    {
        var grants = new FileGrants(Own, _scope);
        for (int i = 0; i <= FileGrants.Capacity; i++)
        {
            grants.Remember(Path.Join(_folder, $"{i}.eds"));
            grants.Remember(Path.Join(_folder, "0.eds"));
        }

        var later = new FileGrants(Own, _scope);
        later.Reopen(Path.Join(_folder, "1.eds"));
        _scope.Opened.Should().BeEmpty();
        later.Reopen(Path.Join(_folder, "0.eds"));
        later.Reopen(Path.Join(_folder, "2.eds"));
        _scope.Opened.Should().HaveCount(2);
    }

    [Fact]
    public void A_folder_stays_in_the_full_list_while_its_files_are_used()
    {
        var grants = new FileGrants(Own, _scope);
        grants.Remember(_folder);
        for (int i = 0; i <= FileGrants.Capacity; i++)
        {
            grants.Remember(Path.Join(_folder, $"{i}.eds"));
        }

        new FileGrants(Own, _scope).Reopen(Path.Join(_folder, "0.eds"));

        _scope.Opened.Should().Equal(_folder);
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("null")]
    [InlineData("""[null, {"path": "/a.eds"}]""")]
    public void A_damaged_list_counts_as_empty(string content)
    {
        Directory.CreateDirectory(Own);
        File.WriteAllText(Path.Join(Own, "file-grants.json"), content);

        var grants = new FileGrants(Own, _scope);
        grants.Reopen("/a.eds");
        _scope.Opened.Should().BeEmpty();
    }

    [Fact]
    public void A_list_that_cannot_be_written_costs_nothing_but_the_next_run()
    {
        File.WriteAllText(Own, "a file where the folder should be");

        new FileGrants(Own, _scope).Invoking(g => g.Remember(Path.Join(_folder, "a.eds"))).Should().NotThrow();
    }

    [Fact]
    public void Files_of_the_same_name_have_backups_of_their_own()
    {
        var grants = new FileGrants(Own, _scope);
        string first = grants.BackupPathFor(Path.Join(_folder, "1", "a.eds")), second = grants.BackupPathFor(Path.Join(_folder, "2", "a.eds"));

        first.Should().NotBe(second).And.StartWith(Own).And.EndWith("a.eds.bak");
        grants.BackupPathFor(Path.Join(_folder, "1", "a.eds")).Should().Be(first);
        Directory.Exists(Path.GetDirectoryName(first)).Should().BeTrue();
    }

    [Fact]
    public async Task A_file_with_nothing_allowed_beside_it_is_replaced_from_the_folder_of_the_system()
    {
        string target = Path.Join(_folder, "a.eds"), own = Path.Join(_folder, "replacement");
        await File.WriteAllTextAsync(target, "old", TestContext.Current.CancellationToken);
        _scope.ReplacementFolder = own;
        FileGrants.Current = new FileGrants(Own, _scope);

        using (ReplacementFile replacement = await ReplacementFile.CreateAsync(target, WriteOutside(_folder)))
        {
            Path.GetDirectoryName(replacement.TemporaryPath).Should().Be(own);
            replacement.ReplaceWithBackup();
        }

        (await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken)).Should().Be("new");
        (await File.ReadAllTextAsync(FileGrants.Current.BackupPathFor(target), TestContext.Current.CancellationToken)).Should().Be("old");
        File.Exists(target + ".bak").Should().BeFalse();
        Directory.Exists(own).Should().BeFalse();
    }

    // Through the service, because the library reports a refused file with an exception of its own.
    [Theory]
    [InlineData("a.eds")]
    [InlineData("a.dcf")]
    [InlineData("a.xdd")]
    [InlineData("a.xdc")]
    public async Task A_new_document_is_written_to_the_folder_of_the_system_too(string name)
    {
        if (Environment.IsPrivilegedProcess || OperatingSystem.IsWindows())
        {
            Assert.Skip("Needs a folder that refuses new files.");
            return;
        }

        DeviceDescriptionFormats.TryFromPath(name, out DeviceDescriptionFormat format).Should().BeTrue();
        DeviceDocument document = format is DeviceDescriptionFormat.Eds or DeviceDescriptionFormat.Xdd
            ? DeviceDocument.ForNewDataSheet(name, new ElectronicDataSheet(), format)
            : DeviceDocument.ForNewConfiguration(name, new DeviceConfigurationFile(), format);
        string shared = Directory.CreateDirectory(Path.Join(_folder, "shared")).FullName;
        _scope.ReplacementFolder = Path.Join(_folder, "replacement");
        FileGrants.Current = new FileGrants(Own, _scope);

        string target = Path.Join(shared, name);
        await File.WriteAllTextAsync(target, "old", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(shared, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        bool wasWritten;
        try
        {
            // The rename at the end is refused as well: only the sandbox tells the file from its folder.
            Func<Task> save = () => new DeviceDocumentService().SaveAsync(document, target, TestContext.Current.CancellationToken);
            await save.Should().ThrowAsync<DeviceDocumentException>();
            wasWritten = File.Exists(FileGrants.Current.BackupPathFor(target));
        }
        finally
        {
            File.SetUnixFileMode(shared, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        // The new content was complete in the other folder, up to the backup right before the rename.
        wasWritten.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Without_another_folder_the_refusal_is_reported(bool sandboxed)
    {
        FileGrants.Current = sandboxed ? new FileGrants(Own, _scope) : null;

        Func<Task> create = () => ReplacementFile.CreateAsync(Path.Join(_folder, "a.eds"), WriteOutside(_folder));

        await create.Should().ThrowAsync<UnauthorizedAccessException>();
        Directory.GetFiles(_folder).Should().BeEmpty();
    }

    // What the sandbox does: it refuses every file in the folder that is not the target itself.
    private static Func<string, Task> WriteOutside(string refused)
        => path => Path.GetDirectoryName(path) == refused
            ? throw new UnauthorizedAccessException("Operation not permitted")
            : File.WriteAllTextAsync(path, "new");

    private sealed class FakeScope : ISecurityScope
    {
        public List<string> Opened { get; } = [];

        public bool Opens { get; set; } = true;

        public bool GivesBookmarks { get; set; } = true;

        public string? ReplacementFolder { get; set; }

        public byte[]? CreateBookmark(string path) => GivesBookmarks ? Encoding.UTF8.GetBytes(path) : null;

        public bool Open(byte[] bookmark)
        {
            Opened.Add(Encoding.UTF8.GetString(bookmark));
            return Opens;
        }

        public bool CanList(string folder) => false;

        public string? CreateReplacementFolder(string targetPath)
            => ReplacementFolder is null ? null : Directory.CreateDirectory(ReplacementFolder).FullName;
    }
}

/// <summary>Tests that set <see cref="FileGrants.Current"/>, which belongs to the whole process, run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SandboxCollection
{
    public const string Name = "Sandbox";
}

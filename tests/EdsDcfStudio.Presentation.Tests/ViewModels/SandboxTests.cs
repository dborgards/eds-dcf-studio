using System.Text;
using EdsDcfStudio.Core.Files;
using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>The application in a sandbox, where the user gives access to single files and to folders.</summary>
[Collection(SandboxCollection.Name)]
public sealed class SandboxTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;
    private readonly FolderScope _scope = new();
    private readonly string _node;

    public SandboxTests()
    {
        _node = Path.Join(_folder, "node.dcf");
        File.Copy(Harness.TestFile("sample-node.dcf"), _node);
        FileGrants.Current = NewRun();
    }

    public void Dispose()
    {
        FileGrants.Current = null;
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task Opening_a_file_keeps_the_access_and_says_that_its_folder_is_missing()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(_node);

        _scope.Kept.Should().Equal(_node);
        harness.Main.StatusText.Should().Contain("node.dcf").And.Contain(harness.Localizer["Action_AllowFolder"]);
    }

    [Fact]
    public async Task A_file_whose_folder_is_readable_opens_without_a_hint()
    {
        _scope.Lists = true;
        var harness = new Harness();
        await harness.Main.OpenFileAsync(_node);

        harness.Main.StatusText.Should().NotContain(harness.Localizer["Action_AllowFolder"]);
    }

    [Fact]
    public async Task The_session_opens_its_files_with_the_access_of_the_last_run()
    {
        FileGrants.Current!.Remember(_node);
        FileGrants.Current = NewRun();
        var harness = new Harness(stored: new AppSettings { Session = new SessionState { Documents = [new SessionDocument { FilePath = _node }] } });

        await harness.Main.RestoreSessionAsync();

        _scope.Opened.Should().Equal(_node);
        harness.Main.Documents.Should().ContainSingle();
        harness.Main.StatusText.Should().Contain("node.dcf").And.Contain(harness.Localizer["Action_AllowFolder"]);
    }

    [Fact]
    public async Task A_saved_file_is_kept_again_because_it_is_a_new_one()
    {
        string copy = Path.Join(_folder, "copy.dcf");
        var harness = new Harness(saveTo: copy);
        await harness.Main.OpenFileAsync(_node);
        await harness.Main.SaveAsCommand.ExecuteAsync(null);
        _scope.Kept.Should().Equal(_node, copy);

        harness.Document.NodeIdField.BeginEdit();
        harness.Document.NodeIdField.EditText = "7";
        harness.Document.NodeIdField.Commit().Should().BeTrue();
        await harness.Main.SaveCommand.ExecuteAsync(null);
        _scope.Kept.Should().Equal(_node, copy, copy);
    }

    [Fact]
    public async Task Allowing_the_folder_starts_at_the_document_and_checks_it_again()
    {
        var harness = new Harness(folder: _folder + Path.DirectorySeparatorChar);
        await harness.Main.OpenFileAsync(_node);
        harness.Document.DataSheetState.OffersFolder.Should().BeTrue();
        string sheet = harness.Document.DataSheetState.ChipText;

        // What the folder holds can be seen from now on.
        File.Copy(Harness.TestFile("sample-device.eds"), Path.Join(_folder, sheet));
        await harness.Main.AllowFolderCommand.ExecuteAsync(null);

        harness.FilePicker.FolderToAllowStart.Should().Be(_folder);
        _scope.Kept.Should().Equal(_node, _folder);
        harness.Document.DataSheetState.IsChecked.Should().BeTrue();
        harness.Document.DataSheetState.OffersFolder.Should().BeFalse();
        harness.Main.StatusText.Should().Be(harness.Localizer.Format("Status_FolderAllowed", Path.GetFileName(_folder)));
    }

    [Fact]
    public async Task Cancelling_the_dialog_allows_nothing()
    {
        await new Harness().Main.AllowFolderCommand.ExecuteAsync(null);

        _scope.Kept.Should().BeEmpty();
    }

    [Fact]
    public async Task A_validated_folder_is_allowed_with_it()
    {
        await new Harness(folder: _folder).Main.ValidateFolderCommand.ExecuteAsync(null);

        _scope.Kept.Should().Equal(_folder);
    }

    [Fact]
    public void Folders_are_asked_for_in_a_sandbox_only()
    {
        Offers().Should().BeTrue();
        FileGrants.Current = null;
        Offers().Should().BeFalse();

        static bool Offers()
        {
            var harness = new Harness();
            harness.Main.OpenPaletteCommand.Execute(null);
            harness.Main.Palette.Query = harness.Localizer["Action_AllowFolder"];
            return harness.Main.Palette.Results.Any(r => r.ToString().Contains(harness.Localizer["Action_AllowFolder"], StringComparison.Ordinal));
        }
    }

    private FileGrants NewRun() => new(Path.Join(_folder, "own"), _scope);

    private sealed class FolderScope : ISecurityScope
    {
        public List<string> Kept { get; } = [];

        public List<string> Opened { get; } = [];

        public bool Lists { get; set; }

        public byte[]? CreateBookmark(string path)
        {
            Kept.Add(path);
            return Encoding.UTF8.GetBytes(path);
        }

        public bool Open(byte[] bookmark)
        {
            Opened.Add(Encoding.UTF8.GetString(bookmark));
            return true;
        }

        public bool CanList(string folder) => Lists;

        public string? CreateReplacementFolder(string targetPath) => null;
    }
}

/// <summary>Tests that set <see cref="FileGrants.Current"/>, which belongs to the whole process, run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SandboxCollection
{
    public const string Name = "Sandbox";
}

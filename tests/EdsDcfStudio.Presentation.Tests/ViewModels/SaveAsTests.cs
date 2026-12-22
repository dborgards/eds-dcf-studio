using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>"Save as": when it is offered, what it does to the files and to the tab.</summary>
public sealed class SaveAsTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    private string Target(string fileName = "copy.eds") => Path.Join(_files.Directory, fileName);

    private async Task<(Harness Harness, string Path)> OpenCopyAsync(string testFile, string? saveTo)
    {
        string path = _files.Copy(testFile);
        var harness = new Harness(saveTo: saveTo);
        await harness.Main.OpenFileAsync(path);
        return (harness, path);
    }

    private static ObjectFieldViewModel Type(Harness harness, string text)
    {
        harness.Document.GoTo(0x1017, null).Should().BeTrue();
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = text;
        return field;
    }

    [Fact]
    public async Task A_changed_file_is_written_under_the_new_name_and_the_tab_belongs_to_it()
    {
        (Harness harness, string path) = await OpenCopyAsync("sample-device.eds", Target());
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        Type(harness, "500").Commit().Should().BeTrue();
        DocumentViewModel tab = harness.Document;

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedFileName.Should().Be("sample-device.eds");
        harness.FilePicker.SuggestedFormat.Should().Be(DeviceDescriptionFormat.Eds);
        (await File.ReadAllTextAsync(Target(), TestContext.Current.CancellationToken)).Should().Contain("DefaultValue=500");
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
        File.Exists(path + ".bak").Should().BeFalse();
        harness.Main.Documents.Should().Equal(tab);
        tab.Title.Should().Be("copy.eds");
        tab.Document.FilePath.Should().Be(Target());
        tab.IsModified.Should().BeFalse();
        harness.Main.CanSave.Should().BeFalse();
        harness.Main.WindowTitle.Should().StartWith("copy.eds");
        harness.Main.StatusText.Should().Be("Saved copy.eds");
        harness.Main.RecentFiles[0].FilePath.Should().Be(Target());
        harness.Store.Current.Session!.ActiveFile.Should().Be(Target());
        harness.Main.UndoCommand.CanExecute(null).Should().BeTrue();

        // The old path is no tab any more: opening it opens the file anew.
        await harness.Main.OpenFileAsync(path);
        harness.Main.Documents.Should().HaveCount(2);
    }

    [Fact]
    public async Task An_unchanged_file_can_be_saved_under_another_name_with_the_typed_text()
    {
        (Harness harness, _) = await OpenCopyAsync("sample-node.dcf", Target("copy.dcf"));
        harness.Main.CanSave.Should().BeFalse();
        harness.Main.SaveAsCommand.CanExecute(null).Should().BeTrue();
        harness.Document.GoTo(0x1017, null);
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.ValueField;
        field.BeginEdit();
        field.EditText = "0x1234";

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedFormat.Should().Be(DeviceDescriptionFormat.Dcf);
        (await File.ReadAllTextAsync(Target("copy.dcf"), TestContext.Current.CancellationToken)).Should().Contain("ParameterValue=0x1234");
    }

    [Fact]
    public async Task Choosing_the_own_file_is_a_plain_save()
    {
        string path = _files.Copy("sample-device.eds");
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        var harness = new Harness(saveTo: path);
        await harness.Main.OpenFileAsync(path);

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        File.Exists(path + ".bak").Should().BeFalse("nothing changed");

        Type(harness, "500");
        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Should().Contain("DefaultValue=500");
        (await File.ReadAllBytesAsync(path + ".bak", TestContext.Current.CancellationToken)).Should().Equal(before);
        harness.Confirmation.Asked.Should().BeEmpty();
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task Cancelling_the_dialog_changes_nothing()
    {
        (Harness harness, string path) = await OpenCopyAsync("sample-device.eds", saveTo: null);
        Type(harness, "500");

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        Directory.GetFiles(_files.Directory).Should().Equal([path]);
        harness.Document.Document.FilePath.Should().Be(path);
        harness.Document.IsModified.Should().BeTrue();
    }

    [Fact]
    public async Task Invalid_typed_text_stops_it_before_the_dialog()
    {
        (Harness harness, _) = await OpenCopyAsync("sample-device.eds", Target());
        ObjectFieldViewModel field = Type(harness, "not a number");

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        field.HasError.Should().BeTrue();
        harness.FilePicker.SuggestedFileName.Should().BeNull();
        File.Exists(Target()).Should().BeFalse();
    }

    [Fact]
    public async Task A_target_of_another_format_is_reported_and_the_tab_stays()
    {
        (Harness harness, string path) = await OpenCopyAsync("sample-device.eds", Target("copy.dcf"));

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        File.Exists(Target("copy.dcf")).Should().BeFalse();
        harness.Document.Document.FilePath.Should().Be(path);
        harness.Main.StatusText.Should().Be("Not saved: the file keeps its format, so the name must end in .eds.");
    }

    [Fact]
    public async Task It_is_offered_only_for_a_document_that_shows_and_can_be_written()
    {
        var harness = new Harness();
        harness.Main.SaveAsCommand.CanExecute(null).Should().BeFalse("there is no document");

        await harness.Main.OpenFileAsync(Harness.TestFile("roundtrip/lf.xdd"));
        harness.Main.SaveAsCommand.CanExecute(null).Should().BeFalse("XDD is read-only");
        await harness.Main.OpenFileAsync(Harness.TestFile("roundtrip/crlf.xdc"));
        harness.Main.SaveAsCommand.CanExecute(null).Should().BeFalse("XDC is read-only");

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        harness.Main.SaveAsCommand.CanExecute(null).Should().BeTrue();

        harness.Main.NewCommand.Execute(null);
        harness.Main.SaveAsCommand.CanExecute(null).Should().BeFalse("the New page covers the document");

        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        harness.Main.SaveAsCommand.CanExecute(null).Should().BeTrue("a new document");

        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);
        harness.Main.SaveAsCommand.CanExecute(null).Should().BeFalse("the documents are not in front");
    }

    [Fact]
    public async Task A_new_document_is_saved_as_it_is_by_Save()
    {
        var harness = new Harness(saveTo: Target("created.eds"));
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedFormat.Should().BeNull("EDS or XDD");
        File.Exists(Target("created.eds")).Should().BeTrue();
        harness.Document.IsNew.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Overwriting_a_file_that_is_open_with_changes_asks_first(bool agree)
    {
        string source = _files.Copy("sample-device.eds");
        string other = Target("other.eds");
        File.Copy(source, other);
        byte[] before = await File.ReadAllBytesAsync(other, TestContext.Current.CancellationToken);
        var harness = new Harness(saveTo: other);
        await harness.Main.OpenFileAsync(other);
        Type(harness, "7").Commit().Should().BeTrue();
        DocumentViewModel overwritten = harness.Document;
        await harness.Main.OpenFileAsync(source);
        DocumentViewModel saving = harness.Document;
        Type(harness, "500");
        harness.Confirmation.Answer = agree;

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        harness.Confirmation.Asked.Should().Equal("other.eds");
        if (agree)
        {
            harness.Main.Documents.Should().Equal(saving);
            saving.Title.Should().Be("other.eds");
            (await File.ReadAllTextAsync(other, TestContext.Current.CancellationToken)).Should().Contain("DefaultValue=500");
            (await File.ReadAllBytesAsync(other + ".bak", TestContext.Current.CancellationToken)).Should().Equal(before);
        }
        else
        {
            harness.Main.Documents.Should().Equal(overwritten, saving);
            (await File.ReadAllBytesAsync(other, TestContext.Current.CancellationToken)).Should().Equal(before);
            saving.Title.Should().Be("sample-device.eds");
        }
    }

    [Fact]
    public async Task A_save_that_is_still_writing_keeps_Save_As_from_starting()
    {
        string path = _files.Copy("sample-device.eds");
        var gate = new TaskCompletionSource();
        var documents = new ScriptedDocuments { BeforeSave = (_, _) => gate.Task };
        var harness = new Harness(saveTo: Target(), documents: documents);
        await harness.Main.OpenFileAsync(path);
        Type(harness, "500").Commit().Should().BeTrue();

        Task saving = harness.Main.SaveCommand.ExecuteAsync(null);
        await harness.Main.SaveAsCommand.ExecuteAsync(null);
        gate.SetResult();
        await saving;

        documents.Saves.Should().Be(1);
        File.Exists(Target()).Should().BeFalse();
        harness.Document.Document.FilePath.Should().Be(path);
        harness.Document.IsModified.Should().BeFalse();
    }
}

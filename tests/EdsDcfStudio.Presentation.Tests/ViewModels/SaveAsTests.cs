using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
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
    public async Task Choosing_the_own_file_does_not_overwrite_a_change_made_outside()
    {
        string path = _files.Copy("sample-device.eds");
        var harness = new Harness(saveTo: path);
        await harness.Main.OpenFileAsync(path);
        await File.AppendAllTextAsync(path, "; other editor\n", TestContext.Current.CancellationToken);

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Should().EndWith("; other editor\n");
        File.Exists(path + ".bak").Should().BeFalse();
        harness.Confirmation.Conflicts.Should().Equal("sample-device.eds");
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
        harness.Main.StatusText.Should().Be("Not saved: the name must end in .eds or, for a conversion, in .xdd.");
    }

    [Theory]
    [InlineData("convert-device.eds", "copy.xdd", "XDD")]
    [InlineData("convert-node.dcf", "copy.xdc", "XDC")]
    public async Task A_name_of_the_counterpart_format_saves_a_conversion_after_naming_its_losses(string file, string name, string format)
    {
        (Harness harness, string path) = await OpenCopyAsync(file, Target(name));
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        DocumentViewModel source = harness.Document;

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedCounterpart.Should().BeTrue();
        (string asked, string target, IReadOnlyList<string> differences) = harness.Confirmation.Conversions.Should().ContainSingle().Subject;
        (asked, target).Should().Be((file, format));
        differences.Should().Contain("Not carried over: [DeviceInfo] CompactPDO (0x5)");

        harness.Main.Documents.Should().HaveCount(2);
        DocumentViewModel saved = harness.Document;
        (saved.Title, saved.FormatName, saved.IsNew, saved.HasUnsavedChanges).Should().Be((name, format, false, false));
        saved.Conversion!.Entries.Should().HaveCount(differences.Count);
        harness.Main.StatusText.Should().Be($"Saved {name}");
        source.Document.FilePath.Should().Be(path);
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
        (await new DeviceDocumentService().OpenAsync(Target(name), TestContext.Current.CancellationToken))
            .ObjectDictionary.Objects.Keys.Should().BeEquivalentTo(source.Document.ObjectDictionary.Objects.Keys);
    }

    [Fact]
    public async Task A_conversion_that_is_refused_writes_nothing_and_opens_nothing()
    {
        (Harness harness, string path) = await OpenCopyAsync("convert-device.eds", Target("copy.xdd"));
        harness.Confirmation.Answer = false;

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        harness.Confirmation.Conversions.Should().ContainSingle();
        File.Exists(Target("copy.xdd")).Should().BeFalse();
        harness.Main.Documents.Should().ContainSingle().Which.Document.FilePath.Should().Be(path);
        harness.Main.SaveAsCommand.CanExecute(null).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_form_that_is_being_filled_in_stays_with_the_source(bool confirmed)
    {
        (Harness harness, _) = await OpenCopyAsync("convert-device.eds", Target("copy.xdd"));
        DocumentViewModel source = harness.Document;
        source.BeginAddObject();
        StructureFormViewModel form = source.StructureForm!;
        form.Name = "Half typed";
        harness.Confirmation.Answer = confirmed;

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        harness.Main.Documents.Should().HaveCount(confirmed ? 2 : 1);
        source.StructureForm.Should().BeSameAs(form);
        form.Name.Should().Be("Half typed");
    }

    [Fact]
    public async Task A_conversion_without_losses_does_not_ask()
    {
        (Harness harness, _) = await OpenCopyAsync("roundtrip/crlf.xdd", Target("copy.eds"));

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        harness.Confirmation.Conversions.Should().BeEmpty();
        harness.Main.StatusText.Should().Be("Saved copy.eds");
        harness.Document.Conversion!.HasEntries.Should().BeFalse();
    }

    [Fact]
    public async Task A_conversion_takes_changes_along_and_leaves_them_in_the_source()
    {
        (Harness harness, _) = await OpenCopyAsync("sample-device.eds", Target("copy.xdd"));
        Type(harness, "500").Commit().Should().BeTrue();
        DocumentViewModel source = harness.Document;

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        harness.Document.Document.ObjectDictionary.Objects[0x1017].DefaultValue.Should().Be("500");
        source.IsModified.Should().BeTrue("its own file does not have the change");
    }

    [Fact]
    public async Task A_conversion_does_not_overwrite_a_file_that_is_open_with_changes()
    {
        (Harness harness, string path) = await OpenCopyAsync("sample-device.eds", Target("copy.xdd"));
        await harness.Main.SaveAsCommand.ExecuteAsync(null);
        byte[] written = await File.ReadAllBytesAsync(Target("copy.xdd"), TestContext.Current.CancellationToken);
        Type(harness, "500").Commit().Should().BeTrue();
        await harness.Main.OpenFileAsync(path);
        harness.Confirmation.Conversions.Clear();

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        harness.Main.StatusText.Should().StartWith("Not saved: copy.xdd is open with changes");
        harness.Confirmation.Conversions.Should().BeEmpty();
        harness.Main.Documents.Should().HaveCount(2);
        (await File.ReadAllBytesAsync(Target("copy.xdd"), TestContext.Current.CancellationToken)).Should().Equal(written);
    }

    [Fact]
    public async Task It_is_offered_only_for_a_document_that_shows_and_can_be_written()
    {
        var harness = new Harness();
        harness.Main.SaveAsCommand.CanExecute(null).Should().BeFalse("there is no document");

        await harness.Main.OpenFileAsync(Harness.TestFile("roundtrip/lf.xdd"));
        harness.Main.SaveAsCommand.CanExecute(null).Should().BeTrue();
        await harness.Main.OpenFileAsync(Harness.TestFile("roundtrip/crlf.xdc"));
        harness.Main.SaveAsCommand.CanExecute(null).Should().BeTrue();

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

    // A is "sample-device.eds" in front, B is "other.eds", open in the tab before it.
    private async Task<(Harness Harness, DocumentViewModel A, DocumentViewModel B, string Other)> OpenTwoAsync(
        ScriptedDocuments? documents = null, string? saveTo = null, bool openOther = true)
    {
        string source = _files.Copy("sample-device.eds");
        string other = Target("other.eds");
        File.Copy(source, other);
        var harness = new Harness(saveTo: saveTo ?? other, documents: documents);
        DocumentViewModel? second = null;
        if (openOther)
        {
            await harness.Main.OpenFileAsync(other);
            second = harness.Document;
        }

        await harness.Main.OpenFileAsync(source);
        return (harness, harness.Document, second!, other);
    }

    private static (ScriptedDocuments Documents, TaskCompletionSource Gate) Gated()
    {
        var gate = new TaskCompletionSource();
        return (new ScriptedDocuments { BeforeSave = (_, _) => gate.Task }, gate);
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("typed")]
    [InlineData("invalid")]
    [InlineData("form")]
    public async Task It_does_not_overwrite_a_file_that_is_open_with_changes(string what)
    {
        (Harness harness, DocumentViewModel a, DocumentViewModel b, string other) = await OpenTwoAsync();
        byte[] before = await File.ReadAllBytesAsync(other, TestContext.Current.CancellationToken);
        harness.Main.SelectedTab = b;
        ObjectFieldViewModel? field = null;
        if (what == "form")
        {
            b.BeginAddObject();
            b.StructureForm!.Name = "half typed";
        }
        else
        {
            field = Type(harness, what == "invalid" ? "not a number" : "7");
            if (what == "changed")
            {
                field.Commit().Should().BeTrue();
            }
        }

        harness.Main.SelectedTab = a;
        Type(harness, "500");

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        harness.Main.StatusText.Should().Be("Not saved: other.eds is open with changes that are not saved. Save or close it first, or choose another name.");
        harness.Confirmation.Asked.Should().BeEmpty();
        harness.Main.Documents.Should().Equal(b, a);
        (await File.ReadAllBytesAsync(other, TestContext.Current.CancellationToken)).Should().Equal(before);
        a.Title.Should().Be("sample-device.eds");
        a.IsModified.Should().BeTrue();
        if (field is not null && what != "changed")
        {
            field.EditText.Should().Be(what == "invalid" ? "not a number" : "7");
        }
    }

    [Fact]
    public async Task An_open_that_read_the_file_before_a_save_replaced_it_reads_it_again()
    {
        var read = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var documents = new ScriptedDocuments();
        (Harness harness, DocumentViewModel a, _, string other) = await OpenTwoAsync(documents, openOther: false);
        documents.AfterRead = path => string.Equals(path, other, StringComparison.Ordinal) && read.TrySetResult()
            ? release.Task : Task.CompletedTask;

        // Hold the first read of the old contents until the replacement tab has closed.
        Task<bool> opening = harness.Main.OpenFileAsync(other);
        await Task.WhenAny(read.Task, opening).WaitAsync(TestContext.Current.CancellationToken);
        opening.IsCompleted.Should().BeFalse("the first read must be suspended before the save");
        Type(harness, "500");
        await harness.Main.SaveAsCommand.ExecuteAsync(null);
        harness.Main.SelectedTab = a;
        await harness.Main.CloseDocumentCommand.ExecuteAsync(a);

        release.SetResult();
        (await opening).Should().BeTrue();

        harness.Document.Document.FilePath.Should().Be(other);
        harness.Document.Document.ObjectDictionary.Objects[0x1017].DefaultValue.Should().Be("500");
    }

    [Fact]
    public async Task A_clean_tab_of_the_overwritten_file_gives_way()
    {
        (Harness harness, DocumentViewModel a, _, string other) = await OpenTwoAsync();
        Type(harness, "500");

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        harness.Confirmation.Asked.Should().BeEmpty();
        harness.Main.Documents.Should().Equal(a);
        a.Document.FilePath.Should().Be(other);
        (await File.ReadAllTextAsync(other, TestContext.Current.CancellationToken)).Should().Contain("DefaultValue=500");
    }

    [Fact]
    public async Task The_tab_of_the_target_cannot_be_changed_while_the_file_is_written()
    {
        (ScriptedDocuments documents, TaskCompletionSource gate) = Gated();
        (Harness harness, DocumentViewModel a, DocumentViewModel b, string other) = await OpenTwoAsync(documents);

        Task saving = harness.Main.SaveAsCommand.ExecuteAsync(null);
        harness.Main.SelectedTab = b;
        ObjectFieldViewModel field = Type(harness, "321");
        field.Commit();

        field.IsEditing.Should().BeFalse();
        field.CanEdit.Should().BeFalse();
        b.IsModified.Should().BeFalse();
        b.CanAddObject.Should().BeFalse();
        harness.Main.AddObjectCommand.CanExecute(null).Should().BeFalse();
        harness.Main.RemoveEntryCommand.CanExecute(null).Should().BeFalse();
        b.ProductNameField.CanEdit.Should().BeFalse();

        gate.SetResult();
        await saving;

        harness.Main.Documents.Should().Equal(a);
        harness.Main.ActiveDocument.Should().BeSameAs(a);
        a.Document.FilePath.Should().Be(other);
    }

    [Fact]
    public async Task The_tab_of_the_target_is_editable_again_when_the_save_fails()
    {
        var gate = new TaskCompletionSource();
        var documents = new ScriptedDocuments
        {
            BeforeSave = async (_, _) =>
            {
                await gate.Task;
                throw new DeviceDocumentException(DeviceDocumentError.Unwritable, "The disk is full.");
            },
        };
        (Harness harness, DocumentViewModel a, DocumentViewModel b, _) = await OpenTwoAsync(documents);
        Type(harness, "500").Commit();

        Task saving = harness.Main.SaveAsCommand.ExecuteAsync(null);
        harness.Main.SelectedTab = b;
        gate.SetResult();
        await saving;

        harness.Main.Documents.Should().Equal(b, a);
        ObjectFieldViewModel field = Type(harness, "321");
        field.Commit().Should().BeTrue();
        b.IsModified.Should().BeTrue();
        harness.Main.UndoCommand.CanExecute(null).Should().BeTrue();
        harness.Main.AddObjectCommand.CanExecute(null).Should().BeTrue();
        a.IsModified.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_target_that_is_opened_while_the_file_is_written_gets_no_second_tab(bool fails)
    {
        var gate = new TaskCompletionSource();
        var documents = new ScriptedDocuments
        {
            BeforeSave = async (_, _) =>
            {
                await gate.Task;
                if (fails)
                {
                    throw new DeviceDocumentException(DeviceDocumentError.Unwritable, "The disk is full.");
                }
            },
        };
        (Harness harness, DocumentViewModel a, _, string other) = await OpenTwoAsync(documents, openOther: false);
        Type(harness, "500").Commit();

        Task saving = harness.Main.SaveAsCommand.ExecuteAsync(null);
        Task<bool> opening = harness.Main.OpenFileAsync(other);
        // Long enough for a load of this small file, which must not happen: nobody could tell what it read.
        await Task.WhenAny(opening, Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken));
        opening.IsCompleted.Should().BeFalse("the file is not read while it is written");
        harness.Main.Documents.Should().Equal(a);
        gate.SetResult();
        await saving;
        (await opening).Should().BeTrue();

        if (fails)
        {
            harness.Main.Documents.Should().HaveCount(2);
            harness.Document.Title.Should().Be("other.eds");
        }
        else
        {
            harness.Main.Documents.Should().Equal(a);
            a.Document.FilePath.Should().Be(other);
        }
    }

    [Fact]
    public async Task A_link_to_an_open_file_is_that_file()
    {
        string link = Target("link.eds");
        (Harness harness, DocumentViewModel a, DocumentViewModel b, string other) = await OpenTwoAsync(saveTo: link);
        try
        {
            File.CreateSymbolicLink(link, other);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("This account cannot create symbolic links: " + ex.Message);
        }

        byte[] before = await File.ReadAllBytesAsync(other, TestContext.Current.CancellationToken);
        harness.Main.SelectedTab = b;
        Type(harness, "7").Commit();
        harness.Main.SelectedTab = a;

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        (await File.ReadAllBytesAsync(other, TestContext.Current.CancellationToken)).Should().Equal(before);
        harness.Main.Documents.Should().Equal(b, a);

        b.Undo();
        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        harness.Main.Documents.Should().Equal(a);

        // And opening the file under its own name finds the tab that now holds the link.
        await harness.Main.OpenFileAsync(other);
        harness.Main.Documents.Should().Equal(a);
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

    // A new device whose first save has written the file and not returned yet.
    private async Task<(Harness Harness, ScriptedDocuments Documents, Task Saving, TaskCompletionSource Release)> FirstSaveAsync(string fileName, bool fails = false)
    {
        var written = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var documents = new ScriptedDocuments
        {
            AfterSave = async () =>
            {
                written.SetResult();
                await release.Task;
                if (fails)
                {
                    throw new DeviceDocumentException(DeviceDocumentError.Unwritable, "The disk is full.");
                }
            },
        };
        var harness = new Harness(saveTo: Target(fileName), documents: documents);
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);

        Task saving = harness.Main.SaveCommand.ExecuteAsync(null);
        await written.Task;
        return (harness, documents, saving, release);
    }

    private static void Rename(Harness harness, string name)
    {
        DeviceFieldViewModel field = harness.Document.ProductNameField;
        field.BeginEdit();
        field.EditText = name;
        field.Commit().Should().BeTrue();
    }

    [Theory]
    [InlineData("device.xdd")]
    [InlineData("device.eds")]
    public async Task A_change_made_during_the_first_save_is_not_stranded(string fileName)
    {
        (Harness harness, ScriptedDocuments documents, Task saving, TaskCompletionSource release) = await FirstSaveAsync(fileName);
        Rename(harness, "Renamed meanwhile");

        release.SetResult();
        await saving;

        DocumentViewModel document = harness.Document;
        document.HasUnsavedChanges.Should().BeTrue();
        document.IsModified.Should().BeTrue();
        harness.Main.CanSave.Should().BeTrue();
        harness.Main.SaveAsCommand.CanExecute(null).Should().BeTrue();
        harness.Main.UndoCommand.CanExecute(null).Should().BeTrue();

        documents.AfterSave = null;
        await harness.Main.SaveCommand.ExecuteAsync(null);

        (await File.ReadAllTextAsync(Target(fileName), TestContext.Current.CancellationToken)).Should().Contain("Renamed meanwhile");
        document.HasUnsavedChanges.Should().BeFalse();
        document.History.IsEditable.Should().BeTrue();
    }

    [Fact]
    public async Task Text_typed_during_the_first_save_as_XDD_stays_in_its_box()
    {
        (Harness harness, _, Task saving, TaskCompletionSource release) = await FirstSaveAsync("device.xdd");
        DeviceFieldViewModel field = harness.Document.ProductNameField;
        field.BeginEdit();
        field.EditText = "still typing";

        release.SetResult();
        await saving;

        field.IsEditing.Should().BeTrue();
        field.EditText.Should().Be("still typing");
        harness.Document.History.IsEditable.Should().BeTrue();
        harness.Main.StatusText.Should().Be("Saved device.xdd");
    }

    [Fact]
    public async Task A_first_save_that_fails_after_a_change_leaves_the_new_document_editable()
    {
        (Harness harness, _, Task saving, TaskCompletionSource release) = await FirstSaveAsync("device.xdd", fails: true);
        Rename(harness, "Renamed meanwhile");

        release.SetResult();
        await saving;

        harness.Document.IsNew.Should().BeTrue();
        harness.Document.History.IsEditable.Should().BeTrue();
        harness.Main.CanSave.Should().BeTrue();
        harness.Main.UndoCommand.CanExecute(null).Should().BeTrue();
        Rename(harness, "And again");
    }

    private Harness NewDevice(string fileName)
    {
        var harness = new Harness(saveTo: Target(fileName));
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        return harness;
    }

    [Fact]
    public async Task A_new_EDS_with_nothing_to_lose_becomes_the_XDD_without_a_question()
    {
        Harness harness = NewDevice("device.xdd");
        DocumentViewModel draft = harness.Document;
        draft.Document.FileInfo.Description = string.Empty;

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Confirmation.Conversions.Should().BeEmpty();
        harness.Main.Documents.Should().ContainSingle().Which.Should().BeSameAs(draft);
        (draft.Title, draft.FormatName, draft.HasUnsavedChanges).Should().Be(("device.xdd", "XDD", false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_a_new_EDS_loses_as_XDD_is_named_before_anything_is_written_and_the_draft_stays(bool confirmed)
    {
        Harness harness = NewDevice("device.xdd");
        DocumentViewModel draft = harness.Document;
        harness.Confirmation.Answer = confirmed;

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Confirmation.Conversions.Should().ContainSingle().Which.Differences.Should()
            .Equal("Not carried over: [FileInfo] Description (Generic CANopen device (CiA 301))");
        File.Exists(Target("device.xdd")).Should().Be(confirmed);
        harness.Main.Documents.Should().HaveCount(confirmed ? 2 : 1).And.Contain(draft);
        (draft.FormatName, draft.IsNew, draft.Document.FileInfo.Description).Should().Be(("EDS", true, "Generic CANopen device (CiA 301)"));
        if (!confirmed)
        {
            return;
        }

        // The tab says what the file says: what is exported now is what is exported after opening it again.
        DocumentViewModel saved = harness.Document;
        (saved.Title, saved.FormatName, saved.HasUnsavedChanges).Should().Be(("device.xdd", "XDD", false));
        DeviceDocument reopened = await new DeviceDocumentService().OpenAsync(Target("device.xdd"), TestContext.Current.CancellationToken);
        Archive(saved.Document).Should().Be(Archive(reopened));

        static string Archive(DeviceDocument document)
            => new DeviceReview(document, ValidationReport.Create(document, null, [], "1", DateTimeOffset.UnixEpoch), false, null).Render(ReviewExport.Archive, ReportFormat.Json);
    }
}

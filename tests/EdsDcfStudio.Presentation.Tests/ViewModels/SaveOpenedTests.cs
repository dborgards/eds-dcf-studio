using System.Text;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Save for an opened EDS or DCF: when it is offered, what it does and how it fails.</summary>
public sealed class SaveOpenedTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    private async Task<(Harness Harness, string Path)> OpenCopyAsync(string testFile, IDeviceDocumentService? documents = null)
    {
        string path = _files.Copy(testFile);
        var harness = new Harness(documents: documents);
        await harness.Main.OpenFileAsync(path);
        return (harness, path);
    }

    private static void Edit(Harness harness, ushort index, ObjectField field, string text)
    {
        harness.Document.GoTo(index, null).Should().BeTrue();
        ObjectEntryViewModel entry = harness.Document.SelectedEntry!;
        ObjectFieldViewModel model = field switch
        {
            ObjectField.Name => entry.NameField,
            ObjectField.DefaultValue => entry.DefaultValueField,
            ObjectField.LowLimit => entry.LowLimitField,
            ObjectField.HighLimit => entry.HighLimitField,
            _ => entry.ValueField,
        };
        model.BeginEdit();
        model.EditText = text;
        model.Commit().Should().BeTrue();
    }

    [Fact]
    public async Task Save_is_offered_for_an_opened_file_only_after_it_was_changed()
    {
        (Harness harness, _) = await OpenCopyAsync("sample-device.eds");
        harness.Main.CanSave.Should().BeFalse();
        harness.Main.SaveCommand.CanExecute(null).Should().BeFalse();

        Edit(harness, 0x1017, ObjectField.DefaultValue, "5");

        harness.Main.CanSave.Should().BeTrue();
        harness.Main.SaveCommand.CanExecute(null).Should().BeTrue();

        harness.Document.Undo();

        harness.Main.CanSave.Should().BeFalse("undone back to what is on disk");
        harness.Main.SaveCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Save_follows_the_document_in_front_and_the_view()
    {
        (Harness harness, _) = await OpenCopyAsync("sample-device.eds");
        Edit(harness, 0x1017, ObjectField.DefaultValue, "5");
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));

        harness.Main.CanSave.Should().BeFalse("the document in front is unchanged");

        harness.Main.SelectedTab = harness.Main.Documents[0];
        harness.Main.CanSave.Should().BeTrue();

        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);
        harness.Main.CanSave.Should().BeFalse("the documents are not in front");
    }

    [Fact]
    public async Task Saving_writes_the_file_in_place_keeps_a_backup_and_clears_the_mark()
    {
        (Harness harness, string path) = await OpenCopyAsync("sample-device.eds");
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        harness.Document.ShowSource = true;
        Edit(harness, 0x1017, ObjectField.DefaultValue, "500");
        DeviceDocument opened = harness.Document.Document;

        await harness.Main.SaveCommand.ExecuteAsync(null);

        (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Should().Contain("DefaultValue=500");
        (await File.ReadAllBytesAsync(path + ".bak", TestContext.Current.CancellationToken)).Should().Equal(before);
        harness.Document.IsModified.Should().BeFalse();
        harness.Document.HasUnsavedChanges.Should().BeFalse();
        harness.Document.Document.Should().NotBeSameAs(opened, "the document that was returned replaces it");
        harness.Document.Document.SourceText.Should().Contain("DefaultValue=500");
        harness.Document.Source!.Lines.Select(l => l.Text).Should().Contain("DefaultValue=500", "the pane shows the new text");
        harness.Document.Source.IsBehindEdits.Should().BeFalse();
        harness.Main.StatusText.Should().Be("Saved " + Path.GetFileName(path));
        harness.Main.CanSave.Should().BeFalse();
        harness.Main.WindowTitle.Should().Be($"{Path.GetFileName(path)} – EdsDcf Studio");
        harness.Document.History.CanUndo.Should().BeTrue("undo goes on across a save");
    }

    [Fact]
    public async Task Undoing_past_the_saved_state_modifies_again_and_redoing_returns_to_it()
    {
        (Harness harness, _) = await OpenCopyAsync("sample-device.eds");
        Edit(harness, 0x1017, ObjectField.DefaultValue, "500");
        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Document.Undo();
        harness.Document.IsModified.Should().BeTrue();
        harness.Main.CanSave.Should().BeTrue();

        harness.Document.Redo();
        harness.Document.IsModified.Should().BeFalse();
        harness.Main.CanSave.Should().BeFalse();
    }

    [Fact]
    public async Task A_second_save_after_further_edits_updates_the_file_again()
    {
        (Harness harness, string path) = await OpenCopyAsync("sample-device.eds");
        Edit(harness, 0x1017, ObjectField.DefaultValue, "500");
        await harness.Main.SaveCommand.ExecuteAsync(null);
        Edit(harness, 0x1017, ObjectField.Name, "Heartbeat");

        await harness.Main.SaveCommand.ExecuteAsync(null);

        string text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        text.Should().Contain("DefaultValue=500").And.Contain("ParameterName=Heartbeat");
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task A_dcf_is_saved_with_its_configured_value()
    {
        (Harness harness, string path) = await OpenCopyAsync("sample-node.dcf");
        Edit(harness, 0x1017, ObjectField.Value, "$NODEID+0x100");

        await harness.Main.SaveCommand.ExecuteAsync(null);

        (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Should().Contain("ParameterValue=$NODEID+0x100");
    }

    [Fact]
    public async Task Editing_while_the_file_is_written_leaves_the_document_modified()
    {
        var documents = new ScriptedDocuments();
        (Harness harness, _) = await OpenCopyAsync("sample-device.eds", documents);
        Edit(harness, 0x1017, ObjectField.DefaultValue, "500");
        var gate = new TaskCompletionSource();
        documents.BeforeSave = (_, _) => gate.Task;

        Task saving = harness.Main.SaveCommand.ExecuteAsync(null);
        Edit(harness, 0x1017, ObjectField.Name, "Heartbeat");
        gate.SetResult();
        await saving;

        harness.Document.IsModified.Should().BeTrue("the second change is not in the file");
        harness.Main.CanSave.Should().BeTrue();
    }

    [Fact]
    public async Task A_failed_save_says_so_and_keeps_the_changes()
    {
        var documents = new ScriptedDocuments
        {
            BeforeSave = (_, _) => throw new DeviceDocumentException(DeviceDocumentError.Unwritable, "Access to the path is denied."),
        };
        (Harness harness, string path) = await OpenCopyAsync("sample-device.eds", documents);
        Edit(harness, 0x1017, ObjectField.DefaultValue, "500");

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Main.StatusText.Should().Be($"{Path.GetFileName(path)} could not be saved: Access to the path is denied.");
        harness.Document.IsModified.Should().BeTrue();
        harness.Main.CanSave.Should().BeTrue("the user can try again");
    }

    [Fact]
    public async Task A_character_the_file_cannot_hold_has_its_own_message_and_writes_nothing()
    {
        (Harness harness, string path) = await OpenCopyAsync("roundtrip/latin1.eds");
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        Edit(harness, 0x1017, ObjectField.Name, "Ventil 日本語");

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Main.StatusText.Should().StartWith($"{Path.GetFileName(path)} was not saved: it contains a character that the file’s character set cannot store.");
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
        File.Exists(path + ".bak").Should().BeFalse();
        harness.Document.IsModified.Should().BeTrue();

        harness.Localizer.SetLanguage("de");
        harness.Main.StatusText.Should().Contain("Zeichensatz");
    }

    [Fact]
    public async Task A_file_changed_outside_is_kept_and_so_are_the_changes_made_here()
    {
        (Harness harness, string path) = await OpenCopyAsync("sample-device.eds");
        Edit(harness, 0x1017, ObjectField.DefaultValue, "500");
        await File.AppendAllTextAsync(path, "; other editor\n", TestContext.Current.CancellationToken);
        byte[] changed = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);

        await harness.Main.SaveCommand.ExecuteAsync(null);

        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(changed);
        File.Exists(path + ".bak").Should().BeFalse();
        harness.Confirmation.Conflicts.Should().Equal("sample-device.eds");
        harness.Main.StatusText.Should().Be("sample-device.eds was not saved: the file was changed outside the application.");
        harness.Document.IsModified.Should().BeTrue();
        harness.Document.SelectedEntry!.DefaultValueField.Text.Should().Contain("500");
        harness.Main.CanSave.Should().BeTrue();
        harness.Main.UndoCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task After_a_conflict_the_changes_can_go_to_another_file()
    {
        string path = _files.Copy("sample-device.eds");
        string other = Path.Join(_files.Directory, "mine.eds");
        var harness = new Harness(saveTo: other);
        harness.Confirmation.SavesAsAfterConflict = true;
        await harness.Main.OpenFileAsync(path);
        Edit(harness, 0x1017, ObjectField.DefaultValue, "500");
        await File.AppendAllTextAsync(path, "; other editor\n", TestContext.Current.CancellationToken);

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedFileName.Should().Be("sample-device-2.eds", "the own name would meet the conflict again");
        (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Should().EndWith("; other editor\n").And.NotContain("DefaultValue=500");
        (await File.ReadAllTextAsync(other, TestContext.Current.CancellationToken)).Should().Contain("DefaultValue=500").And.NotContain("; other editor");
        harness.Document.Title.Should().Be("mine.eds");
        harness.Document.IsModified.Should().BeFalse();

        // Both versions can be open at once, the other one with its change.
        await harness.Main.OpenFileAsync(path);
        harness.Main.Documents.Should().HaveCount(2);
        harness.Document.Document.SourceText.Should().EndWith("; other editor\n");
    }

    [Fact]
    public async Task A_new_document_is_still_saved_to_a_place_the_user_chooses()
    {
        string target = Path.Join(_files.Directory, "created.eds");
        var harness = new Harness(saveTo: target);
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        harness.Main.CanSave.Should().BeTrue("a new document can always be saved");
        harness.Document.GoTo(0x1000, null);
        Edit(harness, 0x1000, ObjectField.Name, "Device type");

        await harness.Main.SaveCommand.ExecuteAsync(null);

        File.Exists(target).Should().BeTrue();
        File.ReadAllText(target).Should().Contain("ParameterName=Device type");
        harness.Document.IsNew.Should().BeFalse();
        harness.Document.IsModified.Should().BeFalse();
        harness.Main.CanSave.Should().BeFalse();

        // And from now on it is an opened file.
        Edit(harness, 0x1000, ObjectField.Name, "Device type 2");
        harness.Main.CanSave.Should().BeTrue();
        await harness.Main.SaveCommand.ExecuteAsync(null);
        File.ReadAllText(target).Should().Contain("ParameterName=Device type 2");
    }

    [Fact]
    public async Task One_edited_value_changes_its_line_and_the_modification_date_and_time_of_the_file()
    {
        (Harness harness, string path) = await OpenCopyAsync("roundtrip/comments.eds", new DeviceDocumentService(new FrozenTime()));
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        Edit(harness, 0x1017, ObjectField.DefaultValue, "0x1F4");

        await harness.Main.SaveCommand.ExecuteAsync(null);

        byte[] after = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        List<string> beforeLines = Lines(before);
        List<string> afterLines = Lines(after);
        afterLines.Should().HaveCount(beforeLines.Count);
        var changed = beforeLines.Zip(afterLines).Where(p => p.First != p.Second).ToList();
        changed.Select(p => p.Second).Should().BeEquivalentTo(
            [FrozenTime.TimeLine + Terminator(before), FrozenTime.DateLine + Terminator(before), "DefaultValue=0x1F4" + Terminator(before)]);
    }

    [Fact]
    public async Task Changing_a_value_and_undoing_it_before_saving_leaves_the_file_byte_for_byte()
    {
        foreach (string name in new[] { "roundtrip/crlf.eds", "roundtrip/lf.eds", "roundtrip/mixed-endings.eds", "roundtrip/crlf.dcf" })
        {
            (Harness harness, string path) = await OpenCopyAsync(name);
            byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
            harness.Document.GoTo(0x1017, null);
            ObjectEntryViewModel entry = harness.Document.SelectedEntry!;

            entry.SelectedAccess = entry.Access == "rw" ? "ro" : "rw";
            entry.IsPdoMapped = !entry.PdoMapping;
            Edit(harness, 0x1017, ObjectField.DefaultValue, "77");
            Edit(harness, 0x1017, ObjectField.Name, "Other");
            while (harness.Document.History.CanUndo)
            {
                harness.Document.Undo();
            }

            harness.Document.IsModified.Should().BeFalse(name);

            // Not offered, so the user cannot even save; the model alone must still produce the same bytes.
            DeviceDocument saved = await new DeviceDocumentService().SaveAsync(harness.Document.Document, path, TestContext.Current.CancellationToken);
            (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before, name);
            saved.SourceText.Should().Be(harness.Document.Document.SourceText);
        }
    }

    [Fact]
    public async Task Choosing_an_access_type_and_undoing_it_does_not_write_a_key_the_file_never_had()
    {
        string path = _files.Copy("sample-device.eds");
        string text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        string withoutAccess = text.Replace("[1017]\nParameterName=Producer Heartbeat Time\nObjectType=0x7\nDataType=0x0006\nAccessType=rw\n", "[1017]\nParameterName=Producer Heartbeat Time\nObjectType=0x7\nDataType=0x0006\n", StringComparison.Ordinal)
            .Replace("[1017]\r\nParameterName=Producer Heartbeat Time\r\nObjectType=0x7\r\nDataType=0x0006\r\nAccessType=rw\r\n", "[1017]\r\nParameterName=Producer Heartbeat Time\r\nObjectType=0x7\r\nDataType=0x0006\r\n", StringComparison.Ordinal);
        withoutAccess.Should().NotBe(text, "the test file must lack the key");
        await File.WriteAllTextAsync(path, withoutAccess, TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        harness.Document.GoTo(0x1017, null);

        ObjectEntryViewModel entry = harness.Document.SelectedEntry!;
        string original = entry.Access;
        entry.SelectedAccess = original == "ro" ? "wo" : "ro";
        harness.Document.Undo();
        DeviceDocument saved = await new DeviceDocumentService().SaveAsync(harness.Document.Document, path, TestContext.Current.CancellationToken);

        saved.SourceText.Should().Be(withoutAccess);
        (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Should().Be(withoutAccess);
    }

    private static string Terminator(byte[] bytes) => Encoding.UTF8.GetString(bytes).Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

    private static List<string> Lines(byte[] bytes)
    {
        string text = Encoding.UTF8.GetString(bytes);
        var lines = new List<string>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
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

    [Fact]
    public async Task No_command_acts_on_the_document_the_New_page_covers()
    {
        var documents = new ScriptedDocuments();
        (Harness harness, string path) = await OpenCopyAsync("sample-device.eds", documents);
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        Edit(harness, 0x1017, ObjectField.DefaultValue, "500");
        harness.Main.SaveCommand.CanExecute(null).Should().BeTrue();
        List<string?> raised = [];
        harness.Main.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        int saveChanged = 0, validateChanged = 0, reportChanged = 0;
        harness.Main.SaveCommand.CanExecuteChanged += (_, _) => saveChanged++;
        harness.Main.ValidateCommand.CanExecuteChanged += (_, _) => validateChanged++;
        harness.Main.ExportReportCommand.CanExecuteChanged += (_, _) => reportChanged++;

        harness.Main.NewCommand.Execute(null);

        saveChanged.Should().BePositive();
        validateChanged.Should().BePositive();
        reportChanged.Should().BePositive();
        raised.Should().Contain([nameof(MainWindowViewModel.CanSave), nameof(MainWindowViewModel.CanWorkOnDocument)]);
        harness.Main.CanSave.Should().BeFalse();
        System.Windows.Input.ICommand[] commands =
        [
            harness.Main.SaveCommand, harness.Main.SaveAsCommand, harness.Main.UndoCommand, harness.Main.RedoCommand,
            harness.Main.ValidateCommand, harness.Main.ExportReportCommand, harness.Main.AddObjectCommand,
            harness.Main.AddSubObjectCommand, harness.Main.DuplicateObjectCommand, harness.Main.MoveEntryCommand,
            harness.Main.RemoveEntryCommand,
        ];
        commands.Should().AllSatisfy(c => c.CanExecute(null).Should().BeFalse());

        // Run all the same: a key binding asks first, a caller of the command may not.
        await harness.Main.SaveCommand.ExecuteAsync(null);
        harness.Main.UndoCommand.Execute(null);

        documents.Saves.Should().Be(0);
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
        harness.Document.IsModified.Should().BeTrue();

        harness.Main.CloseDocumentCommand.Execute(null);

        harness.Main.SaveCommand.CanExecute(null).Should().BeTrue("the document shows again");
    }
}

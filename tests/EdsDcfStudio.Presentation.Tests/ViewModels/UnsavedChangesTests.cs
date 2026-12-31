using EdsDcfStudio.Presentation.Services;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>What asks before changes are lost, and the undo and redo commands of the window.</summary>
public sealed class UnsavedChangesTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    private async Task<Harness> OpenAsync(string testFile = "sample-device.eds")
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(_files.Copy(testFile));
        return harness;
    }

    private static void Change(Harness harness, string text = "5")
    {
        harness.Document.GoTo(0x1017, null);
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = text;
        field.Commit();
    }

    [Fact]
    public async Task Closing_a_modified_document_asks_and_a_no_keeps_it_open()
    {
        Harness harness = await OpenAsync();
        Change(harness);
        harness.Confirmation.Answer = false;

        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Confirmation.Asked.Should().Equal("sample-device.eds");
        harness.Main.Documents.Should().HaveCount(1);

        harness.Confirmation.Answer = true;
        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Main.Documents.Should().BeEmpty();
    }

    [Fact]
    public async Task Closing_a_document_that_was_not_changed_or_was_changed_back_asks_nothing()
    {
        Harness harness = await OpenAsync();
        Change(harness);
        harness.Document.Undo();
        harness.Confirmation.Answer = false;

        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Confirmation.Asked.Should().BeEmpty();
        harness.Main.Documents.Should().BeEmpty();
    }

    [Fact]
    public async Task Closing_a_saved_document_asks_nothing()
    {
        Harness harness = await OpenAsync();
        Change(harness);
        await harness.Main.SaveCommand.ExecuteAsync(null);

        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Confirmation.Asked.Should().BeEmpty();
    }

    [Fact]
    public async Task Closing_a_tab_in_the_background_asks_about_that_tab()
    {
        Harness harness = await OpenAsync();
        Change(harness);
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        harness.Confirmation.Answer = false;

        await harness.Main.CloseDocumentCommand.ExecuteAsync(harness.Main.Documents[0]);

        harness.Confirmation.Asked.Should().Equal("sample-device.eds");
        harness.Main.Documents.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_new_document_still_asks()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);

        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Confirmation.Asked.Should().HaveCount(1);
    }

    [Fact]
    public async Task Closing_the_window_asks_for_every_document_with_unsaved_changes()
    {
        Harness harness = await OpenAsync();
        Change(harness);
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);

        (await harness.Main.ConfirmCloseWindowAsync()).Should().BeTrue();

        harness.Confirmation.Asked.Should().HaveCount(2, "the unchanged DCF is not asked about");
        harness.Confirmation.Asked[0].Should().Be("sample-device.eds");
    }

    [Fact]
    public async Task One_no_when_closing_the_window_stops_the_asking_and_keeps_everything()
    {
        Harness harness = await OpenAsync();
        Change(harness);
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        harness.Confirmation.Answer = false;

        (await harness.Main.ConfirmCloseWindowAsync()).Should().BeFalse();

        harness.Confirmation.Asked.Should().HaveCount(1);
        harness.Main.Documents.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_window_that_stays_open_keeps_the_page_that_covers_the_document()
    {
        Harness harness = await OpenAsync();
        Change(harness);
        harness.Confirmation.Answer = false;
        harness.Main.InsertObjectsCommand.Execute(null);
        InsertObjectsViewModel insert = harness.Main.InsertForm!;

        await harness.Main.ConfirmCloseWindowAsync();

        harness.Main.InsertForm.Should().BeSameAs(insert);
        insert.CancelCommand.Execute(null);
        harness.Main.CreateDcfCommand.Execute(null);
        DcfFormViewModel dcf = harness.Main.DcfForm!;

        await harness.Main.ConfirmCloseWindowAsync();

        harness.Main.DcfForm.Should().BeSameAs(dcf);
        harness.Confirmation.Asked.Should().HaveCount(2);
    }

    [Fact]
    public async Task What_was_typed_into_the_form_for_an_object_is_asked_about()
    {
        Harness harness = await OpenAsync();
        harness.Document.HasOpenInput.Should().BeFalse();
        harness.Document.GoTo(0x1000, null);
        harness.Document.SelectedEntry!.NameField.BeginEdit();
        harness.Document.HasOpenInput.Should().BeTrue("a text box is open");
        harness.Document.SelectedEntry.NameField.Commit();
        harness.Document.BeginAddObject();
        harness.Document.HasOpenInput.Should().BeFalse("nothing was typed yet");
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.Name = "Pressure feedback";
        harness.Document.HasOpenInput.Should().BeTrue();
        harness.Confirmation.Answer = false;

        (await harness.Main.ConfirmCloseWindowAsync()).Should().BeFalse();
        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Confirmation.Asked.Should().HaveCount(2);
        harness.Confirmation.CouldSave.Should().BeFalse("half an object cannot be saved");
        harness.Document.StructureForm.Should().BeSameAs(form);
        form.Name.Should().Be("Pressure feedback");

        harness.Confirmation.Answer = true;
        (await harness.Main.ConfirmCloseWindowAsync()).Should().BeTrue();
        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);
        harness.Main.Documents.Should().BeEmpty();
    }

    [Fact]
    public async Task The_form_of_a_tab_in_the_background_is_asked_about_too()
    {
        Harness harness = await OpenAsync();
        harness.Document.BeginAddObject();
        harness.Document.StructureForm!.Name = "Pressure feedback";
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        harness.Document.BeginAddObject();

        (await harness.Main.ConfirmCloseWindowAsync()).Should().BeTrue();

        harness.Confirmation.Asked.Should().Equal(["sample-device.eds"], "the other form is empty");
    }

    [Fact]
    public async Task Closing_the_window_without_unsaved_changes_asks_nothing()
    {
        Harness harness = await OpenAsync();

        (await harness.Main.ConfirmCloseWindowAsync()).Should().BeTrue();

        harness.Confirmation.Asked.Should().BeEmpty();
    }

    [Fact]
    public async Task The_session_keeps_a_modified_file_and_restores_it_from_disk()
    {
        Harness first = await OpenAsync();
        Change(first);
        first.Main.SaveSession();

        var second = new Harness(stored: first.Store.Current);
        await second.Main.RestoreSessionAsync();

        second.Main.Documents.Should().ContainSingle().Which.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task Undo_and_redo_commands_follow_the_document_in_front()
    {
        Harness harness = await OpenAsync();
        harness.Main.UndoCommand.CanExecute(null).Should().BeFalse();
        harness.Main.RedoCommand.CanExecute(null).Should().BeFalse();
        harness.Main.UndoText.Should().Be("Undo");

        Change(harness);

        harness.Main.UndoCommand.CanExecute(null).Should().BeTrue();
        harness.Main.UndoText.Should().Be("Undo: Change DefaultValue of 0x1017");
        harness.Main.RedoCommand.CanExecute(null).Should().BeFalse();

        harness.Main.UndoCommand.Execute(null);

        harness.Document.Document.ObjectDictionary.Objects[0x1017].DefaultValue.Should().Be("0");
        harness.Main.UndoCommand.CanExecute(null).Should().BeFalse();
        harness.Main.RedoCommand.CanExecute(null).Should().BeTrue();
        harness.Main.RedoText.Should().Be("Redo: Change DefaultValue of 0x1017");

        harness.Main.RedoCommand.Execute(null);

        harness.Document.Document.ObjectDictionary.Objects[0x1017].DefaultValue.Should().Be("5");

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        harness.Main.UndoCommand.CanExecute(null).Should().BeFalse("the document in front has no change");
        harness.Main.SelectedTab = harness.Main.Documents[0];
        harness.Main.UndoCommand.CanExecute(null).Should().BeTrue();
        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);
        harness.Main.UndoCommand.CanExecute(null).Should().BeFalse("the documents are not in front");
    }

    [Fact]
    public async Task Each_document_has_its_own_history()
    {
        Harness harness = await OpenAsync();
        Change(harness);
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));

        harness.Main.UndoCommand.CanExecute(null).Should().BeFalse();

        harness.Main.SelectedTab = harness.Main.Documents[0];
        harness.Main.UndoCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task The_text_box_that_has_the_focus_takes_the_undo_and_the_document_is_left_alone()
    {
        Harness harness = await OpenAsync();
        Change(harness);
        var asked = new List<bool>();
        harness.Main.TextEditorUndoRedo = redo =>
        {
            asked.Add(redo);
            return true;
        };

        harness.Main.UndoCommand.Execute(null);
        harness.Main.RedoCommand.Execute(null);

        asked.Should().Equal(false, true);
        harness.Document.History.Position.Should().Be(1, "the document's history was not touched");

        harness.Main.TextEditorUndoRedo = _ => false;
        harness.Main.UndoCommand.Execute(null);

        harness.Document.History.Position.Should().Be(0);
    }

    [Fact]
    public async Task The_palette_offers_undo_and_redo_with_their_shortcuts_when_they_can_run()
    {
        Harness harness = await OpenAsync();

        harness.Main.OpenPaletteCommand.Execute(null);
        harness.Main.Palette.Query = "undo";
        harness.Main.Palette.Results.Should().BeEmpty("there is nothing to undo");
        harness.Main.Palette.Close();

        Change(harness);
        harness.Main.OpenPaletteCommand.Execute(null);
        harness.Main.Palette.Query = "undo";

        PaletteItemViewModel undo = harness.Main.Palette.Results.Should().ContainSingle().Which;
        undo.Title.Should().Be("Undo: Change DefaultValue of 0x1017");
        undo.Shortcut.Should().Be(ShortcutText.Command("Z"));

        harness.Main.Palette.Run(undo);

        harness.Document.History.CanUndo.Should().BeFalse();
        harness.Main.OpenPaletteCommand.Execute(null);
        harness.Main.Palette.Query = "redo";
        harness.Main.Palette.Results.Should().ContainSingle().Which.Shortcut.Should().Be(ShortcutText.Redo());
    }

    [Fact]
    public void The_shortcuts_are_written_the_way_the_platform_does()
    {
        ShortcutText.Redo(macOS: false).Should().Be("Ctrl+Y");
        ShortcutText.Redo(macOS: true).Should().Be("⇧⌘Z");
        ShortcutText.Command("Z", macOS: true).Should().Be("⌘Z");
    }

    private static ObjectFieldViewModel Type(Harness harness, string text)
    {
        harness.Document.GoTo(0x1017, null);
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = text;
        return field;
    }

    [Fact]
    public async Task Saving_applies_the_text_that_is_typed_but_not_yet_applied()
    {
        string path = _files.Copy("sample-device.eds");
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        ObjectFieldViewModel field = Type(harness, "0x1234");

        harness.Main.CanSave.Should().BeTrue("there is typed text to save");
        await harness.Main.SaveCommand.ExecuteAsync(null);

        field.IsEditing.Should().BeFalse();
        File.ReadAllText(path).Should().Contain("DefaultValue=0x1234");
        harness.Document.IsModified.Should().BeFalse();
        harness.Main.CanSave.Should().BeFalse();
    }

    [Fact]
    public async Task Saving_stops_at_typed_text_that_is_invalid_and_writes_nothing()
    {
        string path = _files.Copy("sample-device.eds");
        byte[] before = File.ReadAllBytes(path);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        ObjectFieldViewModel field = Type(harness, "not a number");

        await harness.Main.SaveCommand.ExecuteAsync(null);

        field.IsEditing.Should().BeTrue();
        field.HasError.Should().BeTrue();
        File.ReadAllBytes(path).Should().Equal(before);
    }

    [Fact]
    public async Task Closing_with_typed_text_applies_it_and_asks()
    {
        Harness harness = await OpenAsync();
        Type(harness, "5");
        harness.Confirmation.Answer = false;

        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Confirmation.Asked.Should().Equal("sample-device.eds");
        harness.Main.Documents.Should().HaveCount(1);
        harness.Document.IsModified.Should().BeTrue();
    }

    [Fact]
    public async Task Closing_the_window_with_typed_text_that_is_invalid_asks_too()
    {
        Harness harness = await OpenAsync();
        Type(harness, "not a number");
        harness.Confirmation.Answer = false;

        (await harness.Main.ConfirmCloseWindowAsync()).Should().BeFalse();

        harness.Confirmation.Asked.Should().Equal("sample-device.eds");
    }

    [Fact]
    public async Task Choosing_another_object_applies_the_typed_text()
    {
        Harness harness = await OpenAsync();
        Type(harness, "5");

        harness.Document.GoTo(0x1000, null);

        harness.Document.History.Position.Should().Be(1);
        harness.Document.GoTo(0x1017, null);
        harness.Document.SelectedEntry!.DefaultValueField.Text.Should().Be("5");
        harness.Document.SelectedEntry!.DefaultValueField.IsEditing.Should().BeFalse();
    }

    [Fact]
    public async Task A_new_document_saved_as_xdd_stays_editable_and_keeps_its_undo()
    {
        var harness = new Harness(saveTo: Path.Join(_files.Directory, "created.xdd"));
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);

        // The one thing of the template that an XDD has no place for: with it, the XDD is a document of its own.
        harness.Document.Document.FileInfo.Description = string.Empty;
        Change(harness, "7");
        harness.Main.UndoCommand.CanExecute(null).Should().BeTrue();

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Document.HasUnsavedChanges.Should().BeFalse();
        harness.Main.UndoCommand.CanExecute(null).Should().BeTrue();
        harness.Main.UndoCommand.Execute(null);
        harness.Document.IsModified.Should().BeTrue();
        await harness.Main.SaveCommand.ExecuteAsync(null);
        harness.Document.HasUnsavedChanges.Should().BeFalse("the XDD written by the studio can be updated in place");
    }

    [Fact]
    public async Task Saving_a_new_document_over_a_file_whose_tab_has_changes_is_refused()
    {
        string path = _files.Copy("sample-device.eds");
        byte[] before = File.ReadAllBytes(path);
        var harness = new Harness(saveTo: path);
        await harness.Main.OpenFileAsync(path);
        Change(harness);
        DocumentViewModel opened = harness.Document;
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Confirmation.Asked.Should().BeEmpty();
        harness.Main.StatusText.Should().StartWith("Not saved: sample-device.eds is open");
        harness.Main.Documents.Should().Contain(opened);
        opened.IsModified.Should().BeTrue();
        File.ReadAllBytes(path).Should().Equal(before);
    }

    [Fact]
    public async Task A_text_box_with_the_focus_makes_undo_and_redo_available()
    {
        Harness harness = await OpenAsync();
        harness.Main.UndoCommand.CanExecute(null).Should().BeFalse();

        harness.Main.IsTextEditorFocused = true;

        harness.Main.UndoCommand.CanExecute(null).Should().BeTrue();
        harness.Main.RedoCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task A_second_text_box_opens_only_after_the_first_one_is_applied()
    {
        Harness harness = await OpenAsync();
        ObjectFieldViewModel first = Type(harness, "not a number");
        ObjectFieldViewModel name = harness.Document.SelectedEntry!.NameField;

        name.BeginEdit();

        name.IsEditing.Should().BeFalse("the invalid text keeps the turn");
        first.IsEditing.Should().BeTrue();
        first.HasError.Should().BeTrue();

        first.EditText = "9";
        name.BeginEdit();

        first.IsEditing.Should().BeFalse();
        first.Text.Should().Be("9");
        name.IsEditing.Should().BeTrue();
    }

    [Fact]
    public async Task Saving_a_new_document_over_a_file_whose_tab_holds_invalid_typed_text_is_refused()
    {
        string path = _files.Copy("sample-device.eds");
        var harness = new Harness(saveTo: path);
        await harness.Main.OpenFileAsync(path);
        Type(harness, "not a number");
        DocumentViewModel opened = harness.Document;
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Confirmation.Asked.Should().BeEmpty();
        harness.Main.StatusText.Should().StartWith("Not saved: sample-device.eds is open");
        harness.Main.Documents.Should().Contain(opened);
    }

    [Fact]
    public async Task Typed_text_behind_the_New_page_does_not_offer_Save()
    {
        Harness harness = await OpenAsync();
        Type(harness, "not a number");
        harness.Main.CanSave.Should().BeTrue();

        harness.Main.NewCommand.Execute(null);

        harness.Main.CanSave.Should().BeFalse("the document and its text box are not showing");
    }

    [Fact]
    public async Task Closing_can_save_first()
    {
        Harness harness = await OpenAsync();
        string path = harness.Document.Document.FilePath!;
        Change(harness, "77");
        harness.Confirmation.Saves = true;

        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Confirmation.CouldSave.Should().BeTrue();
        harness.Main.Documents.Should().BeEmpty();
        (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Should().Contain("DefaultValue=77");
    }

    [Fact]
    public async Task A_save_that_fails_keeps_the_document_open_when_the_application_closes()
    {
        Harness harness = await OpenAsync();
        Change(harness);
        await File.AppendAllTextAsync(harness.Document.Document.FilePath!, "; other editor\n", TestContext.Current.CancellationToken);
        harness.Confirmation.Saves = true;

        (await harness.Main.ConfirmCloseWindowAsync()).Should().BeFalse();

        harness.Main.Documents.Should().ContainSingle().Which.IsModified.Should().BeTrue();
        harness.Main.StatusText.Should().Contain("was not saved");
    }

    [Fact]
    public async Task Saving_is_no_answer_while_a_text_box_holds_no_valid_value()
    {
        Harness harness = await OpenAsync();
        harness.Document.GoTo(0x1017, null);
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = "no number";
        harness.Confirmation.Answer = false;

        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Confirmation.CouldSave.Should().BeFalse();
        harness.Main.Documents.Should().ContainSingle();
    }

    // The window can be used while a file is written, and the documents before that one were asked about already.
    private async Task<(Harness Harness, DocumentViewModel First, DocumentViewModel Second, TaskCompletionSource Written, TaskCompletionSource Writing)> OpenTwoWithASlowSaveAsync()
    {
        var written = new TaskCompletionSource();
        var writing = new TaskCompletionSource();
        var documents = new ScriptedDocuments
        {
            AfterSave = () =>
            {
                writing.TrySetResult();
                return written.Task;
            },
        };
        var harness = new Harness(documents: documents);
        await harness.Main.OpenFileAsync(_files.Copy("sample-device.eds"));
        await harness.Main.OpenFileAsync(_files.Copy("sample-node.dcf"));
        DocumentViewModel[] opened = [.. harness.Main.Documents];
        return (harness, opened[0], opened[1], written, writing);
    }

    private static void ChangeIn(Harness harness, DocumentViewModel document, string text)
    {
        harness.Main.ActiveDocument = document;
        Change(harness, text);
        document.IsModified.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_change_made_while_closing_saves_another_document_is_asked_about(bool discards)
    {
        (Harness harness, DocumentViewModel first, DocumentViewModel second, TaskCompletionSource written, TaskCompletionSource writing) = await OpenTwoWithASlowSaveAsync();
        ChangeIn(harness, second, "77");
        harness.Confirmation.Answers.Enqueue(UnsavedAnswer.Save);
        harness.Confirmation.Answer = discards;

        Task<bool> closing = harness.Main.ConfirmCloseWindowAsync();
        await writing.Task;
        ChangeIn(harness, first, "88");
        written.SetResult();

        (await closing).Should().Be(discards);
        harness.Confirmation.Asked.Should().Equal("sample-node.dcf", "sample-device.eds");
        first.IsModified.Should().BeTrue();
        second.IsModified.Should().BeFalse();
        harness.Main.ActiveDocument.Should().BeSameAs(first, "the question is about it");
    }

    [Fact]
    public async Task A_document_given_up_is_asked_about_again_only_after_another_change()
    {
        (Harness harness, DocumentViewModel first, DocumentViewModel second, TaskCompletionSource written, TaskCompletionSource writing) = await OpenTwoWithASlowSaveAsync();
        ChangeIn(harness, first, "88");
        ChangeIn(harness, second, "77");
        harness.Confirmation.Answers.Enqueue(UnsavedAnswer.Discard);
        harness.Confirmation.Answers.Enqueue(UnsavedAnswer.Save);

        Task<bool> closing = harness.Main.ConfirmCloseWindowAsync();
        await writing.Task;
        ChangeIn(harness, first, "99");
        harness.Confirmation.Answer = false;
        written.SetResult();

        (await closing).Should().BeFalse();
        harness.Confirmation.Asked.Should().Equal("sample-device.eds", "sample-node.dcf", "sample-device.eds");
    }

    [Fact]
    public async Task A_document_given_up_and_left_alone_is_asked_about_once()
    {
        (Harness harness, DocumentViewModel first, DocumentViewModel second, TaskCompletionSource written, _) = await OpenTwoWithASlowSaveAsync();
        ChangeIn(harness, first, "88");
        ChangeIn(harness, second, "77");
        harness.Confirmation.Answers.Enqueue(UnsavedAnswer.Discard);
        harness.Confirmation.Answers.Enqueue(UnsavedAnswer.Save);
        written.SetResult();

        (await harness.Main.ConfirmCloseWindowAsync()).Should().BeTrue();

        harness.Confirmation.Asked.Should().Equal("sample-device.eds", "sample-node.dcf");
    }

    [Fact]
    public async Task A_document_opened_while_closing_saves_another_is_asked_about()
    {
        (Harness harness, _, DocumentViewModel second, TaskCompletionSource written, TaskCompletionSource writing) = await OpenTwoWithASlowSaveAsync();
        ChangeIn(harness, second, "77");
        harness.Confirmation.Answers.Enqueue(UnsavedAnswer.Save);
        harness.Confirmation.Answer = false;

        Task<bool> closing = harness.Main.ConfirmCloseWindowAsync();
        await writing.Task;
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        written.SetResult();

        (await closing).Should().BeFalse();
        harness.Confirmation.Asked.Should().HaveCount(2);
    }

    [Fact]
    public async Task Closing_the_window_again_while_it_saves_asks_nothing_twice()
    {
        (Harness harness, _, DocumentViewModel second, TaskCompletionSource written, TaskCompletionSource writing) = await OpenTwoWithASlowSaveAsync();
        ChangeIn(harness, second, "77");
        harness.Confirmation.Answers.Enqueue(UnsavedAnswer.Save);

        Task<bool> closing = harness.Main.ConfirmCloseWindowAsync();
        await writing.Task;
        (await harness.Main.ConfirmCloseWindowAsync()).Should().BeFalse("the first one goes on");
        written.SetResult();

        (await closing).Should().BeTrue();
        harness.Confirmation.Asked.Should().Equal("sample-node.dcf");
    }

    [Fact]
    public async Task The_page_over_the_document_in_front_comes_back_when_another_one_was_asked_about_first()
    {
        (Harness harness, DocumentViewModel first, DocumentViewModel second, _, _) = await OpenTwoWithASlowSaveAsync();
        ChangeIn(harness, first, "88");
        ChangeIn(harness, second, "77");
        harness.Main.InsertObjectsCommand.Execute(null);
        InsertObjectsViewModel insert = harness.Main.InsertForm!;
        harness.Confirmation.Answers.Enqueue(UnsavedAnswer.Discard);
        harness.Confirmation.Answer = false;

        (await harness.Main.ConfirmCloseWindowAsync()).Should().BeFalse();

        harness.Main.InsertForm.Should().BeSameAs(insert);
    }

    // Invalid text is no change in the history, so nothing says whether it is still the text that was given up.
    [Fact]
    public async Task Invalid_text_given_up_is_asked_about_again_after_the_window_could_be_used()
    {
        (Harness harness, DocumentViewModel first, DocumentViewModel second, TaskCompletionSource written, TaskCompletionSource writing) = await OpenTwoWithASlowSaveAsync();
        ChangeIn(harness, second, "77");
        harness.Main.ActiveDocument = first;
        Type(harness, "not a number");
        harness.Confirmation.Answers.Enqueue(UnsavedAnswer.Discard);
        harness.Confirmation.Answers.Enqueue(UnsavedAnswer.Save);

        Task<bool> closing = harness.Main.ConfirmCloseWindowAsync();
        await writing.Task;
        written.SetResult();

        (await closing).Should().BeTrue();
        harness.Confirmation.Asked.Should().Equal("sample-device.eds", "sample-node.dcf", "sample-device.eds");
    }
}

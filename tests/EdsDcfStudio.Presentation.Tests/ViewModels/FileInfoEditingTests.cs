using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Editing the entries of <c>[FileInfo]</c> in the file card of the overview.</summary>
public sealed class FileInfoEditingTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    private async Task<(Harness Harness, string Path)> OpenCopyAsync(string testFile = "sample-device.eds", string? saveTo = null, IDeviceDocumentService? documents = null)
    {
        string path = _files.Copy(testFile);
        var harness = new Harness(saveTo: saveTo, documents: documents ?? new DeviceDocumentService(new FrozenTime()));
        await harness.Main.OpenFileAsync(path);
        return (harness, path);
    }

    private static FileRowViewModel Row(Harness harness, string label)
        => harness.Document.Sections.Single(s => s.Id == "File").Rows.Single(r => r.Label == label);

    private static FileFieldViewModel Type(Harness harness, string label, string text)
    {
        var field = (FileFieldViewModel)Row(harness, label).Field!;
        field.BeginEdit();
        field.IsEditing.Should().BeTrue();
        field.EditText = text;
        return field;
    }

    [Theory]
    [InlineData("sample-device.eds", new[] { "File version", "File revision", "Description", "Created by", "Modified by" })]
    [InlineData("sample-node.dcf", new[] { "File version", "File revision", "Description", "Created by", "Modified by", "Based on" })]
    public async Task The_entries_the_user_maintains_are_editable_and_the_others_are_not(string file, string[] editable)
    {
        (Harness harness, _) = await OpenCopyAsync(file);

        IReadOnlyList<FileRowViewModel> rows = harness.Document.Sections.Single(s => s.Id == "File").Rows;

        rows.Where(r => r.IsEditable).Select(r => r.Label).Should().Equal(editable);
        rows.Where(r => !r.IsEditable).Select(r => r.Label).Should().Equal("File name", "Encoding", "EDS version", "Created", "Modified");
    }

    [Theory]
    [InlineData("roundtrip/lf.xdd")]
    [InlineData("roundtrip/crlf.xdc")]
    public async Task An_xml_file_offers_what_XML_keeps(string file)
    {
        (Harness harness, _) = await OpenCopyAsync(file);

        harness.Document.Sections.Single(s => s.Id == "File").Rows.Where(r => r.IsEditable).Select(r => r.Label)
            .Should().Equal("File version", "Created by", "Modified by");
    }

    [Fact]
    public async Task An_empty_entry_is_shown_so_that_it_can_be_filled_in()
    {
        string path = _files.Copy("sample-device.eds");
        string text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(path, text.Replace("Description=Sample device for the EdsDcf Studio tests", "Description=", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);

        Row(harness, "Description").Value.Should().BeEmpty();

        Type(harness, "Description", "Filled in").Commit().Should().BeTrue();

        Row(harness, "Description").Value.Should().Be("Filled in");
    }

    [Fact]
    public async Task A_change_shows_in_the_card_marks_the_document_and_can_be_undone_and_redone()
    {
        (Harness harness, _) = await OpenCopyAsync();
        IReadOnlyList<FileSectionViewModel> sections = harness.Document.Sections;
        FileRowViewModel row = Row(harness, "Description");

        FileFieldViewModel field = Type(harness, "Description", "  New text  ");
        harness.Main.CanSave.Should().BeTrue("there is typed text");
        field.Commit().Should().BeTrue();

        row.Value.Should().Be("New text");
        harness.Document.Document.FileInfo.Description.Should().Be("New text");
        harness.Document.IsModified.Should().BeTrue();
        harness.Main.UndoText.Should().Be("Undo: Change Description of [FileInfo]");
        harness.Document.Sections.Should().BeSameAs(sections, "the cards keep their controls, and with them the focus");

        harness.Document.Undo();

        row.Value.Should().Be("Sample device for the EdsDcf Studio tests");
        field.Text.Should().Be(row.Value);
        harness.Document.IsModified.Should().BeFalse();

        harness.Document.Redo();

        row.Value.Should().Be("New text");
    }

    [Fact]
    public async Task A_number_that_is_the_value_already_makes_no_history_entry()
    {
        (Harness harness, _) = await OpenCopyAsync();

        Type(harness, "File version", "01").Commit().Should().BeTrue();

        harness.Document.CanUndo.Should().BeFalse();
    }

    [Theory]
    [InlineData("300")]
    [InlineData("0x10")]
    [InlineData("")]
    [InlineData("seven")]
    public async Task The_revision_takes_a_number_from_0_to_255_only(string text)
    {
        (Harness harness, _) = await OpenCopyAsync();
        FileFieldViewModel field = Type(harness, "File revision", text);

        field.Commit().Should().BeFalse();

        field.IsEditing.Should().BeTrue();
        field.ErrorText.Should().Be("Enter a whole number from 0 to 255.");
        harness.Document.IsModified.Should().BeFalse();

        harness.Localizer.SetLanguage("de");

        field.ErrorText.Should().Be("Geben Sie eine ganze Zahl von 0 bis 255 ein.");
        Row(harness, "Dateirevision").Field.Should().BeSameAs(field);
    }

    [Fact]
    public async Task Save_writes_the_typed_text_and_changes_only_that_line_and_the_modification_date_and_time()
    {
        (Harness harness, string path) = await OpenCopyAsync("roundtrip/comments.dcf");
        string before = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        Type(harness, "Description", "Typed, not applied");

        await harness.Main.SaveCommand.ExecuteAsync(null);

        string after = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        string[] beforeLines = before.Split('\n');
        string[] afterLines = after.Split('\n');
        afterLines.Should().HaveSameCount(beforeLines);
        beforeLines.Zip(afterLines).Where(p => p.First != p.Second).Select(p => p.Second).Should().BeEquivalentTo(
            ["Description=Typed, not applied", FrozenTime.TimeLine, FrozenTime.DateLine]);
        harness.Document.IsModified.Should().BeFalse();
        Row(harness, "Modified").Value.Should().Be(FileInfoDate.Display("03-04-2027", "03:06PM", harness.Localizer.Culture));
    }

    [Theory]
    [InlineData("File version", "2", "FileVersion=2")]
    [InlineData("File revision", "255", "FileRevision=255")]
    [InlineData("Created by", "Me", "CreatedBy=Me")]
    [InlineData("Modified by", "", "ModifiedBy=")]
    [InlineData("Based on", "other.eds", "LastEDS=other.eds")]
    public async Task Each_entry_is_written_under_its_key(string label, string text, string line)
    {
        (Harness harness, string path) = await OpenCopyAsync("sample-node.dcf");
        Type(harness, label, text).Commit().Should().BeTrue();

        await harness.Main.SaveCommand.ExecuteAsync(null);

        (await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken)).Should().Contain(line);
        Row(harness, label).Value.Should().Be(text);
    }

    [Fact]
    public async Task A_new_document_saves_what_was_entered()
    {
        string target = Path.Join(_files.Directory, "created.eds");
        var harness = new Harness(saveTo: target);
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        Type(harness, "Modified by", "Somebody").Commit().Should().BeTrue();
        Type(harness, "Description", "A new one");

        await harness.Main.SaveCommand.ExecuteAsync(null);

        (await File.ReadAllLinesAsync(target, TestContext.Current.CancellationToken)).Should().Contain(["ModifiedBy=Somebody", "Description=A new one"]);
        Row(harness, "File name").Value.Should().Be("created.eds");
    }

    [Fact]
    public async Task Closing_applies_typed_text_and_asks()
    {
        (Harness harness, _) = await OpenCopyAsync();
        Type(harness, "Created by", "Someone else");
        harness.Confirmation.Answer = false;

        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Confirmation.Asked.Should().Equal("sample-device.eds");
        harness.Document.Document.FileInfo.CreatedBy.Should().Be("Someone else");
    }

    [Fact]
    public async Task Invalid_text_stops_a_save_and_makes_closing_ask()
    {
        (Harness harness, string path) = await OpenCopyAsync();
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        FileFieldViewModel field = Type(harness, "File revision", "300");
        harness.Document.IsTableView = true;

        await harness.Main.SaveCommand.ExecuteAsync(null);

        field.HasError.Should().BeTrue();
        harness.Document.ShowOverview.Should().BeTrue("the message is in the file card, which must be in sight");
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);

        harness.Confirmation.Answer = false;
        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);
        (await harness.Main.ConfirmCloseWindowAsync()).Should().BeFalse();

        harness.Confirmation.Asked.Should().HaveCount(2);
        field.EditText.Should().Be("300");
        harness.Main.Documents.Should().HaveCount(1);
    }

    [Fact]
    public async Task Opening_an_object_field_applies_the_open_file_field_and_the_other_way_round()
    {
        (Harness harness, _) = await OpenCopyAsync();
        FileFieldViewModel file = Type(harness, "Description", "From the card");
        harness.Document.GoTo(0x1017, null);
        ObjectFieldViewModel value = harness.Document.SelectedEntry!.DefaultValueField;
        file.IsEditing.Should().BeTrue("selecting an object does not close the card's box");

        value.BeginEdit();

        value.IsEditing.Should().BeTrue();
        file.IsEditing.Should().BeFalse();
        harness.Document.Document.FileInfo.Description.Should().Be("From the card");

        value.EditText = "7";
        file.BeginEdit();

        file.IsEditing.Should().BeTrue();
        value.IsEditing.Should().BeFalse();
        harness.Document.SelectedEntry.DefaultValue.Should().Be("7");
    }

    [Fact]
    public async Task A_box_with_invalid_text_keeps_the_turn()
    {
        (Harness harness, _) = await OpenCopyAsync();
        harness.Document.GoTo(0x1017, null);
        ObjectFieldViewModel value = harness.Document.SelectedEntry!.DefaultValueField;
        FileFieldViewModel revision = Type(harness, "File revision", "x");

        value.BeginEdit();

        value.IsEditing.Should().BeFalse();
        revision.IsEditing.Should().BeTrue();

        revision.Cancel();
        value.BeginEdit();
        value.EditText = "not a number";
        revision.BeginEdit();
        Row(harness, "Description").Field!.BeginEdit();

        value.IsEditing.Should().BeTrue();
        revision.IsEditing.Should().BeFalse();
        Row(harness, "Description").Field!.IsEditing.Should().BeFalse();
        harness.Document.CancelEditing();
        harness.Document.IsEditingValue.Should().BeFalse();
    }

    [Fact]
    public async Task A_box_that_is_opened_while_the_file_is_written_stays_open_with_its_text()
    {
        var gate = new TaskCompletionSource();
        var documents = new ScriptedDocuments { BeforeSave = (_, _) => gate.Task };
        (Harness harness, _) = await OpenCopyAsync(documents: documents);
        Type(harness, "Description", "Saved").Commit();

        Task saving = harness.Main.SaveCommand.ExecuteAsync(null);
        IReadOnlyList<FileSectionViewModel> sections = harness.Document.Sections;
        FileFieldViewModel field = Type(harness, "Created by", "still typing");
        gate.SetResult();
        await saving;

        field.IsEditing.Should().BeTrue();
        field.EditText.Should().Be("still typing");
        harness.Document.Sections.Should().BeSameAs(sections);
        Row(harness, "Created by").Field.Should().BeSameAs(field);
        Row(harness, "Modified").Value.Should().NotContain("12/20/2026", "the other rows show the saved file");
    }

    [Fact]
    public async Task A_row_that_the_save_brings_shows_although_a_box_is_open()
    {
        string path = _files.Copy("sample-device.eds");
        string[] lines = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);
        await File.WriteAllLinesAsync(path, lines.Where(l => !l.StartsWith("Modification", StringComparison.Ordinal)), TestContext.Current.CancellationToken);
        var gate = new TaskCompletionSource();
        var documents = new ScriptedDocuments { BeforeSave = (_, _) => gate.Task };
        var harness = new Harness(documents: documents);
        await harness.Main.OpenFileAsync(path);
        Row(harness, "Modified").IsVisible.Should().BeFalse();
        Type(harness, "Description", "Saved").Commit();

        Task saving = harness.Main.SaveCommand.ExecuteAsync(null);
        FileFieldViewModel field = Type(harness, "Created by", "still typing");
        gate.SetResult();
        await saving;

        field.IsEditing.Should().BeTrue();
        Row(harness, "Modified").IsVisible.Should().BeTrue();
        Row(harness, "Modified").Value.Should().NotBeEmpty();
    }

    [Fact]
    public async Task The_encoding_of_a_new_document_shows_after_its_first_save_although_a_box_is_open()
    {
        string target = Path.Join(_files.Directory, "created.eds");
        var gate = new TaskCompletionSource();
        var documents = new ScriptedDocuments { BeforeSave = (_, _) => gate.Task };
        var harness = new Harness(saveTo: target, documents: documents);
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        Row(harness, "Encoding").IsVisible.Should().BeFalse();

        Task saving = harness.Main.SaveCommand.ExecuteAsync(null);
        FileFieldViewModel field = Type(harness, "Created by", "still typing");
        gate.SetResult();
        await saving;

        field.IsEditing.Should().BeTrue();
        Row(harness, "Encoding").IsVisible.Should().BeTrue();
        Row(harness, "Encoding").Value.Should().Be("UTF-8");
    }

    [Fact]
    public async Task A_save_that_fails_leaves_the_card_as_the_model_is()
    {
        Harness? harness = null;
        var documents = new ScriptedDocuments
        {
            // What the real save does before it writes, with an edit applied in between, and then the failure.
            BeforeSave = (document, _) =>
            {
                string date = document.FileInfo.ModificationDate;
                document.FileInfo.ModificationDate = "01-01-2000";
                Type(harness!, "Created by", "someone").Commit();
                document.FileInfo.ModificationDate = date;
                throw new DeviceDocumentException(DeviceDocumentError.Unwritable, "The disk is full.");
            },
        };
        (harness, _) = await OpenCopyAsync(documents: documents);
        Type(harness, "Description", "Changed").Commit();

        await harness.Main.SaveCommand.ExecuteAsync(null);

        Row(harness, "Modified").Value.Should().StartWith("12/20/2026");
        harness.Document.IsModified.Should().BeTrue();
    }

    [Fact]
    public async Task Save_as_shows_the_new_file_name_in_the_card()
    {
        string target = Path.Join(_files.Directory, "copy.eds");
        (Harness harness, _) = await OpenCopyAsync(saveTo: target);

        await harness.Main.SaveAsCommand.ExecuteAsync(null);

        Row(harness, "File name").Value.Should().Be("copy.eds");
        (await File.ReadAllLinesAsync(target, TestContext.Current.CancellationToken)).Should().Contain("FileName=copy.eds");
    }

    [Theory]
    [InlineData("sample-device.eds", "UTF-8")]
    [InlineData("roundtrip/latin1.eds", "Windows-1252 (assumed: the file names no encoding and is not UTF-8)")]
    [InlineData("roundtrip/utf8-bom.eds", "UTF-8 with byte-order mark")]
    public async Task The_file_card_says_how_the_file_was_read(string file, string expected)
    {
        (Harness harness, _) = await OpenCopyAsync(file);

        harness.Document.Sections.Single(s => s.Id == "File").Rows.Single(r => r.Label == "Encoding").Value.Should().Be(expected);
    }

    [Fact]
    public void A_new_document_has_no_encoding_row_yet()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);

        harness.Document.Sections.Single(s => s.Id == "File").Rows.Single(r => r.Label == "Encoding").IsVisible.Should().BeFalse();
    }
}

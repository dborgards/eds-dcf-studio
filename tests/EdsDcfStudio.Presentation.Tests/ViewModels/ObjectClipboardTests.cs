using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class ObjectClipboardTests
{
    private static async Task<Harness> OpenAsync(string file = "sample-device.eds")
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile(file));
        return harness;
    }

    private static async Task CopyAsync(Harness harness, params string[] addresses)
    {
        harness.Document.IsTableView = true;
        harness.Document.SelectRows([.. harness.Document.Rows.Where(r => addresses.Contains(r.FullAddress))]);
        await harness.Main.CopyObjectsCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task Objects_are_copied_from_one_file_into_another_in_one_step()
    {
        Harness harness = await OpenAsync("pdo-drive.eds");
        harness.Main.CopyObjectsCommand.CanExecute(null).Should().BeFalse("nothing is selected");
        await CopyAsync(harness, "0x6060", "0x6061");
        harness.Clipboard.Last.Should().Be($"0x6060{Environment.NewLine}0x6061", "other applications get the addresses");
        harness.Main.StatusText.Should().Be("Objects copied: 2.");

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        int before = harness.Document.ObjectCount;
        await harness.Main.PasteObjectsCommand.ExecuteAsync(null);

        harness.Document.ObjectCount.Should().Be(before + 2);
        harness.Document.HasStructureForm.Should().BeFalse();
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x6060");
        harness.Main.UndoText.Should().Be("Undo: Insert objects from pdo-drive.eds");
        harness.Main.UndoCommand.Execute(null);
        harness.Document.ObjectCount.Should().Be(before);
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task A_sub_object_stands_for_its_object_and_the_place_is_asked_for_where_it_is_taken()
    {
        Harness harness = await OpenAsync();
        harness.Document.GoTo(0x1018, 1);
        await harness.Main.CopyObjectsCommand.ExecuteAsync(null);
        harness.Clipboard.Last.Should().Be("0x1018:01");

        await harness.Document.SelectedEntry!.PasteObjectsCommand.ExecuteAsync(null);

        StructureFormViewModel form = harness.Document.StructureForm!;
        form.Kind.Should().Be(StructureFormKind.Paste);
        (form.Title, form.SubmitText, form.IndexText, form.HasTypedText).Should().Be(("Paste objects (1)", "Paste", "0x1019", false));
        form.TargetText.Should().Be("0x1018 is already in use in this file. Enter a free index for the copy.");
        (form.ShowIndex, form.ShowName, form.ShowDataType, form.IsForObject).Should().Be((true, false, false, false));

        form.IndexText = "zz";
        form.SubmitCommand.Execute(null);
        form.ErrorText.Should().NotBeEmpty();
        form.IndexText = "1017";
        form.ErrorText.Should().Be("There is an object at this index already.");
        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");
        form.Title.Should().Be("Kopierte Objekte einfügen (1)");
        form.TargetText.Should().StartWith("0x1018 ist in dieser Datei schon belegt.");

        form.IndexText = "2018";
        form.SubmitCommand.Execute(null);

        harness.Document.StructureForm.Should().BeNull();
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x2018");
        harness.Document.SelectedEntry.Children.Should().HaveCount(3);
    }

    [Fact]
    public async Task Several_objects_keep_their_distance_and_the_message_names_the_one_that_does_not_fit()
    {
        Harness harness = await OpenAsync();
        await CopyAsync(harness, "0x6000", "0x6040");
        await harness.Main.PasteObjectsCommand.ExecuteAsync(null);
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.TargetText.Should().Be("0x6000 is already in use in this file. Enter a new index for the first object (0x6000); the others keep their distance to it.");

        form.IndexText = "0x1FC0";
        form.SubmitCommand.Execute(null);
        form.ErrorText.Should().Be("With this index, one of the other objects would go to 0x2000, which cannot be used.");

        form.IndexText = "0xFFF0";
        form.ErrorText.Should().Be("With this index, one of the other objects would go to 0x10030, which cannot be used.");

        form.IndexText = "0x2100";
        form.HasError.Should().BeFalse();
        form.SubmitCommand.Execute(null);

        harness.Document.Document.ObjectDictionary.Objects.Keys.Should().Contain([(ushort)0x2100, (ushort)0x2140]);
    }

    [Fact]
    public async Task Configured_values_reach_another_configuration_but_not_a_data_sheet()
    {
        Harness harness = await OpenAsync("sample-node.dcf");
        harness.Document.GoTo(0x1017, null);
        await harness.Document.SelectedEntry!.CopyObjectsCommand.ExecuteAsync(null);

        await harness.Main.PasteObjectsCommand.ExecuteAsync(null);
        harness.Document.StructureForm!.IndexText = "2017";
        harness.Document.StructureForm.SubmitCommand.Execute(null);
        harness.Document.SelectedEntry!.Value.Should().Be("500");

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        harness.Document.GoTo(0x1017, null);
        harness.Main.RemoveEntryCommand.Execute(null);
        await harness.Main.PasteObjectsCommand.ExecuteAsync(null);
        harness.Document.HasStructureForm.Should().BeFalse("the place is free now");
        harness.Document.Document.ObjectDictionary.Objects[0x1017].ParameterValue.Should().BeNull();
    }

    [Fact]
    public async Task Without_objects_on_the_clipboard_nothing_changes()
    {
        Harness harness = await OpenAsync();
        await harness.Document.CopyObjectsAsync();
        harness.Clipboard.Copied.Should().BeEmpty("nothing is selected");

        await harness.Main.PasteObjectsCommand.ExecuteAsync(null);

        harness.Main.StatusText.Should().Be("The clipboard holds no objects. Select some and copy them first.");
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task Typed_text_that_is_invalid_stops_copying_and_pasting()
    {
        Harness harness = await OpenAsync();
        await CopyAsync(harness, "0x6040");
        harness.Document.GoTo(0x1017, null);
        ObjectFieldViewModel field = harness.Document.BeginEditSelected()!;
        field.EditText = "none";

        await harness.Main.CopyObjectsCommand.ExecuteAsync(null);
        harness.Clipboard.Last.Should().Be("0x6040");
        await harness.Main.PasteObjectsCommand.ExecuteAsync(null);

        field.HasError.Should().BeTrue();
        harness.Document.HasStructureForm.Should().BeFalse();
    }

    [Fact]
    public async Task Objects_that_cannot_be_written_are_not_copied()
    {
        Harness harness = await OpenAsync();
        harness.Document.Document.ObjectDictionary.Objects[0x1017].ParameterName = "a\u0001b";
        harness.Document.GoTo(0x1017, null);

        await harness.Main.CopyObjectsCommand.ExecuteAsync(null);

        harness.Clipboard.Copied.Should().BeEmpty();
        harness.Main.StatusText.Should().Contain("sample-device.eds").And.Contain("U+0001");
    }

    [Fact]
    public async Task Objects_that_a_save_would_not_keep_are_not_pasted()
    {
        Harness harness = await OpenAsync("pdo-drive.eds");
        await CopyAsync(harness, "0x6060");
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        harness.Document.Document.ObjectDictionary.Objects[0x1017].ParameterName = "a\u0001b";

        await harness.Main.PasteObjectsCommand.ExecuteAsync(null);

        harness.Document.Document.ObjectDictionary.Objects.Should().NotContainKey(0x6060);
        harness.Main.StatusText.Should().Be(harness.Localizer.Format("Status_NoneTakenOver", "sample-device.eds"));
    }

    [Fact]
    public async Task Objects_that_do_not_fit_the_format_of_the_file_are_reported()
    {
        Harness harness = await OpenAsync("pdo-drive.eds");
        await CopyAsync(harness, "0x6060");
        harness.Clipboard.Objects = harness.Clipboard.Objects!.Replace("[6060]\r\nParameterName=", "[6060]\r\nParameterName=\u0001", StringComparison.Ordinal)
            .Replace("[6060]\nParameterName=", "[6060]\nParameterName=\u0001", StringComparison.Ordinal);
        await harness.Main.OpenFileAsync(Harness.TestFile("convert-device.xdd"));

        await harness.Main.PasteObjectsCommand.ExecuteAsync(null);

        harness.Document.IsModified.Should().BeFalse();
        harness.Main.StatusText.Should().Contain("pdo-drive.eds");
    }

    [Fact]
    public async Task Without_a_free_place_the_form_suggests_none()
    {
        Harness harness = await OpenAsync();
        harness.Main.AddObjectCommand.Execute(null);
        harness.Document.StructureForm!.Name = "Last";
        harness.Document.HasTypedText.Should().BeTrue();
        harness.Document.StructureForm.IndexText = "FFFF";
        harness.Document.HasTypedText.Should().BeTrue();
        harness.Document.StructureForm.SubmitCommand.Execute(null);
        await harness.Main.CopyObjectsCommand.ExecuteAsync(null);

        await harness.Main.PasteObjectsCommand.ExecuteAsync(null);

        harness.Document.StructureForm!.IndexText.Should().BeEmpty();
    }

    [Fact]
    public async Task An_index_that_only_the_text_of_the_file_uses_is_refused()
    {
        Harness harness = await OpenAsync();
        harness.Document.Document.DataSheet!.AdditionalSections["2200"] = [];
        await CopyAsync(harness, "0x1017");
        await harness.Main.PasteObjectsCommand.ExecuteAsync(null);

        harness.Document.StructureForm!.IndexText = "2200";
        harness.Document.StructureForm.SubmitCommand.Execute(null);

        harness.Document.StructureForm.ErrorText.Should().Be(harness.Localizer["Form_Error_IndexInFile"]);
    }

    [Fact]
    public async Task Typing_a_value_closes_the_form()
    {
        Harness harness = await OpenAsync("sample-node.dcf");
        await CopyAsync(harness, "0x1017", "0x2000");
        await harness.Main.PasteObjectsCommand.ExecuteAsync(null);
        harness.Document.HasStructureForm.Should().BeTrue();

        harness.Document.MultiSelection.Value.BeginEdit();

        harness.Document.HasStructureForm.Should().BeFalse("a text box is open, and only one thing is asked at a time");
    }

    [Fact]
    public async Task Another_page_in_front_takes_copying_pasting_and_replacing_away()
    {
        Harness harness = await OpenAsync();
        harness.Document.GoTo(0x1017, null);
        harness.Main.ReplaceCommand.Execute(null);
        harness.Main.ShowReplacePage.Should().BeTrue();
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        harness.Main.ShowReplacePage.Should().BeFalse();
        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        ReplaceViewModel page = harness.Main.ReplaceForm!;

        await harness.Main.CopyObjectsCommand.ExecuteAsync(null);
        await harness.Main.PasteObjectsCommand.ExecuteAsync(null);
        harness.Main.ReplaceCommand.Execute(null);

        harness.Clipboard.Copied.Should().BeEmpty();
        harness.Main.ReplaceForm.Should().BeSameAs(page);

        page.CancelCommand.Execute(null);
        harness.Main.OpenPaletteCommand.Execute(null);
        harness.Main.ReplaceCommand.Execute(null);
        harness.Main.ReplaceForm.Should().BeNull("the palette is in front");
    }

    [Fact]
    public async Task A_document_nobody_listens_to_can_still_be_asked()
    {
        var clipboard = new FakeClipboard();
        var documents = new EdsDcfStudio.Core.Documents.DeviceDocumentService();
        Harness harness = await OpenAsync();
        var document = new DocumentViewModel(harness.Document.Document, documents, harness.Localizer, clipboard);
        await document.PasteObjectsAsync();
        await document.PasteObjectsAsync();
        document.HasStructureForm.Should().BeFalse();
    }

    [Fact]
    public async Task A_copied_DEFTYPE_is_asked_for_an_index_among_the_data_types()
    {
        Harness harness = await OpenAsync();
        harness.Main.AddObjectCommand.Execute(null);
        StructureFormViewModel form = harness.Document.StructureForm!;
        (form.SelectedObjectType, form.IndexText, form.Name) = ("DEFTYPE", "40", "Own type");
        form.SubmitCommand.Execute(null);
        await harness.Main.CopyObjectsCommand.ExecuteAsync(null);

        await harness.Main.PasteObjectsCommand.ExecuteAsync(null);
        form = harness.Document.StructureForm!;
        form.IndexText.Should().Be("0x0041");
        form.IndexPlaceholder.Should().Be("Hexadecimal, 0001 to 025F");
        form.IndexText = "2100";
        form.SubmitCommand.Execute(null);
        form.ErrorText.Should().Be("The index of a DEFTYPE must be from 0x0001 to 0x025F.");

        form.IndexText = "0x0041";
        form.SubmitCommand.Execute(null);

        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x0041");
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        await harness.Main.PasteObjectsCommand.ExecuteAsync(null);
        harness.Document.Document.ObjectDictionary.Objects.Should().ContainKey(0x0040, "it is free in the other file");
    }
}

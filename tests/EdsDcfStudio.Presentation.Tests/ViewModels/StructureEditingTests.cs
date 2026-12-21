using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Adding, duplicating and removing objects and sub-objects, with undo and redo.</summary>
public sealed class StructureEditingTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    private async Task<Harness> OpenAsync(string testFile = "sample-device.eds")
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(_files.Copy(testFile));
        return harness;
    }

    private static ObjectEntryViewModel Select(Harness harness, ushort index, byte? subIndex = null)
    {
        harness.Document.GoTo(index, subIndex).Should().BeTrue();
        return harness.Document.SelectedEntry!;
    }

    private static string? Selected(Harness harness) => harness.Document.SelectedEntry?.FullAddress;

    private static StructureFormViewModel AddObjectForm(Harness harness, string index, string name, string type = "VAR")
    {
        harness.Main.AddObjectCommand.Execute(null);
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.IndexText = index;
        form.Name = name;
        form.SelectedObjectType = type;
        return form;
    }

    private static string[] TreeObjects(Harness harness)
        => [.. harness.Document.Areas.OfType<ObjectAreaViewModel>().SelectMany(a => a.Children.OfType<ObjectEntryViewModel>()).Select(e => e.IndexText)];

    [Fact]
    public async Task Adding_an_object_selects_it_and_can_be_taken_back_and_made_again()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel before = Select(harness, 0x1017);
        int count = harness.Document.ObjectCount;
        StructureFormViewModel form = AddObjectForm(harness, "0x2001", " Speed ");
        form.SelectedDataType = "INTEGER16";

        form.SubmitCommand.Execute(null);

        harness.Document.StructureForm.Should().BeNull();
        ObjectEntryViewModel added = harness.Document.SelectedEntry!;
        added.FullAddress.Should().Be("0x2001");
        added.Name.Should().Be("Speed");
        added.DataType.Should().Be("INTEGER16");
        added.Access.Should().Be("rw");
        added.PdoMapping.Should().BeFalse();
        harness.Document.ObjectCount.Should().Be(count + 1);
        harness.Document.Rows.Should().Contain(added);
        TreeObjects(harness).Should().Contain("0x2001");
        harness.Document.IsModified.Should().BeTrue();
        harness.Main.CanSave.Should().BeTrue();
        harness.Main.UndoText.Should().Be("Undo: Add object 0x2001");

        harness.Main.UndoCommand.Execute(null);

        TreeObjects(harness).Should().NotContain("0x2001");
        harness.Document.Entries.Should().NotContain(added);
        harness.Document.ObjectCount.Should().Be(count);
        harness.Document.SelectedEntry.Should().BeSameAs(before);
        harness.Document.IsModified.Should().BeFalse();

        harness.Main.RedoCommand.Execute(null);

        harness.Document.SelectedEntry.Should().BeSameAs(added, "the changes of the history hold on to it");
    }

    [Theory]
    [InlineData("", "n", "Enter a hexadecimal index, for example 2000 or 0x2000.")]
    [InlineData("xyz", "n", "Enter a hexadecimal index, for example 2000 or 0x2000.")]
    [InlineData("FFF", "n", "The index must be from 0x1000 to 0xFFFF.")]
    [InlineData("1017", "n", "There is an object at this index already.")]
    [InlineData("2001", "  ", "The name must not be empty.")]
    public async Task Input_that_cannot_be_used_keeps_the_form_open_with_a_message(string index, string name, string message)
    {
        Harness harness = await OpenAsync();
        StructureFormViewModel form = AddObjectForm(harness, index, name);

        form.SubmitCommand.Execute(null);

        harness.Document.StructureForm.Should().BeSameAs(form);
        form.ErrorText.Should().Be(message);
        harness.Document.History.CanUndo.Should().BeFalse();

        harness.Localizer.SetLanguage("de");

        form.ErrorText.Should().NotBe(message).And.NotBeEmpty();
        form.Title.Should().Be("Objekt hinzufügen");

        form.CancelCommand.Execute(null);

        harness.Document.StructureForm.Should().BeNull();
    }

    [Fact]
    public async Task A_new_array_gets_elements_of_the_data_type_of_the_first()
    {
        Harness harness = await OpenAsync();
        AddObjectForm(harness, "6100", "Speeds", "ARRAY").SubmitCommand.Execute(null);
        ObjectEntryViewModel array = harness.Document.SelectedEntry!;
        array.Children.Should().ContainSingle();

        harness.Main.AddSubObjectCommand.Execute(null);
        StructureFormViewModel first = harness.Document.StructureForm!;
        first.Title.Should().Be("Add sub-object to 0x6100");
        first.CanChooseDataType.Should().BeTrue();
        first.ShowIndex.Should().BeFalse();
        first.Name = "Speed 1";
        first.SelectedDataType = "INTEGER16";
        first.SubmitCommand.Execute(null);

        Selected(harness).Should().Be("0x6100:01");
        harness.Document.SelectedEntry!.Parent.Should().BeSameAs(array);
        array.Children.OfType<ObjectEntryViewModel>().First().DefaultValue.Should().Be("1");

        // From a sub-object the same command adds to its object.
        harness.Main.AddSubObjectCommand.Execute(null);
        StructureFormViewModel second = harness.Document.StructureForm!;
        second.CanChooseDataType.Should().BeFalse();
        second.SelectedDataType.Should().Be("INTEGER16");
        second.Name = "Speed 2";
        second.SubmitCommand.Execute(null);

        Selected(harness).Should().Be("0x6100:02");
        harness.Main.UndoText.Should().Be("Undo: Add sub-object 0x6100:02");

        harness.Main.UndoCommand.Execute(null);

        Selected(harness).Should().Be("0x6100:01");
        array.Children.Should().HaveCount(2);
        array.Children.OfType<ObjectEntryViewModel>().First().DefaultValue.Should().Be("1");
    }

    [Fact]
    public async Task Duplicating_copies_the_object_with_its_sub_objects()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel identity = Select(harness, 0x1018);

        identity.DuplicateCommand.Execute(null);
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.Title.Should().Be("Duplicate 0x1018");
        form.ShowName.Should().BeFalse();
        form.ShowDataType.Should().BeFalse();
        form.IndexText = "2018";
        form.SubmitCommand.Execute(null);

        ObjectEntryViewModel copy = harness.Document.SelectedEntry!;
        copy.FullAddress.Should().Be("0x2018");
        copy.Name.Should().Be(identity.Name);
        copy.Children.Should().HaveCount(identity.Children.Count);
        harness.Main.UndoText.Should().Be("Undo: Duplicate 0x1018 to 0x2018");

        harness.Document.Undo();

        harness.Document.SelectedEntry.Should().BeSameAs(identity);
        TreeObjects(harness).Should().NotContain("0x2018");
    }

    [Fact]
    public async Task Removing_an_object_selects_the_next_one_and_undo_brings_it_back()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel removed = Select(harness, 0x1017);
        string[] tree = TreeObjects(harness);

        harness.Main.RemoveEntryCommand.Execute(null);

        TreeObjects(harness).Should().Equal(tree.Where(i => i != "0x1017"));
        Selected(harness).Should().Be(tree[Array.IndexOf(tree, "0x1017") + 1]);
        harness.Main.UndoText.Should().Be("Undo: Remove object 0x1017");

        harness.Document.Undo();

        TreeObjects(harness).Should().Equal(tree);
        harness.Document.SelectedEntry.Should().BeSameAs(removed);

        harness.Document.Redo();

        TreeObjects(harness).Should().NotContain("0x1017");
    }

    [Fact]
    public async Task Removing_the_last_object_selects_the_one_before()
    {
        Harness harness = await OpenAsync();
        string[] tree = TreeObjects(harness);
        harness.Document.GoTo(Convert.ToUInt16(tree[^1], 16), null).Should().BeTrue();

        harness.Main.RemoveEntryCommand.Execute(null);

        Selected(harness).Should().Be(tree[^2]);
    }

    [Fact]
    public async Task In_the_table_the_next_row_is_selected_as_the_table_sorts_them()
    {
        Harness harness = await OpenAsync();
        harness.Document.IsTableView = true;
        harness.Document.SortBy(ObjectTableColumn.Name);
        Select(harness, 0x1017);
        ObjectEntryViewModel next = harness.Document.Rows.SkipWhile(e => e.Index != 0x1017).First(e => e.Index != 0x1017);

        harness.Main.RemoveEntryCommand.Execute(null);

        harness.Document.SelectedEntry.Should().BeSameAs(next);
    }

    [Fact]
    public async Task A_sub_object_is_removed_and_sub_index_0_is_not()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel zero = Select(harness, 0x1018, 0);
        zero.CanRemove.Should().BeFalse();
        harness.Main.RemoveEntryCommand.CanExecute(null).Should().BeFalse();

        ObjectEntryViewModel one = Select(harness, 0x1018, 1);
        harness.Main.RemoveEntryCommand.CanExecute(null).Should().BeTrue();
        harness.Main.RemoveEntryCommand.Execute(null);

        Selected(harness).Should().Be("0x1018:02");
        harness.Main.UndoText.Should().Be("Undo: Remove sub-object 0x1018:01");

        harness.Main.RemoveEntryCommand.Execute(null);

        Selected(harness).Should().Be("0x1018:00");
        zero.DefaultValue.Should().Be("0", "it followed the highest sub-index from 2 on");

        harness.Document.Undo();
        harness.Document.Undo();

        harness.Document.SelectedEntry.Should().BeSameAs(one);
        zero.DefaultValue.Should().Be("2");
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task A_value_edit_stays_undoable_after_its_object_was_removed_and_brought_back()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        entry.DefaultValueField.BeginEdit();
        entry.DefaultValueField.EditText = "5";
        entry.DefaultValueField.Commit();
        harness.Main.RemoveEntryCommand.Execute(null);

        harness.Document.Undo();
        harness.Document.Undo();

        harness.Document.SelectedEntry.Should().BeSameAs(entry);
        entry.DefaultValue.Should().Be("0");
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task Typed_text_is_applied_first_and_invalid_text_stops_the_action()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        entry.DefaultValueField.BeginEdit();
        entry.DefaultValueField.EditText = "70000";

        harness.Main.RemoveEntryCommand.Execute(null);
        harness.Main.AddObjectCommand.Execute(null);

        harness.Document.StructureForm.Should().BeNull();
        harness.Document.Entries.Should().Contain(entry);
        entry.DefaultValueField.HasError.Should().BeTrue();

        entry.DefaultValueField.EditText = "7";
        harness.Main.RemoveEntryCommand.Execute(null);

        harness.Document.History.Position.Should().Be(2, "the value and the removal");
        harness.Document.Undo();
        entry.DefaultValue.Should().Be("7");
    }

    [Fact]
    public async Task A_text_box_that_opens_closes_the_form_and_so_does_undo()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        harness.Main.AddObjectCommand.Execute(null);

        entry.DefaultValueField.BeginEdit();

        harness.Document.StructureForm.Should().BeNull();
        entry.DefaultValueField.EditText = "3";
        entry.DefaultValueField.Commit();
        harness.Main.AddObjectCommand.Execute(null);
        harness.Document.Undo();

        harness.Document.StructureForm.Should().BeNull();
    }

    [Fact]
    public async Task A_text_box_in_a_card_of_the_overview_closes_the_form_too()
    {
        Harness harness = await OpenAsync();
        harness.Main.AddObjectCommand.Execute(null);
        harness.Document.StructureForm.Should().NotBeNull();

        FileRowViewModel row = harness.Document.Sections.SelectMany(s => s.Rows).First(r => r.HasField);
        row.Field!.BeginEdit();

        harness.Document.StructureForm.Should().BeNull();
        row.Field.IsEditing.Should().BeTrue();
    }

    [Fact]
    public async Task A_new_entry_the_search_would_hide_clears_the_search()
    {
        Harness harness = await OpenAsync();
        harness.Document.SearchText = "Heartbeat";

        AddObjectForm(harness, "2001", "Speed").SubmitCommand.Execute(null);

        harness.Document.SearchText.Should().BeEmpty();
        Selected(harness).Should().Be("0x2001");
    }

    [Fact]
    public async Task The_filter_offers_the_object_types_and_areas_that_occur()
    {
        Harness harness = await OpenAsync();
        ObjectFilterViewModel filter = harness.Document.Filter;
        filter.ObjectTypes.Select(o => o.Key).Should().NotContain("ARRAY");

        AddObjectForm(harness, "A000", "Speeds", "ARRAY").SubmitCommand.Execute(null);

        filter.ObjectTypes.Select(o => o.Key).Should().StartWith("ARRAY");
        filter.Areas.Select(o => o.Key).Should().EndWith("Other");
        filter.Areas[^1].Label.Should().Be(harness.Localizer["Area_Other"]);

        harness.Document.Undo();

        filter.ObjectTypes.Select(o => o.Key).Should().NotContain("ARRAY");
        filter.Areas.Select(o => o.Key).Should().NotContain("Other");
    }

    [Fact]
    public async Task A_collapsed_area_stays_collapsed()
    {
        Harness harness = await OpenAsync();
        Select(harness, 0x2000);
        harness.Document.Areas.OfType<ObjectAreaViewModel>().First().IsExpanded = false;

        harness.Main.RemoveEntryCommand.Execute(null);

        harness.Document.Areas.OfType<ObjectAreaViewModel>().First().IsExpanded.Should().BeFalse();
    }

    [Fact]
    public async Task Added_and_removed_objects_are_saved_and_read_again()
    {
        Harness harness = await OpenAsync();
        AddObjectForm(harness, "2001", "Speed").SubmitCommand.Execute(null);
        Select(harness, 0x1017);
        harness.Main.RemoveEntryCommand.Execute(null);
        string path = harness.Document.Document.FilePath!;

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Document.IsModified.Should().BeFalse();
        var again = new Harness();
        await again.Main.OpenFileAsync(path);
        again.Document.Entries.Select(e => e.FullAddress).Should().Contain("0x2001").And.NotContain("0x1017");

        // The history goes on after the save.
        harness.Document.Undo();
        harness.Document.Entries.Select(e => e.FullAddress).Should().Contain("0x1017");
    }

    [Fact]
    public async Task A_new_document_can_be_changed_and_its_preview_follows()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.CreateCommand.Execute(null);
        harness.Document.ShowSource = true;

        AddObjectForm(harness, "2001", "Speed").SubmitCommand.Execute(null);

        harness.Document.Source!.Lines.Select(l => l.Text).Should().Contain("[2001]");
    }

    [Theory]
    [InlineData("roundtrip/lf.xdd")]
    public async Task A_read_only_document_offers_none_of_it(string file)
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile(file));
        harness.Document.IsReadOnly.Should().BeTrue();
        ObjectEntryViewModel entry = Select(harness, 0x1018);

        harness.Document.CanAddObject.Should().BeFalse();
        (entry.ShowStructureActions || entry.CanAddSubObject || entry.CanDuplicate || entry.CanRemove).Should().BeFalse();
        harness.Main.AddObjectCommand.CanExecute(null).Should().BeFalse();
        harness.Main.AddSubObjectCommand.CanExecute(null).Should().BeFalse();
        harness.Main.DuplicateObjectCommand.CanExecute(null).Should().BeFalse();
        harness.Main.RemoveEntryCommand.CanExecute(null).Should().BeFalse();

        harness.Document.BeginAddObject();
        harness.Document.Run(StructureAction.Remove);

        harness.Document.StructureForm.Should().BeNull();
        harness.Document.History.CanUndo.Should().BeFalse();
        harness.Main.Palette.Open();
        harness.Main.Palette.Query = "object";
        harness.Main.Palette.Results.Select(r => r.Title).Should().NotContain("Add object…");
    }

    [Fact]
    public async Task The_palette_offers_what_the_selection_allows()
    {
        Harness harness = await OpenAsync();
        Select(harness, 0x1018);

        harness.Main.Palette.Open();
        harness.Main.Palette.Query = "sub-object";
        harness.Main.Palette.Results.Select(r => r.Title).Should().Contain("Add sub-object…");
        harness.Main.Palette.Query = "Remove";
        harness.Main.Palette.Results.Single(r => r.Title == "Remove").Shortcut.Should().Be(ShortcutText.Remove());

        harness.Main.Palette.Run(harness.Main.Palette.Results.Single(r => r.Title == "Remove"));

        harness.Document.Entries.Should().NotContain(e => e.Index == 0x1018);
    }
}

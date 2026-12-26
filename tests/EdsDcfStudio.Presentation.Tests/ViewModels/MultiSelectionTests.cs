using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Several rows of the table selected: what the inspector shows, and setting access type and PDO mapping for all of them.</summary>
public sealed class MultiSelectionTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    // 0x1017 is rw and not mapped, 0x6000 ro and mapped, 0x6040 rww and mapped; 0x1018 is a RECORD.
    private static async Task<Harness> OpenAsync(string testFile = "sample-device.eds", Harness? harness = null, string? path = null)
    {
        harness ??= new Harness();
        await harness.Main.OpenFileAsync(path ?? Harness.TestFile(testFile));
        harness.Document.IsTableView = true;
        return harness;
    }

    private static ObjectEntryViewModel Row(Harness harness, string address)
        => harness.Document.Rows.Single(r => r.FullAddress == address);

    private static void Select(Harness harness, params string[] addresses)
        => harness.Document.SelectRows(addresses.Select(a => Row(harness, a)).ToArray());

    private static string[] Selected(Harness harness) => [.. harness.Document.SelectedRows.Select(r => r.FullAddress)];

    private static CanOpenObject Object(Harness harness, ushort index) => harness.Document.Document.ObjectDictionary.Objects[index];

    [Fact]
    public async Task The_last_row_selected_is_the_primary_entry_and_the_rows_keep_the_order_of_the_table()
    {
        Harness harness = await OpenAsync();

        Select(harness, "0x6040", "0x1017");

        Selected(harness).Should().Equal("0x1017", "0x6040");
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1017");
        harness.Document.HasMultiSelection.Should().BeTrue();
        harness.Document.ShowDetails.Should().BeFalse();
        harness.Document.MultiSelection.Heading.Should().Be("2 objects selected");

        harness.Localizer.SetLanguage("de");
        harness.Document.MultiSelection.Heading.Should().Be("2 Objekte ausgewählt");
    }

    [Fact]
    public async Task The_card_shows_what_the_rows_have_in_common_and_mixed_otherwise()
    {
        Harness harness = await OpenAsync();
        MultiSelectionViewModel card = harness.Document.MultiSelection;

        Select(harness, "0x6000", "0x6040");
        card.SelectedAccess.Should().BeNull("ro and rww differ");
        card.PdoMapping.Should().BeTrue();
        card.HasAppliesText.Should().BeFalse();

        Select(harness, "0x1000", "0x6000");
        card.SelectedAccess.Should().Be("ro");
        card.PdoMapping.Should().BeNull("one is mapped, one is not");

        Select(harness, "0x1000", "0x1017");
        card.PdoMapping.Should().BeFalse();
    }

    [Fact]
    public async Task Setting_the_access_type_is_one_change_that_undo_takes_back_value_by_value()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1017", "0x6000", "0x6040");

        harness.Document.MultiSelection.SelectedAccess = "const";

        new[] { Object(harness, 0x1017), Object(harness, 0x6000), Object(harness, 0x6040) }
            .Should().OnlyContain(o => o.AccessType == AccessType.Constant);
        harness.Document.History.Position.Should().Be(1);
        harness.Main.UndoText.Should().Contain("Set access type of 3 objects");
        harness.Document.MultiSelection.SelectedAccess.Should().Be("const");
        Selected(harness).Should().HaveCount(3);

        harness.Document.Undo();

        Object(harness, 0x1017).AccessType.Should().Be(AccessType.ReadWrite);
        Object(harness, 0x6000).AccessType.Should().Be(AccessType.ReadOnly);
        Object(harness, 0x6040).AccessType.Should().Be(AccessType.ReadWriteOutput);
        Row(harness, "0x6040").Access.Should().Be("rww");
        harness.Document.IsModified.Should().BeFalse();
        harness.Document.MultiSelection.SelectedAccess.Should().BeNull();

        harness.Document.Redo();

        Row(harness, "0x1017").Access.Should().Be("const");
        Row(harness, "0x6040").Access.Should().Be("const");
    }

    [Fact]
    public async Task Undo_selects_the_changed_rows_again()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1017", "0x6040");
        harness.Document.SetPdoMappingOfSelectedRows(true);
        harness.Document.SetAccessOfSelectedRows("ro");
        harness.Document.GoTo(0x2000, null);
        Selected(harness).Should().Equal("0x2000");

        harness.Document.Undo();

        Selected(harness).Should().Equal("0x1017", "0x6040");
    }

    [Fact]
    public async Task A_mixed_pdo_mapping_is_switched_on_and_a_common_one_off()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1017", "0x6000", "0x6040");
        MultiSelectionViewModel card = harness.Document.MultiSelection;

        card.TogglePdoMappingCommand.Execute(null);

        card.PdoMapping.Should().BeTrue();
        harness.Document.History.Position.Should().Be(1);
        harness.Main.UndoText.Should().Contain("Change PDOMapping of 0x1017", "one object changed, the others had it");

        card.TogglePdoMappingCommand.Execute(null);

        card.PdoMapping.Should().BeFalse();
        harness.Main.UndoText.Should().Contain("Set PDO mapping of 3 objects");

        harness.Document.Undo();
        harness.Document.Undo();

        Object(harness, 0x1017).PdoMapping.Should().BeFalse();
        Object(harness, 0x6000).PdoMapping.Should().BeTrue();
        Object(harness, 0x6040).PdoMapping.Should().BeTrue();
    }

    [Fact]
    public async Task A_record_header_is_skipped_and_counted_and_its_sub_objects_are_not_touched()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1018", "0x1017");
        harness.Document.MultiSelection.AppliesText.Should().StartWith("Applies to 1 of 2 selected rows.");

        harness.Document.SetAccessOfSelectedRows("const");

        Object(harness, 0x1017).AccessType.Should().Be(AccessType.Constant);
        Object(harness, 0x1018).SubObjects.Values.Should().OnlyContain(s => s.AccessType == AccessType.ReadOnly);

        Select(harness, "0x1018", "0x1018:01");
        harness.Document.SetPdoMappingOfSelectedRows(true);

        Object(harness, 0x1018).SubObjects[1].PdoMapping.Should().BeTrue("a selected sub-object takes the change");
        Object(harness, 0x1018).SubObjects[2].PdoMapping.Should().BeFalse("it was not selected");
    }

    [Fact]
    public async Task Rows_that_have_the_value_already_make_no_history_entry()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1000", "0x6000");

        harness.Document.MultiSelection.SelectedAccess = "ro";
        harness.Document.SetAccessOfSelectedRows("ro");
        harness.Document.MultiSelection.SelectedAccess = null;

        harness.Document.History.CanUndo.Should().BeFalse();
    }

    [Fact]
    public async Task Filtering_and_searching_drop_the_rows_they_hide_and_sorting_keeps_them()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1017", "0x6000", "0x6040");

        harness.Document.SortBy(ObjectTableColumn.Name);
        Selected(harness).Should().Equal("0x6040", "0x1017", "0x6000");
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x6040");

        harness.Document.Filter.AccessTypes.Single(o => o.Key == "rww").IsSelected = false;
        harness.Document.Filter.PdoMappableOnly = true;
        Selected(harness).Should().Equal("0x6040", "0x6000");

        harness.Document.SearchText = "Status";
        Selected(harness).Should().Equal("0x6000");
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x6000", "the primary entry was hidden");
        harness.Document.HasMultiSelection.Should().BeFalse();
        harness.Document.ShowDetails.Should().BeTrue();

        harness.Document.SearchText = string.Empty;
        Selected(harness).Should().Equal("0x6000");
    }

    [Fact]
    public async Task A_change_that_takes_rows_out_of_the_filter_drops_them()
    {
        Harness harness = await OpenAsync();
        harness.Document.Filter.PdoMappableOnly = true;
        Select(harness, "0x6000", "0x6040");

        harness.Document.SetPdoMappingOfSelectedRows(false);

        harness.Document.SelectedRows.Should().BeEmpty();
    }

    [Fact]
    public async Task Changing_the_structure_drops_the_rows_that_are_gone()
    {
        Harness harness = await OpenAsync();
        harness.Document.GoTo(0x1017, null);
        harness.Document.Run(StructureAction.Remove);
        Select(harness, "0x6000", "0x6040");

        harness.Document.Undo();

        Selected(harness).Should().Equal("0x1017");
        harness.Document.Redo();
        harness.Document.SelectedRows.Should().OnlyContain(r => harness.Document.Rows.Contains(r)).And.HaveCount(1);
    }

    [Fact]
    public async Task Going_to_an_entry_selects_it_alone_and_the_tree_keeps_the_rows()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x6000", "0x6040");

        harness.Document.GoTo(0x6040, null);
        Selected(harness).Should().Equal("0x6040");

        Select(harness, "0x6000", "0x6040");
        harness.Document.IsTableView = false;

        Selected(harness).Should().Equal("0x6000", "0x6040");
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x6040");

        Select(harness, "0x1000", "0x6000");
        Selected(harness).Should().Equal("0x1000", "0x6000");
    }

    [Fact]
    public async Task A_source_line_of_the_primary_entry_ends_the_selection_of_several_rows()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.ShowSource = true;
        Select(harness, "0x1017", "0x6040");
        int heading = document.Source!.Lines.ToList().FindIndex(l => l.Text == "[6040]");

        document.Source.SelectedLine = document.Source.Lines[heading + 1];

        Selected(harness).Should().Equal("0x6040");
        document.HasMultiSelection.Should().BeFalse();
    }

    [Fact]
    public async Task A_text_applied_by_selecting_more_rows_that_takes_a_row_out_of_the_search_leaves_it_out()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.SearchText = "e";
        ObjectEntryViewModel renamed = Row(harness, "0x1017");
        ObjectEntryViewModel other = Row(harness, "0x1018");
        Select(harness, "0x1017");
        ObjectFieldViewModel field = renamed.NameField;
        field.BeginEdit();
        field.EditText = "XYZ";

        document.SelectRows([other, renamed]);

        Object(harness, 0x1017).ParameterName.Should().Be("XYZ");
        document.Rows.Should().NotContain(r => r.Index == 0x1017 && r.SubIndex == null);
        document.SelectedRows.Should().OnlyContain(r => document.Rows.Contains(r));
    }

    [Fact]
    public async Task Commands_that_need_one_entry_are_off_while_several_rows_are_selected()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1017", "0x6040");
        ObjectEntryViewModel entry = harness.Document.SelectedEntry!;

        harness.Main.RemoveEntryCommand.CanExecute(null).Should().BeTrue();
        harness.Main.DuplicateObjectCommand.CanExecute(null).Should().BeTrue();
        harness.Main.MoveEntryCommand.CanExecute(null).Should().BeTrue();
        harness.Main.ExpandObjectCommand.CanExecute(null).Should().BeFalse();
        harness.Main.AddSubObjectCommand.CanExecute(null).Should().BeFalse();
        harness.Main.AddObjectCommand.CanExecute(null).Should().BeTrue("it acts on no selected row");
        harness.Main.EditSelectedCommand.CanExecute(null).Should().BeTrue("it asks for the names of all of them");
        entry.CanRemove.Should().BeTrue();
        entry.CanRename.Should().BeTrue();
        entry.CanAddSubObject.Should().BeFalse();
        Row(harness, "0x6000").CanRemove.Should().BeTrue("a row outside the selection");
        harness.Document.BeginEditSelected().Should().BeNull();

        harness.Document.GoTo(0x6040, null);

        harness.Main.RemoveEntryCommand.CanExecute(null).Should().BeTrue();
        harness.Main.EditSelectedCommand.CanExecute(null).Should().BeTrue();
        entry.CanRename.Should().BeFalse("the name of a single entry is edited in place");
        entry.ShowStructureActions.Should().BeTrue();
    }

    [Fact]
    public async Task Selecting_more_rows_closes_an_open_text_box_applying_a_valid_text_and_dropping_an_invalid_one()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1017");
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = "70000";

        Select(harness, "0x6000", "0x1017");

        field.IsEditing.Should().BeFalse("the details are hidden and an error there could not be seen");
        harness.Document.History.CanUndo.Should().BeFalse();
        harness.Document.SetAccessOfSelectedRows("const");
        Object(harness, 0x6000).AccessType.Should().Be(AccessType.Constant);

        Select(harness, "0x1017");
        field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = "5";
        Select(harness, "0x6000", "0x1017");

        field.IsEditing.Should().BeFalse();
        Object(harness, 0x1017).DefaultValue.Should().Be("5");
    }

    [Fact]
    public async Task Copying_the_address_of_a_selected_row_copies_all_selected_addresses()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x6040", "0x1018:01");

        await harness.Document.SelectedEntry!.CopyAddressCommand.ExecuteAsync(null);
        harness.Clipboard.Last.Should().Be(string.Join(Environment.NewLine, "0x1018:01", "0x6040"));

        await Row(harness, "0x6000").CopyAddressCommand.ExecuteAsync(null);
        harness.Clipboard.Last.Should().Be("0x6000");
    }

    [Fact]
    public async Task A_locked_document_shows_the_count_only()
    {
        Harness harness = await OpenAsync("roundtrip/lf.xdd");
        harness.Document.SetLocked(true);
        harness.Document.SelectRows(harness.Document.Rows.Take(2));

        harness.Document.MultiSelection.CanChange.Should().BeFalse();
        harness.Document.MultiSelection.HasAppliesText.Should().BeFalse();
        harness.Document.MultiSelection.Heading.Should().Be("2 objects selected");

        harness.Document.SetPdoMappingOfSelectedRows(true);
        harness.Document.SetAccessOfSelectedRows("const");

        harness.Document.History.CanUndo.Should().BeFalse();
    }

    [Fact]
    public async Task An_open_text_box_with_invalid_text_stops_the_change_and_a_valid_one_is_applied_first()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x6000", "0x1017");
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = "70000";

        harness.Document.SetAccessOfSelectedRows("const");

        harness.Document.History.CanUndo.Should().BeFalse();
        field.IsEditing.Should().BeTrue();

        field.EditText = "5";
        harness.Document.SetAccessOfSelectedRows("const");

        harness.Document.History.Position.Should().Be(2, "the typed value, then the access type");
        Object(harness, 0x1017).DefaultValue.Should().Be("5");
        Object(harness, 0x6000).AccessType.Should().Be(AccessType.Constant);
    }

    [Fact]
    public async Task An_open_structure_form_closes()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x6000", "0x1017");
        harness.Document.BeginAddObject();

        harness.Document.SetPdoMappingOfSelectedRows(true);

        harness.Document.HasStructureForm.Should().BeFalse();
    }

    [Fact]
    public async Task Saving_after_a_change_of_several_rows_writes_exactly_their_lines()
    {
        string path = _files.Copy("sample-device.eds");
        Harness harness = await OpenAsync(harness: new Harness(documents: new DeviceDocumentService(new FrozenTime())), path: path);
        string[] before = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);
        Select(harness, "0x1017", "0x6000", "0x6040");
        harness.Document.SetAccessOfSelectedRows("ro");

        await harness.Main.SaveCommand.ExecuteAsync(null);

        string[] after = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);
        after.Should().HaveSameCount(before);
        before.Zip(after)
            .Select((pair, line) => (Line: line, Old: pair.First, New: pair.Second))
            .Where(c => c.Old != c.New)
            .Select(c => (Section: before.Take(c.Line).Last(l => l.StartsWith('[')), c.Old, c.New))
            .Should().Equal(
                ("[FileInfo]", "ModificationTime=10:00AM", FrozenTime.TimeLine),
                ("[FileInfo]", "ModificationDate=12-20-2026", FrozenTime.DateLine),
                ("[1017]", "AccessType=rw", "AccessType=ro"),
                ("[6040]", "AccessType=rww", "AccessType=ro"));
    }
}

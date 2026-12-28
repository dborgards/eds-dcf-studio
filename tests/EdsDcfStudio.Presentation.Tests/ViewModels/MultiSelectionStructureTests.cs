using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Removing, duplicating, moving and renaming several selected objects, in the table and in the tree.</summary>
public sealed class MultiSelectionStructureTests
{
    // Of references.dcf: 0x2000 is an ARRAY with three elements that a TPDO maps, 0x2100 a VAR that
    // links to it; 0x1000, 0x1001 and 0x1018 are mandatory; 0x1017, 0x6000 and 0x6040 are VARs.
    private static async Task<Harness> OpenAsync(string file = "references.dcf", bool table = true)
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile(file));
        harness.Document.IsTableView = table;
        return harness;
    }

    private static ObjectEntryViewModel Entry(Harness harness, string address)
        => harness.Document.Entries.Single(r => r.FullAddress == address);

    private static void Select(Harness harness, params string[] addresses)
        => harness.Document.SelectRows(addresses.Select(a => Entry(harness, a)).ToArray());

    private static string[] Selected(Harness harness) => [.. harness.Document.SelectedRows.Select(r => r.FullAddress)];

    private static bool Has(Harness harness, string address) => harness.Document.Entries.Any(e => e.FullAddress == address);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Several_objects_are_removed_as_one_change_and_come_back_selected(bool table)
    {
        Harness harness = await OpenAsync(table: table);
        DocumentViewModel document = harness.Document;
        Select(harness, "0x2000", "0x2000:01", "0x6000");
        document.MultiSelection.HasRemoveAppliesText.Should().BeFalse("the sub-object goes with its object");

        harness.Main.RemoveEntryCommand.Execute(null);

        Has(harness, "0x2000").Should().BeFalse();
        Has(harness, "0x6000").Should().BeFalse();
        document.History.Position.Should().Be(1);
        harness.Main.UndoText.Should().Contain("Remove 2 objects");
        harness.Main.StatusText.Should().StartWith("Objects removed: 2. Places that still name them:");
        document.HasLeftBehind.Should().BeTrue();
        Selected(harness).Should().Equal("0x6040");

        document.Undo();

        Selected(harness).Should().Equal("0x2000", "0x2000:01", "0x6000");
        harness.Main.StatusText.Should().Be("Objects restored: 2.");
        document.HasLeftBehind.Should().BeFalse();
        document.IsModified.Should().BeFalse();

        document.Redo();
        Has(harness, "0x6000").Should().BeFalse();
    }

    [Fact]
    public async Task Without_a_row_after_them_the_one_before_is_selected_and_without_any_none()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        Select(harness, "0x6000", "0x6040");
        harness.Document.MultiSelection.RemoveCommand.Execute(null);

        Selected(harness).Should().Equal("0x2000");
        harness.Main.StatusText.Should().Be("Objects removed: 2.");

        harness.Document.SelectRows(harness.Document.Rows.ToArray());
        harness.Document.MultiSelection.RemoveCommand.Execute(null);

        harness.Document.Rows.Should().BeEmpty();
        harness.Document.SelectedNode.Should().BeNull();
    }

    [Fact]
    public async Task The_sub_objects_of_a_removed_object_are_not_selected_after_it()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1017", "0x2000");

        harness.Document.Run(StructureAction.Remove);

        Selected(harness).Should().Equal("0x2100");
    }

    [Fact]
    public async Task Undo_goes_to_the_rows_also_when_the_filter_hides_all_of_them()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x6000", "0x6040");
        harness.Document.SetAccessOfSelectedRows("const");
        harness.Document.SearchText = "Identity";

        harness.Document.Undo();

        harness.Document.SearchText.Should().BeEmpty();
        Selected(harness).Should().Equal("0x6000", "0x6040");
    }

    [Fact]
    public async Task Rows_that_cannot_be_removed_stay_and_the_card_says_so()
    {
        Harness harness = await OpenAsync();
        MultiSelectionViewModel card = harness.Document.MultiSelection;
        Select(harness, "0x2000:00", "0x2000:02", "0x6000");
        card.RemoveAppliesText.Should().StartWith("Remove applies to 2 of 3 selected rows.");

        card.RemoveCommand.Execute(null);

        Has(harness, "0x2000:00").Should().BeTrue();
        Has(harness, "0x2000:02").Should().BeFalse();
        Selected(harness).Should().Equal("0x6040");

        Select(harness, "0x2000:00", "0x1018:00");
        card.RemoveCommand.CanExecute(null).Should().BeFalse();
        card.MoveCommand.CanExecute(null).Should().BeFalse();
        card.DuplicateCommand.CanExecute(null).Should().BeFalse();
        harness.Document.Run(StructureAction.Remove);
        harness.Document.History.Position.Should().Be(1);

        Select(harness, "0x1018:01", "0x2000:00");
        card.RemoveCommand.Execute(null);
        Selected(harness).Should().Equal(["0x1018:02"], "a selected row that stays does not count as gone");
    }

    [Fact]
    public async Task Copies_of_several_objects_go_to_a_new_index_at_the_same_distance()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        Select(harness, "0x6000", "0x2100");

        document.MultiSelection.DuplicateCommand.Execute(null);

        StructureFormViewModel form = document.StructureForm!;
        form.Title.Should().Be("Duplicate 2 objects");
        form.IndexLabel.Should().Be("New index of 0x2100; the others keep their distance");
        form.SubmitText.Should().Be("Duplicate");
        form.IndexPlaceholder.Should().Be("Hexadecimal, 1000 to FFFF");
        form.HasWarning.Should().BeFalse();
        form.HasPreview.Should().BeFalse();

        form.IndexText = "2000";
        form.HasPreview.Should().BeFalse();
        form.SubmitCommand.Execute(null);
        form.ErrorText.Should().Be("0x2000: There is an object at this index already.");
        form.IndexText = "x";
        form.ErrorText.Should().StartWith("Enter a hexadecimal index");

        form.IndexText = "2200";
        form.HasError.Should().BeFalse();
        form.PreviewText.Should().Be(string.Join(Environment.NewLine, "0x2100 → 0x2200", "0x6000 → 0x6100"));
        form.SubmitCommand.Execute(null);

        document.StructureForm.Should().BeNull();
        Selected(harness).Should().Equal("0x2200", "0x6100");
        harness.Main.UndoText.Should().Contain("Duplicate 2 objects");

        document.Undo();
        Selected(harness).Should().Equal("0x2100", "0x6000");
        Has(harness, "0x6100").Should().BeFalse();
    }

    [Fact]
    public async Task Sub_objects_are_copied_without_asking()
    {
        Harness harness = await OpenAsync(table: false);
        Select(harness, "0x2000:01", "0x2000:03");

        harness.Main.DuplicateObjectCommand.Execute(null);

        harness.Document.StructureForm.Should().BeNull();
        Selected(harness).Should().Equal("0x2000:04", "0x2000:05");
        Entry(harness, "0x2000:05").Name.Should().Be("Channel 3");
    }

    [Fact]
    public async Task Objects_move_together_with_their_references_and_the_form_says_what_stays()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        Select(harness, "0x1000", "0x2000", "0x2000:01", "0x2100", "0x6000", "0x6040");

        harness.Main.MoveEntryCommand.Execute(null);

        StructureFormViewModel form = document.StructureForm!;
        form.Title.Should().Be("Move 4 objects");
        form.SubmitText.Should().Be("Move");
        form.WarningText.Should().Contain("stay where they are: 1 (0x1000)").And.Contain("will keep the old address");
        form.IndexText = "10";
        form.HasPreview.Should().BeFalse();
        form.IndexText = "0x3000";
        form.PreviewText.Should().Be(string.Join(Environment.NewLine, "0x2000 → 0x3000", "0x2100 → 0x3100", "0x6000 → 0x7000", "…"));
        form.SubmitCommand.Execute(null);

        Selected(harness).Should().Equal("0x3000", "0x3100", "0x7000", "0x7040");
        harness.Main.StatusText.Should().StartWith("Objects moved: 4. References that followed:");
        document.HasLeftBehind.Should().BeTrue();
        harness.Main.UndoText.Should().Contain("Move 4 objects");

        document.Undo();

        harness.Main.StatusText.Should().Be("Objects moved back: 4.");
        document.HasLeftBehind.Should().BeFalse();
        Selected(harness).Should().Equal("0x1000", "0x2000", "0x2000:01", "0x2100", "0x6000", "0x6040");

        document.Redo();
        Selected(harness).Should().Equal("0x3000", "0x3100", "0x7000", "0x7040");
    }

    [Fact]
    public async Task A_reference_that_stays_is_told_although_another_object_took_the_place()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.Document.ObjectDictionary.Objects[0x1FA0].SubObjects[2].DefaultValue = "$NODEID+0x01210000";
        Select(harness, "0x2000", "0x2100");
        document.Run(StructureAction.Move);
        document.StructureForm!.IndexText = "2100";

        document.StructureForm.SubmitCommand.Execute(null);

        Selected(harness).Should().Equal("0x2100", "0x2200");
        document.LeftBehind.Select(r => r.Address).Should().Contain("0x1FA0:02", "it names what was 0x2000 now")
            .And.NotContain("0x1381:02", "that one followed");
        harness.Main.StatusText.Should().EndWith($"{document.LeftBehind.Count}.");

        Select(harness, "0x1FA0");
        document.Run(StructureAction.Move);
        document.StructureForm!.IndexText = "1FA1";
        document.StructureForm.SubmitCommand.Execute(null);
        document.LeftBehind.Select(r => r.Address).Should().Contain("0x1FA1:02", "its holder may move on");
        Select(harness, "0x6000");
        document.Run(StructureAction.Remove);
        document.LeftBehind.Select(r => r.Address).Should().Contain("0x1FA1:02");

        document.Undo();
        document.Undo();
        document.LeftBehind.Select(r => r.Address).Should().Contain("0x1FA0:02");
        document.Undo();
        document.HasLeftBehind.Should().BeFalse();
    }

    [Fact]
    public async Task The_card_says_which_rows_are_not_copied()
    {
        Harness harness = await OpenAsync();
        MultiSelectionViewModel card = harness.Document.MultiSelection;
        Select(harness, "0x2000:00", "0x2000:01", "0x2000:02");
        card.HasDuplicateAppliesText.Should().BeTrue();
        card.DuplicateAppliesText.Should().StartWith("Duplicate applies to 2 of 3 selected rows.");

        Select(harness, "0x2000", "0x2000:00", "0x6000");
        card.HasDuplicateAppliesText.Should().BeFalse("sub-index 0 goes with its object");
        Select(harness, "0x2000:00", "0x1018:00");
        card.HasDuplicateAppliesText.Should().BeFalse("the button is off");
    }

    [Fact]
    public async Task Objects_that_all_move_and_leave_nothing_behind_need_no_warning()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        Select(harness, "0x6000", "0x6040");
        harness.Document.Run(StructureAction.Move);
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.HasWarning.Should().BeFalse();

        form.SubmitCommand.Execute(null);
        form.HasError.Should().BeTrue();
        form.IndexText = "6040";
        form.SubmitCommand.Execute(null);

        Selected(harness).Should().Equal("0x6040", "0x6080");
        harness.Document.HasLeftBehind.Should().BeFalse();
    }

    [Fact]
    public async Task Sub_objects_of_one_object_move_to_other_sub_indices()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        Select(harness, "0x2000:02", "0x2000:03");
        document.MultiSelection.MoveCommand.Execute(null);
        StructureFormViewModel form = document.StructureForm!;
        form.IndexLabel.Should().Be("New sub-index of 0x2000:02; the others keep their distance");
        form.IndexPlaceholder.Should().Be("Hexadecimal, 01 to FE");

        form.IndexText = "1";
        form.HasPreview.Should().BeFalse();
        form.SubmitCommand.Execute(null);
        form.ErrorText.Should().Be("0x01: There is a sub-object at this sub-index already.");
        form.IndexText = "";
        form.ErrorText.Should().StartWith("Enter a hexadecimal sub-index");

        form.IndexText = "3";
        form.PreviewText.Should().Be(string.Join(Environment.NewLine, "0x2000:02 → 0x2000:03", "0x2000:03 → 0x2000:04"));
        form.SubmitCommand.Execute(null);

        Selected(harness).Should().Equal("0x2000:03", "0x2000:04");
        Entry(harness, "0x2000:04").Name.Should().Be("Channel 3");
    }

    [Fact]
    public async Task A_pattern_gives_several_objects_their_names()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        Select(harness, "0x2000:01", "0x2000:02", "0x2000:03", "0x2100");

        harness.Main.EditSelectedCommand.Execute(null);

        StructureFormViewModel form = document.StructureForm!;
        form.Title.Should().Be("Rename 4 objects");
        form.SubmitText.Should().Be("Rename");
        form.ShowIndex.Should().BeFalse();
        form.ShowName.Should().BeTrue();
        form.HasNameHint.Should().BeTrue();
        form.NameHint.Should().Be("{name} stands for the current name, {n} for a running number from 1.");
        form.Name.Should().Be("{name}");
        document.HasUnsavedChanges.Should().BeFalse("nothing was typed yet");

        form.Name = " ";
        form.SubmitCommand.Execute(null);
        form.ErrorText.Should().Be("0x2000:01: The name must not be empty.");

        form.Name = "Valve {n}: {name}";
        form.HasError.Should().BeFalse();
        form.PreviewText.Should().Be(string.Join(
            Environment.NewLine, "0x2000:01: Valve 1: Channel 1", "0x2000:02: Valve 2: Channel 2", "0x2000:03: Valve 3: Channel 3", "…"));
        harness.Localizer.SetLanguage("de");
        form.NameHint.Should().StartWith("{name} steht für");
        harness.Localizer.SetLanguage("en");
        form.SubmitCommand.Execute(null);

        Entry(harness, "0x2100").Name.Should().Be("Valve 4: Pressure inverted");
        document.StructureForm.Should().BeNull();
        harness.Main.UndoText.Should().Contain("Rename 4 objects");

        document.Undo();
        Entry(harness, "0x2000:01").Name.Should().Be("Channel 1");
        Selected(harness).Should().HaveCount(4);
    }

    [Fact]
    public async Task Names_that_stay_as_they_are_make_no_change()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x6000", "0x6040");
        harness.Document.MultiSelection.RenameCommand.Execute(null);

        harness.Document.StructureForm!.SubmitCommand.Execute(null);

        harness.Document.History.CanUndo.Should().BeFalse();
        harness.Document.StructureForm.Should().BeNull();
    }

    [Fact]
    public async Task The_form_closes_when_other_rows_are_selected()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x6000", "0x6040");
        Entry(harness, "0x6000").RenameCommand.Execute(null);
        harness.Document.StructureForm.Should().NotBeNull();

        Select(harness, "0x6000", "0x2100");

        harness.Document.StructureForm.Should().BeNull();
    }

    [Fact]
    public async Task A_typed_value_that_is_refused_or_hides_the_rows_stops_the_command()
    {
        Harness harness = await OpenAsync("sample-node.dcf");
        DocumentViewModel document = harness.Document;
        Select(harness, "0x1017", "0x2000");
        document.MultiSelection.Value.BeginEdit();
        document.MultiSelection.Value.EditText = "not a number";

        document.Run(StructureAction.Remove);

        document.History.CanUndo.Should().BeFalse();
        Selected(harness).Should().Equal("0x1017", "0x2000");

        document.MultiSelection.Value.EditText = "5";
        document.MultiSelection.Value.Commit();
        document.Filter.ConfiguredOnly = true;
        document.MultiSelection.Value.BeginEdit();
        document.MultiSelection.Value.EditText = "";
        document.Run(StructureAction.Remove);

        document.Rows.Should().BeEmpty("no row has a value any more");
        Has(harness, "0x1017").Should().BeTrue();
        Has(harness, "0x2000").Should().BeTrue();
    }

    [Fact]
    public async Task A_document_that_cannot_be_changed_offers_none_of_it()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x6000", "0x2000:00");

        harness.Document.SetLocked(true);

        harness.Document.Allows(harness.Document.SelectedEntry, StructureAction.Remove).Should().BeFalse();
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        harness.Main.EditSelectedCommand.CanExecute(null).Should().BeFalse("no document shows");
        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        harness.Document.MultiSelection.HasRemoveAppliesText.Should().BeFalse();
        harness.Main.EditSelectedCommand.CanExecute(null).Should().BeFalse();
        Entry(harness, "0x6000").ShowStructureActions.Should().BeFalse();
    }

    [Fact]
    public async Task What_the_text_of_the_file_uses_is_not_overwritten()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        document.Document.Configuration!.AdditionalSections["3000"] = [];
        document.Document.Configuration.AdditionalSections["2000sub5"] = [];
        Select(harness, "0x2100", "0x6000");
        document.Run(StructureAction.Move);
        document.StructureForm!.IndexText = "3000";
        document.HasTypedText.Should().BeTrue();
        document.StructureForm.SubmitCommand.Execute(null);
        document.StructureForm.ErrorText.Should().StartWith("0x3000: The file has sections for this index");

        Select(harness, "0x2000:01", "0x2000:02");
        document.Run(StructureAction.Move);
        document.HasTypedText.Should().BeFalse();
        document.StructureForm.IndexText = "4";
        document.StructureForm.SubmitCommand.Execute(null);
        document.StructureForm.ErrorText.Should().StartWith("0x05: The file has a section for this sub-index");
        document.StructureForm.IndexText = "FE";
        document.StructureForm.ErrorText.Should().StartWith("0xFF: The sub-index must be");
    }

    [Fact]
    public async Task A_name_is_one_line()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x6000", "0x6040");
        harness.Document.Run(StructureAction.Rename);
        StructureFormViewModel form = harness.Document.StructureForm!;
        harness.Document.HasTypedText.Should().BeFalse("the form opens with a name in it");

        form.Name = "{name}\nand more";
        harness.Document.HasTypedText.Should().BeTrue();
        form.SubmitCommand.Execute(null);

        form.ErrorText.Should().Be("0x6000: The value must be on one line.");
    }

    [Fact]
    public async Task An_entry_without_a_document_offers_no_new_name()
    {
        Harness harness = await OpenAsync();
        var entry = new ObjectEntryViewModel(Entry(harness, "0x6000").Model, new ObjectEntryContext(harness.Localizer, null!, () => null)
        {
            CopyObjects = _ => Task.CompletedTask,
            PasteObjects = () => Task.CompletedTask,
        });

        entry.CanRename.Should().BeFalse();
        entry.RenameCommand.Execute(null);

        harness.Document.StructureForm.Should().BeNull();
    }

    [Fact]
    public async Task The_tree_selects_ranges_of_what_it_shows()
    {
        Harness harness = await OpenAsync(table: false);
        DocumentViewModel document = harness.Document;
        ObjectEntryViewModel array = Entry(harness, "0x2000");
        array.IsExpanded = false;

        document.SelectTreeRange(array, Entry(harness, "0x6000"));
        Selected(harness).Should().Equal("0x2000", "0x2100", "0x6000");
        document.SelectedEntry!.FullAddress.Should().Be("0x6000");

        array.IsExpanded = true;
        document.SelectTreeRange(Entry(harness, "0x2100"), Entry(harness, "0x2000:02"));
        Selected(harness).Should().Equal("0x2000:02", "0x2000:03", "0x2100");

        document.TreeRowBeside(array, 1)!.FullAddress.Should().Be("0x2000:00");
        document.TreeRowBeside(Entry(harness, "0x2100"), -1)!.FullAddress.Should().Be("0x2000:03");
        document.TreeRowBeside(Entry(harness, "0x6040"), 1).Should().BeNull();

        document.SelectTreeRange(null, array);
        Selected(harness).Should().Equal("0x2000");

        ObjectEntryViewModel hidden = Entry(harness, "0x1018:01");
        hidden.Parent!.IsExpanded = false;
        document.SelectTreeRange(hidden, array);
        Selected(harness).Should().Equal("0x2000");
        document.SelectTreeRange(array, hidden);
        Selected(harness).Should().Equal("0x1018:01");
        hidden.Parent.IsExpanded.Should().BeTrue("what is selected is shown");
    }

    [Fact]
    public async Task Rows_are_added_and_taken_out_one_by_one_and_all_at_once()
    {
        Harness harness = await OpenAsync(table: false);
        DocumentViewModel document = harness.Document;
        Select(harness, "0x6000");

        document.ToggleRow(Entry(harness, "0x2100"));
        Selected(harness).Should().Equal("0x2100", "0x6000");
        document.SelectedEntry!.FullAddress.Should().Be("0x2100");

        document.ToggleRow(Entry(harness, "0x2100"));
        document.ToggleRow(Entry(harness, "0x6000"));
        Selected(harness).Should().Equal(["0x6000"], "the last one stays");

        foreach (ObjectAreaViewModel area in document.Areas.OfType<ObjectAreaViewModel>().Skip(1))
        {
            area.IsExpanded = false;
        }

        document.SelectWholeTree();
        document.SelectedRows.Should().NotBeEmpty().And.OnlyContain(r => r.Index < 0x2000);
    }

    [Fact]
    public async Task Folding_takes_only_what_it_hides_out_of_the_selection()
    {
        Harness harness = await OpenAsync(table: false);
        DocumentViewModel document = harness.Document;
        Select(harness, "0x2000:01", "0x2100", "0x2000:02");

        Entry(harness, "0x1018").IsExpanded = false;
        Selected(harness).Should().HaveCount(3);

        Entry(harness, "0x2000").IsExpanded = false;

        Selected(harness).Should().Equal("0x2100");
        document.SelectedEntry!.FullAddress.Should().Be("0x2100");

        document.Areas.OfType<ObjectAreaViewModel>().Single(a => a.Children.Contains(document.SelectedEntry)).IsExpanded = false;
        document.SelectedNode.Should().BeNull();
        document.SelectedRows.Should().BeEmpty();
    }

    [Fact]
    public async Task The_tree_unfolds_for_the_rows_it_takes_over_from_the_table()
    {
        Harness harness = await OpenAsync(table: false);
        Entry(harness, "0x2000").IsExpanded = false;
        Entry(harness, "0x1018").IsExpanded = false;
        harness.Document.IsTableView = true;
        Select(harness, "0x1018:01", "0x2000:01");

        harness.Document.IsTableView = false;

        Selected(harness).Should().Equal("0x1018:01", "0x2000:01");
        Entry(harness, "0x1018").IsExpanded.Should().BeTrue();
        Entry(harness, "0x2000").IsExpanded.Should().BeTrue();
    }
}

using EdsDcfNet.Models;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>What the search, the filter, a view or a folded node hides is not selected, so no command acts on it.</summary>
public sealed class HiddenSelectionTests
{
    private static async Task<Harness> OpenAsync(bool table = true)
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        harness.Document.IsTableView = table;
        return harness;
    }

    private static ObjectEntryViewModel Entry(Harness harness, string address)
        => harness.Document.Entries.Single(e => e.FullAddress == address);

    private static CanOpenObject Identity(Harness harness) => harness.Document.Document.ObjectDictionary.Objects[0x1018];

    private static void AssertNothingToActOn(Harness harness, ObjectEntryViewModel hidden)
    {
        DocumentViewModel document = harness.Document;
        document.SelectedEntry.Should().BeNull();
        document.SelectedRows.Should().BeEmpty();
        document.ShowDetails.Should().BeFalse();
        harness.Main.RemoveEntryCommand.CanExecute(null).Should().BeFalse();
        harness.Main.DuplicateObjectCommand.CanExecute(null).Should().BeFalse();
        harness.Main.MoveEntryCommand.CanExecute(null).Should().BeFalse();
        harness.Main.AddSubObjectCommand.CanExecute(null).Should().BeFalse();
        hidden.CanRemove.Should().BeFalse();
        hidden.CanDuplicate.Should().BeFalse();
        hidden.CanMove.Should().BeFalse();
        hidden.CanAddSubObject.Should().BeFalse();

        harness.Main.RemoveEntryCommand.Execute(null);
        harness.Main.EditSelectedCommand.Execute(null);
        hidden.RemoveCommand.Execute(null);
        document.Run(StructureAction.Remove);

        document.BeginEditSelected().Should().BeNull();
        document.IsEditingValue.Should().BeFalse();
        document.History.CanUndo.Should().BeFalse();
    }

    [Fact]
    public async Task An_entry_the_search_hides_in_the_table_cannot_be_removed_or_edited()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel vendor = Entry(harness, "0x1018:01");
        harness.Document.SelectedRow = vendor;

        harness.Document.SearchText = "Product Code";

        harness.Document.Rows.Select(r => r.FullAddress).Should().Equal("0x1018:02");
        AssertNothingToActOn(harness, vendor);
        Identity(harness).SubObjects.Keys.Should().Contain(1);

        harness.Document.SearchText = string.Empty;
        harness.Document.SelectedEntry.Should().BeNull("what was given up does not come back");
    }

    [Fact]
    public async Task An_entry_the_filter_hides_in_the_table_is_given_up()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel heartbeat = Entry(harness, "0x1017");
        harness.Document.SelectedRow = heartbeat;

        harness.Document.Filter.PdoMappableOnly = true;

        AssertNothingToActOn(harness, heartbeat);
    }

    [Fact]
    public async Task Switching_to_a_table_that_does_not_list_the_entry_gives_it_up()
    {
        Harness harness = await OpenAsync(table: false);
        ObjectEntryViewModel vendor = Entry(harness, "0x1018:01");
        harness.Document.SelectedNode = vendor;
        harness.Document.SearchText = "Product Code";
        harness.Document.SelectedEntry.Should().BeSameAs(vendor, "the tree shows all sub-objects of an object it shows");
        harness.Main.RemoveEntryCommand.CanExecute(null).Should().BeTrue();

        harness.Document.IsTableView = true;

        AssertNothingToActOn(harness, vendor);
    }

    [Fact]
    public async Task The_table_takes_no_entry_it_does_not_list()
    {
        Harness harness = await OpenAsync();
        harness.Document.SearchText = "Product Code";

        harness.Document.SelectedRow = Entry(harness, "0x1018:01");

        harness.Document.SelectedEntry.Should().BeNull();
    }

    [Fact]
    public async Task Among_several_rows_a_hidden_primary_entry_makes_way_for_one_that_is_listed()
    {
        Harness harness = await OpenAsync();
        harness.Document.SelectRows([Entry(harness, "0x1018:01"), Entry(harness, "0x1018:02")], Entry(harness, "0x1018:01"));

        harness.Document.SearchText = "Product Code";

        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1018:02");
        harness.Document.SelectedRows.Should().Equal(harness.Document.Rows);
        harness.Main.RemoveEntryCommand.Execute(null);
        Identity(harness).SubObjects.Keys.Should().Contain(1).And.NotContain(2);
    }

    [Fact]
    public async Task An_edit_that_takes_the_entry_out_of_the_search_gives_it_up()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel heartbeat = Entry(harness, "0x1017");
        harness.Document.SearchText = "Heartbeat";
        harness.Document.SelectedRow = heartbeat;
        heartbeat.NameField.BeginEdit();
        heartbeat.NameField.EditText = "Watchdog";

        heartbeat.NameField.Commit();

        harness.Document.SelectedEntry.Should().BeNull();
        harness.Main.RemoveEntryCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task A_command_whose_typed_text_hides_the_entry_does_not_act_on_it()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel heartbeat = Entry(harness, "0x1017");
        harness.Document.SearchText = "Heartbeat";
        harness.Document.SelectedRow = heartbeat;
        heartbeat.NameField.BeginEdit();
        heartbeat.NameField.EditText = "Watchdog";

        harness.Document.Run(StructureAction.Remove);

        harness.Document.Document.ObjectDictionary.Objects.Should().ContainKey(0x1017);
        harness.Document.History.Position.Should().Be(1, "only the name was changed");
        harness.Document.SelectedEntry.Should().BeNull();
    }

    [Fact]
    public async Task The_form_for_an_entry_that_is_folded_away_closes()
    {
        Harness harness = await OpenAsync(table: false);
        ObjectEntryViewModel vendor = Entry(harness, "0x1018:01");
        harness.Document.SelectedNode = vendor;
        harness.Document.Run(StructureAction.Move);
        harness.Document.HasStructureForm.Should().BeTrue();

        vendor.Parent!.IsExpanded = false;

        harness.Document.HasStructureForm.Should().BeFalse();
    }

    [Fact]
    public async Task The_form_for_an_entry_that_is_hidden_closes()
    {
        Harness harness = await OpenAsync();
        harness.Document.SelectedRow = Entry(harness, "0x1018:01");
        harness.Document.Run(StructureAction.Move);
        harness.Document.HasStructureForm.Should().BeTrue();

        harness.Document.SearchText = "Product Code";

        harness.Document.HasStructureForm.Should().BeFalse();
    }

    [Fact]
    public async Task The_form_for_a_new_object_stays_when_the_search_changes()
    {
        Harness harness = await OpenAsync();
        harness.Document.BeginAddObject();

        harness.Document.SearchText = "Product Code";

        harness.Document.HasStructureForm.Should().BeTrue();
    }

    [Fact]
    public async Task Going_to_an_entry_the_table_hides_shows_it_and_selects_it()
    {
        Harness harness = await OpenAsync();
        harness.Document.SearchText = "Product Code";

        harness.Document.GoTo(0x1018, 0x01).Should().BeTrue();

        harness.Document.SearchText.Should().BeEmpty();
        harness.Document.Rows.Should().Contain(harness.Document.SelectedEntry!);
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1018:01");
        harness.Main.RemoveEntryCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task Undo_of_a_change_the_search_hides_shows_the_entry_before_selecting_it()
    {
        Harness harness = await OpenAsync();
        harness.Document.SelectedRow = Entry(harness, "0x1017");
        harness.Document.SelectedEntry!.SelectedAccess = "ro";
        harness.Document.SearchText = "Product Code";
        harness.Document.SelectedEntry.Should().BeNull();

        harness.Document.Undo();

        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1017");
        harness.Document.Rows.Should().Contain(harness.Document.SelectedEntry);
    }

    [Fact]
    public async Task Undo_of_a_change_of_several_rows_selects_only_the_listed_ones()
    {
        Harness harness = await OpenAsync();
        harness.Document.SelectRows([Entry(harness, "0x1017"), Entry(harness, "0x6040")]);
        harness.Document.SetAccessOfSelectedRows("ro");
        harness.Document.SearchText = "Control";

        harness.Document.Undo();

        harness.Document.SelectedRows.Select(r => r.FullAddress).Should().Equal("0x6040");
        harness.Document.Rows.Should().Contain(harness.Document.SelectedEntry!);
    }

    [Fact]
    public async Task The_tree_gives_up_an_entry_whose_object_the_search_hides()
    {
        Harness harness = await OpenAsync(table: false);
        ObjectEntryViewModel vendor = Entry(harness, "0x1018:01");
        harness.Document.SelectedNode = vendor;

        harness.Document.SearchText = "Heartbeat";

        AssertNothingToActOn(harness, vendor);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Folding_away_the_selected_node_in_the_tree_gives_it_up(bool wholeArea)
    {
        Harness harness = await OpenAsync(table: false);
        ObjectEntryViewModel vendor = Entry(harness, "0x1018:01");
        harness.Document.SelectedNode = vendor;
        ObjectTreeNodeViewModel folded = wholeArea
            ? harness.Document.Areas.Single(a => a.Children.Contains(vendor.Parent!))
            : vendor.Parent!;

        folded.IsExpanded = false;

        harness.Document.SelectedEntry.Should().BeNull();
        harness.Main.RemoveEntryCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Folding_another_node_and_the_selected_object_itself_keeps_the_selection()
    {
        Harness harness = await OpenAsync(table: false);
        ObjectEntryViewModel identity = Entry(harness, "0x1018");
        harness.Document.SelectedNode = identity;

        identity.IsExpanded = true;
        identity.IsExpanded = false;
        harness.Document.Areas.First(a => !a.Children.Contains(identity)).IsExpanded = false;

        harness.Document.SelectedEntry.Should().BeSameAs(identity);
    }

    [Fact]
    public async Task Switching_to_the_tree_unfolds_it_down_to_the_selected_row()
    {
        Harness harness = await OpenAsync(table: false);
        ObjectEntryViewModel vendor = Entry(harness, "0x1018:01");
        ObjectTreeNodeViewModel area = harness.Document.Areas.Single(a => a.Children.Contains(vendor.Parent!));
        area.IsExpanded = false;
        harness.Document.IsTableView = true;
        harness.Document.SelectedRow = vendor;

        harness.Document.IsTableView = false;

        area.IsExpanded.Should().BeTrue();
        vendor.Parent!.IsExpanded.Should().BeTrue();
        harness.Document.SelectedEntry.Should().BeSameAs(vendor);
    }
}

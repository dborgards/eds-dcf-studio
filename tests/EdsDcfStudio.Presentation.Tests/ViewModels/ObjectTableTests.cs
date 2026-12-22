using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class ObjectTableTests
{
    private static async Task<Harness> WithNodeAsync()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        return harness;
    }

    private static string[] Addresses(DocumentViewModel document)
        => [.. document.Rows.Select(r => r.IsSubObject ? $"{r.IndexText}:{r.SubIndexText}" : r.IndexText)];

    private static void Choose(IReadOnlyList<FilterOptionViewModel> options, string key)
        => options.Single(o => o.Key == key).IsSelected = true;

    [Fact]
    public async Task The_table_lists_every_object_and_sub_object_in_the_order_of_the_dictionary()
    {
        Harness harness = await WithNodeAsync();

        Addresses(harness.Document).Should().Equal(
            "0x1000", "0x1001", "0x1017", "0x1018", "0x1018:0x00", "0x1018:0x01", "0x1018:0x02", "0x2000", "0x6000", "0x6040");
        harness.Document.RowSummary.Should().Be("10 of 10 entries");
        harness.Document.IsTreeView.Should().BeTrue("the tree is what a document opens with");
        harness.Document.Columns.Select(c => c.Title).Should().Equal(
            "Index", "Sub-index", "Name", "Object type", "Data type", "Access", "PDO mapping", "Default value", "Configured value");
        harness.Document.Columns[0].IsAscending.Should().BeTrue();
    }

    [Fact]
    public async Task Choosing_a_column_sorts_by_it_and_choosing_it_again_turns_the_order_round()
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;
        ObjectTableColumnViewModel name = document.Columns.Single(c => c.Column == ObjectTableColumn.Name);

        name.SortCommand.Execute(null);

        document.Rows.Select(r => r.Name).Should().BeInAscendingOrder(StringComparer.OrdinalIgnoreCase);
        name.IsAscending.Should().BeTrue();
        document.Columns[0].IsAscending.Should().BeFalse("only one column carries the mark");

        name.SortCommand.Execute(null);

        document.Rows.Select(r => r.Name).Should().BeInDescendingOrder(StringComparer.OrdinalIgnoreCase);
        name.IsDescending.Should().BeTrue();
        name.IsAscending.Should().BeFalse();
    }

    [Fact]
    public async Task Rows_that_are_equal_in_the_sorted_column_keep_the_order_of_the_dictionary()
    {
        Harness harness = await WithNodeAsync();

        harness.Document.SortBy(ObjectTableColumn.Access);
        harness.Document.SortBy(ObjectTableColumn.Access);

        // Descending by access: rww, rw, ro, then the record without one.
        Addresses(harness.Document).Should().Equal(
            "0x2000", "0x6040", "0x1017", "0x1000", "0x1001", "0x1018:0x00", "0x1018:0x01", "0x1018:0x02", "0x6000", "0x1018");
    }

    [Fact]
    public async Task The_filter_offers_only_what_the_document_contains()
    {
        Harness harness = await WithNodeAsync();
        ObjectFilterViewModel filter = harness.Document.Filter;

        filter.AccessTypes.Select(o => o.Label).Should().Equal("ro", "rw", "rww");
        filter.ObjectTypes.Select(o => o.Label).Should().Equal("RECORD", "VAR");
        filter.Areas.Select(o => o.Label).Should().Equal("Communication profile", "Manufacturer-specific", "Device profile");
        filter.OffersPdoMapping.Should().BeTrue();
        filter.OffersConfiguredValue.Should().BeTrue("a DCF configures values");
        filter.IsActive.Should().BeFalse();
        filter.ClearCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task A_description_without_configured_values_does_not_offer_to_filter_by_them()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));

        harness.Document.Filter.OffersConfiguredValue.Should().BeFalse();
    }

    [Fact]
    public async Task Choices_of_one_group_widen_each_other_and_the_groups_narrow_each_other()
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;

        Choose(document.Filter.AccessTypes, "rw");
        Choose(document.Filter.AccessTypes, "rww");

        Addresses(document).Should().Equal("0x1017", "0x2000", "0x6040");
        document.RowSummary.Should().Be("3 of 10 entries");
        document.Filter.ActiveCount.Should().Be(2);

        Choose(document.Filter.Areas, "DeviceProfile");

        Addresses(document).Should().Equal("0x6040");

        document.Filter.PdoMappableOnly = true;
        Addresses(document).Should().Equal("0x6040");
        document.Filter.ActiveCount.Should().Be(4);
    }

    [Fact]
    public async Task The_filter_finds_configured_values_and_mappable_entries()
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;

        document.Filter.ConfiguredOnly = true;
        Addresses(document).Should().Equal("0x1017");

        document.Filter.ConfiguredOnly = false;
        document.Filter.PdoMappableOnly = true;
        Addresses(document).Should().Equal("0x1001", "0x2000", "0x6000", "0x6040");
    }

    [Fact]
    public async Task The_tree_shows_an_object_when_it_or_one_of_its_sub_objects_passes_the_filter()
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;

        Choose(document.Filter.ObjectTypes, "RECORD");

        document.Areas.Should().ContainSingle();
        document.Areas[0].Children.OfType<ObjectEntryViewModel>().Select(e => e.IndexText).Should().Equal("0x1018");

        document.Filter.ClearCommand.Execute(null);
        document.SearchText = "vendor";

        // Only the sub-object is called "Vendor ID": one row in the table, its object in the tree.
        Addresses(document).Should().Equal("0x1018:0x01");
        document.Areas[0].Children.OfType<ObjectEntryViewModel>().Select(e => e.IndexText).Should().Equal("0x1018");
    }

    [Fact]
    public async Task Clearing_the_filter_brings_everything_back_in_one_step()
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;
        Choose(document.Filter.AccessTypes, "ro");
        document.Filter.PdoMappableOnly = true;
        int changes = 0;
        document.Filter.Changed += (_, _) => changes++;

        document.Filter.ClearCommand.Execute(null);

        changes.Should().Be(1);
        document.Rows.Should().HaveCount(10);
        document.Filter.IsActive.Should().BeFalse();
        document.IsTreeEmpty.Should().BeFalse();
    }

    [Fact]
    public async Task A_filter_that_matches_nothing_says_so()
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;

        Choose(document.Filter.AccessTypes, "rw");
        Choose(document.Filter.Areas, "DeviceProfile");

        document.Rows.Should().BeEmpty();
        document.IsTreeEmpty.Should().BeTrue();
        document.RowSummary.Should().Be("0 of 10 entries");
    }

    [Fact]
    public async Task The_tree_and_the_table_share_one_selection()
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;

        document.SelectedRow = document.Rows.Single(r => r.Name == "Vendor ID");

        document.SelectedEntry!.Name.Should().Be("Vendor ID");
        document.SelectedNode.Should().BeSameAs(document.SelectedRow);

        document.SelectedNode = document.Areas[0].Children[0];
        document.SelectedRow!.IndexText.Should().Be("0x1000");

        document.SelectedRow = null;
        document.SelectedEntry.Should().NotBeNull("the table cannot take the selection away");
    }

    [Fact]
    public async Task A_sub_object_searched_by_address_opens_its_object_also_when_a_filter_hid_it_first()
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;
        ObjectEntryViewModel identity = document.Rows.Single(r => r.Name == "Identity Object");
        document.Filter.Areas.First(a => a.Key != "Communication").IsSelected = true;
        document.SearchText = "0x1018:01";
        document.Rows.Should().BeEmpty();
        identity.IsExpanded.Should().BeFalse();

        document.Filter.ClearCommand.Execute(null);

        document.Rows.Should().ContainSingle(r => r.FullAddress == "0x1018:01");
        identity.IsExpanded.Should().BeTrue();
    }

    [Fact]
    public async Task Selecting_a_sub_object_in_the_table_opens_its_object_in_the_tree()
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;
        ObjectEntryViewModel identity = document.Rows.Single(r => r.Name == "Identity Object");
        identity.IsExpanded.Should().BeFalse();

        document.SelectedRow = document.Rows.Single(r => r.Name == "Vendor ID");

        identity.IsExpanded.Should().BeTrue();
    }

    [Fact]
    public async Task The_selection_survives_search_filter_and_sorting_while_its_object_is_shown()
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;
        document.SelectedRow = document.Rows.Single(r => r.Name == "Vendor ID");

        document.SortBy(ObjectTableColumn.Name);
        document.SearchText = "1018";
        Choose(document.Filter.ObjectTypes, "RECORD");

        document.SelectedEntry!.Name.Should().Be("Vendor ID", "its object is still in the tree");

        document.SearchText = "6040";

        document.SelectedEntry.Should().BeNull("nothing of that object is shown any more");
    }

    [Theory]
    [InlineData("0x1018:01")]
    [InlineData("1018:01")]
    [InlineData("1018:1")]
    [InlineData(" 0x1018:0x01 ")]
    [InlineData("1018h:01h")]
    public async Task The_search_box_finds_a_sub_object_by_its_address(string search)
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;
        ObjectEntryViewModel identity = document.Entries.Single(e => e.Index == 0x1018 && !e.IsSubObject);
        identity.IsExpanded.Should().BeFalse();

        document.SearchText = search;

        Addresses(document).Should().Equal("0x1018:0x01");
        document.Areas.SelectMany(a => a.Children).Should().Equal(identity);
        identity.IsExpanded.Should().BeTrue("the entry that was asked for is inside");
    }

    [Theory]
    [InlineData("0x1018")]
    [InlineData("1018h")]
    [InlineData("1018:")]
    public async Task The_address_of_an_object_shows_the_object_and_its_sub_objects(string search)
    {
        Harness harness = await WithNodeAsync();

        harness.Document.SearchText = search;

        Addresses(harness.Document).Should().Equal("0x1018", "0x1018:0x00", "0x1018:0x01", "0x1018:0x02");
    }

    [Fact]
    public async Task The_search_box_finds_what_the_copy_command_copies()
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;

        foreach (ObjectEntryViewModel entry in document.Entries.ToArray())
        {
            await entry.CopyAddressCommand.ExecuteAsync(null);
            document.SearchText = harness.Clipboard.Last!;

            document.Rows.Should().Contain(entry, harness.Clipboard.Last);
        }
    }

    [Fact]
    public async Task Column_titles_and_area_names_follow_the_language()
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;
        Choose(document.Filter.AccessTypes, "ro");

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");

        document.Columns[1].Title.Should().Be("Subindex");
        document.Filter.Areas[0].Label.Should().Be("Kommunikationsprofil");
        document.Filter.AccessTypes[0].Label.Should().Be("ro", "protocol terms are never translated");
        document.RowSummary.Should().Be("6 von 10 Einträgen");
        document.Filter.AccessTypes[0].IsSelected.Should().BeTrue("changing the language must not reset the filter");
    }
}

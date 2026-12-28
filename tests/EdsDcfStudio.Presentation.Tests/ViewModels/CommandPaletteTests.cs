using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class CommandPaletteTests
{
    private static async Task<Harness> WithNodeAsync()
    {
        var harness = new Harness(pickedFile: Harness.TestFile("sample-node.dcf"));
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        return harness;
    }

    private static string[] Titles(CommandPaletteViewModel palette) => [.. palette.Results.Select(r => r.Title)];

    private static string[] Available(CommandPaletteViewModel palette)
        => [.. palette.Results.Where(r => r.IsAvailable).Select(r => r.Title)];

    private static PaletteItemViewModel Find(CommandPaletteViewModel palette, string typed, string title)
    {
        palette.Open();
        palette.Query = typed;
        return palette.Results.Single(r => r.Title == title);
    }

    private static string[] Addresses(CommandPaletteViewModel palette)
        => [.. palette.Results.Where(r => r.IsObject).Select(r => r.Address!)];

    [Fact]
    public async Task Without_input_the_palette_lists_commands_and_no_objects()
    {
        Harness harness = await WithNodeAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;

        palette.Open();

        palette.IsOpen.Should().BeTrue();
        palette.Results.Should().NotBeEmpty().And.OnlyContain(r => !r.IsObject);
        Titles(palette).Should().Contain(["New…", "Open…", "Validate", "Table", "Close document"]);
        palette.SelectedItem.Should().BeSameAs(palette.Results[0]);
    }

    [Fact]
    public async Task The_palette_offers_the_zoom_commands_that_can_run()
    {
        Harness harness = await WithNodeAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;
        palette.Open();
        Titles(palette).Should().Contain(["Zoom in", "Zoom out", "Actual size"]);
        palette.Run(palette.Results.Single(r => r.Title == "Zoom in"));
        harness.Settings.ZoomPercent.Should().Be(110);

        harness.Settings.ZoomPercent = 200;
        palette.Open();

        Titles(palette).Should().NotContain("Zoom in").And.Contain(["Zoom out", "Actual size"]);
    }

    [Theory]
    [InlineData("1018")]
    [InlineData("0x1018")]
    [InlineData("0X1018")]
    public async Task An_index_finds_the_object_and_its_sub_objects_first(string typed)
    {
        Harness harness = await WithNodeAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;
        palette.Open();

        palette.Query = typed;

        Addresses(palette).Should().Equal("0x1018", "0x1018:00", "0x1018:01", "0x1018:02");
        palette.Results[0].Title.Should().Be("Identity Object");
        palette.Results[0].AreaName.Should().Be("Communication");
    }

    [Theory]
    [InlineData("1018:1")]
    [InlineData("0x1018:01")]
    [InlineData("0x1018:0x01")]
    public async Task An_index_with_sub_index_finds_the_sub_object(string typed)
    {
        Harness harness = await WithNodeAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;
        palette.Open();

        palette.Query = typed;

        Addresses(palette).Should().Equal("0x1018:01");
        palette.Results[0].Title.Should().Be("Vendor ID");
    }

    [Fact]
    public async Task Exact_indices_rank_before_prefixes_and_prefixes_before_names()
    {
        Harness harness = await WithNodeAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;
        palette.Open();

        palette.Query = "100"; // prefix of 0x1000, 0x1001, ...
        Addresses(palette).Take(2).Should().Equal("0x1000", "0x1001");

        // "id" is part of two names and no index: the names come in the order of the dictionary.
        palette.Query = "id";
        Addresses(palette).Should().Contain("0x1018:01");
        palette.Results.Where(r => r.IsObject).Select(r => r.Title).Should().OnlyContain(t => t.Contains("id", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task An_exact_index_comes_first()
    {
        Harness harness = await WithNodeAsync();
        ObjectEntryViewModel[] entries = [.. harness.Document.Entries];

        // "1001" is an exact index; a name containing it would come after.
        IReadOnlyList<ObjectEntryViewModel> found = ObjectEntrySearch.Find(entries, ObjectQuery.Parse("1001"), 50);

        found[0].IndexText.Should().Be("0x1001");
    }

    [Fact]
    public async Task A_name_matches_without_regard_to_case()
    {
        Harness harness = await WithNodeAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;
        palette.Open();

        palette.Query = "heartBEAT";

        Addresses(palette).Should().Equal("0x1017");
    }

    [Fact]
    public async Task The_object_list_is_capped()
    {
        Harness harness = await WithNodeAsync();

        ObjectEntrySearch.Find(harness.Document.Entries, ObjectQuery.Parse("1"), 3).Should().HaveCount(3);
        ObjectEntrySearch.Find(harness.Document.Entries, ObjectQuery.Parse(" "), 3).Should().BeEmpty();
        CommandPaletteViewModel.MaxObjectResults.Should().Be(50);
    }

    [Fact]
    public async Task Running_an_object_selects_it_in_the_tree_and_in_the_table()
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;
        CommandPaletteViewModel palette = harness.Main.Palette;
        palette.Open();
        palette.Query = "1018:2";

        palette.RunSelected();

        palette.IsOpen.Should().BeFalse();
        document.SelectedEntry!.FullAddress.Should().Be("0x1018:02");
        document.SelectedRow.Should().BeSameAs(document.SelectedEntry);
        document.Areas.SelectMany(a => a.Children).OfType<ObjectEntryViewModel>().Single(o => o.Index == 0x1018)
            .IsExpanded.Should().BeTrue("a sub-object is shown below its object");

        document.IsTableView = true;
        palette.Open();
        palette.Query = "6040";
        palette.RunSelected();

        document.SelectedRow!.IndexText.Should().Be("0x6040");
    }

    [Fact]
    public async Task An_object_hidden_by_the_search_or_the_filter_is_shown_by_clearing_what_hides_it()
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;
        CommandPaletteViewModel palette = harness.Main.Palette;
        document.SearchText = "heartbeat";
        document.Filter.Areas.Single(a => a.Key == "Communication").IsSelected = true;
        document.Rows.Should().ContainSingle();

        // 0x6040 is hidden by both.
        palette.Open();
        palette.Query = "6040";
        palette.RunSelected();

        document.SearchText.Should().BeEmpty();
        document.Filter.IsActive.Should().BeFalse();
        document.SelectedEntry!.IndexText.Should().Be("0x6040");
        document.Rows.Should().Contain(document.SelectedEntry);
        document.Areas.SelectMany(a => a.Children).Should().Contain(document.SelectedEntry);
    }

    [Fact]
    public async Task What_does_not_hide_the_object_stays_as_it_is()
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;
        CommandPaletteViewModel palette = harness.Main.Palette;
        document.Filter.Areas.Single(a => a.Key == "Communication").IsSelected = true;
        document.SearchText = "vendor";

        palette.Open();
        palette.Query = "1018:1";
        palette.RunSelected();

        document.SearchText.Should().Be("vendor");
        document.Filter.ActiveCount.Should().Be(1);
        document.SelectedEntry!.FullAddress.Should().Be("0x1018:01");
    }

    [Fact]
    public async Task In_the_tree_a_sub_object_shown_through_its_object_keeps_the_search()
    {
        Harness harness = await WithNodeAsync();
        DocumentViewModel document = harness.Document;
        CommandPaletteViewModel palette = harness.Main.Palette;
        document.SearchText = "vendor"; // matches 0x1018:01; the tree shows all of 0x1018 with it

        palette.Open();
        palette.Query = "1018:2";
        palette.RunSelected();

        document.SearchText.Should().Be("vendor", "the tree shows the sub-object already");
        document.SelectedEntry!.FullAddress.Should().Be("0x1018:02");

        document.IsTableView = true;
        document.GoTo(0x1018, 2).Should().BeTrue();

        document.SearchText.Should().BeEmpty("the table lists matching rows only");
        document.SelectedRow!.FullAddress.Should().Be("0x1018:02");
    }

    [Fact]
    public async Task While_the_palette_is_open_the_other_shortcuts_rest()
    {
        Harness harness = await WithNodeAsync();
        int focusRequests = 0;
        harness.Main.FocusSearchRequested += (_, _) => focusRequests++;
        harness.Main.OpenPaletteCommand.Execute(null);
        harness.Main.Palette.Query = "10";

        harness.Main.FocusSearchCommand.Execute(null);
        harness.Main.OpenPaletteCommand.Execute(null);

        focusRequests.Should().Be(0);
        harness.Main.Palette.Query.Should().Be("10", "opening it again keeps what was typed");
    }

    [Fact]
    public async Task Navigating_asks_the_view_to_bring_the_entry_into_sight()
    {
        Harness harness = await WithNodeAsync();
        var revealed = new List<string>();
        harness.Main.RevealRequested += (_, e) => revealed.Add(e.FullAddress);

        harness.Main.Palette.Open();
        harness.Main.Palette.Query = "2000";
        harness.Main.Palette.RunSelected();

        revealed.Should().Equal("0x2000");
    }

    [Fact]
    public void The_arrow_keys_move_the_highlight_and_wrap_around()
    {
        var harness = new Harness();
        CommandPaletteViewModel palette = harness.Main.Palette;
        palette.Open();
        int count = palette.Results.Count;

        palette.MoveSelection(-1);
        palette.SelectedItem.Should().BeSameAs(palette.Results[count - 1]);
        palette.MoveSelection(1);
        palette.SelectedItem.Should().BeSameAs(palette.Results[0]);
        palette.MoveSelection(1);
        palette.SelectedItem.Should().BeSameAs(palette.Results[1]);
    }

    [Fact]
    public void Typing_puts_the_highlight_on_the_first_result()
    {
        var harness = new Harness();
        CommandPaletteViewModel palette = harness.Main.Palette;
        palette.Open();
        palette.MoveSelection(1);
        palette.MoveSelection(1);

        palette.Query = "o";

        palette.SelectedItem.Should().BeSameAs(palette.Results[0]);
    }

    [Fact]
    public void Commands_that_cannot_run_are_not_listed()
    {
        var harness = new Harness();
        CommandPaletteViewModel palette = harness.Main.Palette;

        palette.Open();

        Titles(palette).Should().Contain(["New…", "Open…"])
            .And.NotContain(["Validate", "Save", "Save As…", "Close document", "Tree", "Table", "Clear filter", "Copy index"]);
    }

    [Fact]
    public async Task Commands_follow_the_state_of_the_document()
    {
        Harness harness = await WithNodeAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;

        palette.Open();
        Titles(palette).Should().Contain(["Validate", "Close document", "Table", "Save As…"])
            .And.NotContain(["Tree", "Save", "Clear filter", "Copy index", "Copy index:sub-index"], "an unchanged DCF has nothing to save, the tree shows already, nothing is selected or filtered");

        harness.Document.IsTableView = true;
        harness.Document.Filter.PdoMappableOnly = true;
        harness.Document.SelectedRow = harness.Document.Rows[0];
        palette.Open();
        Titles(palette).Should().Contain(["Tree", "Clear filter", "Copy index", "Copy index:sub-index", "Copy as CSV row", "Copy as Markdown row"])
            .And.NotContain("Table");
    }

    [Fact]
    public void A_new_document_offers_to_be_saved()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        CommandPaletteViewModel palette = harness.Main.Palette;

        palette.Open();

        Titles(palette).Should().Contain(["Save", "Save As…"]);
    }

    [Fact]
    public async Task A_command_matches_by_a_case_insensitive_part_of_its_title()
    {
        Harness harness = await WithNodeAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;
        palette.Open();

        palette.Query = "VALID";

        Available(palette).Should().Equal("Validate", "Validate folder…", "Go to folder validation");
        palette.Query = "no such thing";
        palette.Results.Should().BeEmpty();
        palette.IsEmptyResult.Should().BeTrue();
    }

    [Fact]
    public void A_command_is_shown_with_its_shortcut_and_runs_the_command_of_the_window()
    {
        var harness = new Harness();
        CommandPaletteViewModel palette = harness.Main.Palette;
        palette.Open();
        palette.Query = "new";

        PaletteItemViewModel item = palette.Results.Single(r => r.IsAvailable);
        item.Shortcut.Should().Be(ShortcutText.Command("N"));
        palette.RunSelected();

        palette.IsOpen.Should().BeFalse();
        harness.Main.IsCreating.Should().BeTrue();
    }

    [Fact]
    public async Task Switching_the_view_and_clearing_the_filter_run_from_the_palette()
    {
        Harness harness = await WithNodeAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;

        palette.Open();
        palette.Query = "table";
        palette.RunSelected();
        harness.Document.IsTableView.Should().BeTrue();

        harness.Document.Filter.PdoMappableOnly = true;
        palette.Open();
        palette.Query = "clear filter";
        palette.RunSelected();
        harness.Document.Filter.IsActive.Should().BeFalse();

        palette.Open();
        palette.Query = "tree";
        palette.RunSelected();
        harness.Document.IsTableView.Should().BeFalse();
    }

    [Fact]
    public async Task The_copy_commands_copy_the_selected_object()
    {
        Harness harness = await WithNodeAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;
        harness.Document.SelectedRow = harness.Document.Rows.Single(r => r.FullAddress == "0x1018:01");

        palette.Open();
        palette.Query = "index:sub";
        palette.RunSelected();

        harness.Clipboard.Last.Should().Be("0x1018:01");
    }

    [Fact]
    public void Themes_other_than_the_current_one_can_be_chosen()
    {
        var harness = new Harness();
        CommandPaletteViewModel palette = harness.Main.Palette;

        palette.Open();
        palette.Query = "theme";
        Titles(palette).Should().Equal("Theme: Light", "Theme: Dark");

        palette.Query = "dark";
        palette.RunSelected();

        harness.Settings.SelectedTheme.Preference.Should().Be(EdsDcfStudio.Core.Settings.ThemePreference.Dark);
        palette.Open();
        palette.Query = "theme";
        Titles(palette).Should().Equal("Theme: System", "Theme: Light");
    }

    [Fact]
    public async Task Every_recent_file_is_a_command_that_opens_it()
    {
        string file = Path.GetFullPath(Harness.TestFile("sample-device.eds"));
        var harness = new Harness(stored: new EdsDcfStudio.Core.Settings.AppSettings { RecentFiles = [file] });
        CommandPaletteViewModel palette = harness.Main.Palette;

        palette.Open();
        palette.Query = "sample-device";

        PaletteItemViewModel item = palette.Results.Single();
        item.Title.Should().Be("Open sample-device.eds");
        item.Detail.Should().Be(Path.GetDirectoryName(file));

        palette.RunSelected();
        // The open runs on its own; the palette does not wait for it.
        for (int i = 0; i < 100 && !harness.Main.HasDocument; i++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        harness.Document.Title.Should().Be("sample-device.eds");
    }

    [Fact]
    public async Task Without_a_document_in_front_no_objects_are_offered()
    {
        Harness harness = await WithNodeAsync();
        harness.Main.NewCommand.Execute(null); // the New page covers the document
        CommandPaletteViewModel palette = harness.Main.Palette;

        palette.Open();
        palette.Query = "1018";

        palette.Results.Should().BeEmpty();
    }

    [Fact]
    public async Task Titles_are_rendered_again_when_the_language_changes_and_the_highlight_stays()
    {
        Harness harness = await WithNodeAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;
        palette.Open();
        palette.MoveSelection(1);
        string before = palette.SelectedItem!.Title;
        int highlighted = palette.Results.IndexOf(palette.SelectedItem);

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");

        Titles(palette).Should().Contain(["Neu…", "Öffnen…", "Prüfen", "Dokument schließen"]);
        palette.Results.IndexOf(palette.SelectedItem!).Should().Be(highlighted);
        palette.SelectedItem!.Title.Should().NotBe(before);
    }

    [Fact]
    public async Task A_query_that_is_typed_in_one_language_matches_the_titles_of_the_next()
    {
        Harness harness = await WithNodeAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;
        palette.Open();
        palette.Query = "valid";
        Available(palette).Should().Equal("Validate", "Validate folder…", "Go to folder validation");

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");

        Titles(palette).Should().Equal(["Prüfen"], "the German titles do not contain the text, only the words that find one of them");
    }

    // "Save As" writes the counterpart format too, so the words of a conversion find it.
    [Fact]
    public async Task Save_As_is_found_by_the_name_of_another_format()
    {
        Harness harness = await WithNodeAsync();

        Find(harness.Main.Palette, "xdc", "Save As…").IsAvailable.Should().BeTrue();
    }

    [Fact]
    public void Shortcuts_are_written_the_way_the_platform_does()
    {
        ShortcutText.Command("K", macOS: false).Should().Be("Ctrl+K");
        ShortcutText.Command("K", macOS: true).Should().Be("⌘K");
    }

    [Theory]
    [InlineData("en", "Excel", "Export object dictionary…", "Export")]
    [InlineData("en", "regex", "Find and replace…", null)]
    [InlineData("de", "Regulärer Ausdruck", "Suchen und Ersetzen…", null)]
    [InlineData("de", "löschen", "Entfernen", "Wähle zuerst ein Objekt aus")]
    [InlineData("en", "COB-ID", "Show CAN-ID allocation", "View bar")]
    [InlineData("en", "export pdo", "Export PDO table…", "Export")]
    public async Task A_function_is_found_by_other_words_and_says_where_it_is(string language, string typed, string title, string? detail)
    {
        Harness harness = await WithNodeAsync();
        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == language);

        Find(harness.Main.Palette, typed, title).Detail.Should().Be(detail);
    }

    [Fact]
    public async Task Functions_named_so_come_before_the_objects_and_those_found_by_another_word_after_them()
    {
        Harness harness = await WithNodeAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;
        palette.Open();

        palette.Query = "device";

        int first = palette.Results.ToList().FindIndex(r => r.IsObject);
        int last = palette.Results.ToList().FindLastIndex(r => r.IsObject);
        palette.Results.Take(first).Should().NotBeEmpty().And.OnlyContain(r => r.Title.Contains("device", StringComparison.OrdinalIgnoreCase));
        palette.Results.Skip(last + 1).Select(r => r.Title).Should().Contain("Migrate configuration to another version…");
    }

    [Theory]
    [InlineData("save", "Save", "The file has no unsaved changes")]
    [InlineData("copy index", "Copy index", "Select an object first")]
    [InlineData("simulate", "Simulate PDO", "The file describes no PDOs")]
    [InlineData("table", "Table", null)]
    [InlineData("srdo", "Show SRDOs", "The file describes no SRDOs")]
    [InlineData("tree", "Tree", "Shown already")]
    [InlineData("conversion", "Export conversion report…", "Only for a file that was just converted")]
    [InlineData("migration report", "Export migration report…", "Migrate a configuration first")]
    public async Task A_function_that_cannot_run_now_is_listed_last_with_the_reason(string typed, string title, string? reason)
    {
        Harness harness = await WithNodeAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;

        PaletteItemViewModel item = Find(palette, typed, title);

        item.IsAvailable.Should().Be(reason is null);
        if (reason is not null)
        {
            item.Detail.Should().Be(reason);
            item.ToString().Should().Contain(reason);
            palette.Results.SkipWhile(r => r.IsAvailable).Should().Contain(item).And.OnlyContain(r => !r.IsAvailable);
        }
    }

    [Fact]
    public async Task Running_a_function_that_cannot_run_now_keeps_the_search_open()
    {
        Harness harness = await WithNodeAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;

        palette.Run(Find(palette, "srdo", "Show SRDOs"));

        palette.IsOpen.Should().BeTrue();
        harness.Document.ShowSrdos.Should().BeFalse();
    }

    [Fact]
    public void Without_a_file_the_functions_of_a_file_say_that_none_is_open()
    {
        CommandPaletteViewModel palette = new Harness().Main.Palette;

        Find(palette, "excel", "Export object dictionary…").Detail.Should().Be("No file is open here");
        Find(palette, "duplicate", "Duplicate…").Detail.Should().Be("No file is open here");
    }

    [Fact]
    public async Task Views_a_file_cannot_have_say_so_and_the_view_that_shows_too()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("safety-encoder.dcf"));
        harness.Document.ShowSrdos = true;
        Find(harness.Main.Palette, "srdo", "Show SRDOs").Detail.Should().Be("Shown already");
        harness.Document.ShowTargets = true;
        Find(harness.Main.Palette, "plc", "Check target compatibility").Detail.Should().Be("Shown already");
        harness.Document.SelectedRow = harness.Document.Rows.First(r => r.IsSubObject);
        Find(harness.Main.Palette, "expand", "Expand into single sub-objects").Detail.Should().Be("Not possible for the selected object");

        await harness.Main.OpenFileAsync(Harness.TestFile("convert-device.xdd"));
        Find(harness.Main.Palette, "plc", "Check target compatibility").Detail.Should().Be("Not available for this file format");
    }
}

using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class ReplaceTests
{
    private static async Task<(Harness Harness, ReplaceViewModel Page)> OpenAsync(string file = "sample-node.dcf", Action<DocumentViewModel>? prepare = null)
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile(file));
        prepare?.Invoke(harness.Document);
        harness.Main.ReplaceCommand.Execute(null);
        return (harness, harness.Main.ReplaceForm ?? throw new InvalidOperationException("The page is not open."));
    }

    private static IEnumerable<string> Changes(ReplaceViewModel page) => page.Hits.Select(h => $"{h.Address} {h.Keyword}: {h.Before} > {h.After}");

    [Fact]
    public async Task Names_are_replaced_in_one_step_that_can_be_undone()
    {
        (Harness harness, ReplaceViewModel page) = await OpenAsync();
        (harness.Main.ShowReplacePage, harness.Main.ShowDocument).Should().Be((true, false));
        page.Title.Should().Be("Find and replace in sample-node.dcf");
        page.SummaryText.Should().Be("Enter the text to look for.");
        page.ReplaceCommand.CanExecute(null).Should().BeFalse();

        page.Find = " word";
        page.With = "word";

        Changes(page).Should().Equal(
            "0x6000 ParameterName: Status Word > Statusword",
            "0x6040 ParameterName: Control Word > Controlword");
        (page.SummaryText, page.SubmitText).Should().Be(("Places found: 2", "Replace (2)"));
        page.Hits[0].AccessibleName.Should().Be("0x6000, ParameterName, Status Word → Statusword");
        page.ReplaceCommand.Execute(null);

        harness.Main.ShowDocument.Should().BeTrue();
        harness.Document.Document.ObjectDictionary.Objects[0x6040].ParameterName.Should().Be("Controlword");
        harness.Main.StatusText.Should().Be("Places replaced: 2. Not saved yet.");
        harness.Main.UndoText.Should().Be("Undo: Replace “ word” with “word”");

        harness.Main.UndoCommand.Execute(null);
        harness.Document.Document.ObjectDictionary.Objects[0x6040].ParameterName.Should().Be("Control Word");
        harness.Document.IsModified.Should().BeFalse();
        harness.Main.StatusText.Should().Be("Replacements taken back: 2.");
        harness.Main.RedoCommand.Execute(null);
        harness.Document.Document.ObjectDictionary.Objects[0x6000].ParameterName.Should().Be("Statusword");
        harness.Main.StatusText.Should().Be("Places replaced: 2. Not saved yet.");
        harness.Main.UndoCommand.Execute(null);
        harness.Main.StatusText.Should().Be("Replacements taken back: 2.");
    }

    [Fact]
    public async Task Only_what_is_ticked_is_replaced()
    {
        (Harness harness, ReplaceViewModel page) = await OpenAsync();
        page.Find = "word";
        page.With = "Value";
        page.SelectNoneCommand.Execute(null);
        (page.SubmitText, page.ReplaceCommand.CanExecute(null)).Should().Be(("Replace (0)", false));
        page.SelectAllCommand.Execute(null);
        page.Hits[0].IsSelected = false;
        page.SubmitText.Should().Be("Replace (1)");

        page.ReplaceCommand.Execute(null);

        harness.Document.Document.ObjectDictionary.Objects[0x6000].ParameterName.Should().Be("Status Word");
        harness.Document.Document.ObjectDictionary.Objects[0x6040].ParameterName.Should().Be("Control Value");
    }

    [Fact]
    public async Task A_result_that_is_no_valid_value_is_shown_and_left_out()
    {
        (Harness harness, ReplaceViewModel page) = await OpenAsync();
        page.SelectedScope = page.Scopes.Single(s => s.ToString() == "Configured value");
        page.Find = "500";
        page.With = "fast";

        ReplaceHitViewModel hit = page.Hits.Should().ContainSingle().Subject;
        (hit.CanReplace, hit.HasRefusal, hit.IsSelected).Should().Be((false, true, false));
        hit.RefusalText.Should().NotBeEmpty();
        page.SummaryText.Should().Be("Places found: 1. Not possible, because the result would not be valid: 1");
        page.SelectAllCommand.CanExecute(null).Should().BeFalse();
        page.ReplaceCommand.CanExecute(null).Should().BeFalse();

        page.With = "1000";
        page.ReplaceCommand.Execute(null);
        harness.Document.Document.ObjectDictionary.Objects[0x1017].ParameterValue.Should().Be("1000");
    }

    [Fact]
    public async Task The_search_can_be_narrowed()
    {
        (_, ReplaceViewModel page) = await OpenAsync();
        page.Scopes.Select(s => s.ToString()).Should().Equal("Names and values", "Name", "Default value", "Limits", "Configured value", "Denotation");
        page.Find = "0x00000001";
        page.With = "0x00000009";
        Changes(page).Should().Equal("0x1018:01 DefaultValue: 0x00000001 > 0x00000009");
        page.SelectedScope = page.Scopes[1];
        page.Hits.Should().BeEmpty();
        page.SummaryText.Should().Be("Nothing found that can be changed.");

        page.Find = "WORD";
        page.Hits.Should().HaveCount(2);
        page.MatchCase = true;
        page.Hits.Should().BeEmpty();
        page.MatchCase = false;
        page.WholeText = true;
        page.Hits.Should().BeEmpty();
        page.Find = "status word";
        page.Hits.Should().ContainSingle();

        // The same text again is no change.
        page.With = "Status Word";
        page.Hits.Should().BeEmpty();
        page.With = "Status Word ";
        page.Hits.Should().BeEmpty("a name is stored without the space after it");
    }

    [Fact]
    public async Task A_regular_expression_is_used_when_asked_for()
    {
        (Harness harness, ReplaceViewModel page) = await OpenAsync();
        page.Find = "(status|control) word";
        page.With = "$1word";
        page.Hits.Should().BeEmpty("it is a text until the box is ticked");

        page.IsPattern = true;
        Changes(page).Should().Equal(
            "0x6000 ParameterName: Status Word > Statusword",
            "0x6040 ParameterName: Control Word > Controlword");

        page.Find = "(status";
        (page.IsPatternInvalid, page.Hits.Count, page.ReplaceCommand.CanExecute(null)).Should().Be((true, 0, false));
        page.SummaryText.Should().StartWith("This regular expression or its replacement cannot be used.");
        page.IsPattern = false;
        page.IsPatternInvalid.Should().BeFalse();
        page.SummaryText.Should().Be("Nothing found that can be changed.");

        page.IsPattern = true;
        page.Find = "(status|control) word";
        page.ReplaceCommand.Execute(null);
        harness.Document.Document.ObjectDictionary.Objects[0x6040].ParameterName.Should().Be("Controlword");
    }

    [Fact]
    public async Task Several_selected_rows_are_meant_until_the_tick_is_taken_away()
    {
        (_, ReplaceViewModel page) = await OpenAsync(prepare: document =>
        {
            document.IsTableView = true;
            document.SelectRows(document.Rows.Where(r => r.FullAddress is "0x1017" or "0x6040"));
        });
        (page.HasSelectedRows, page.OnlySelectedRows, page.OnlySelectedText).Should().Be((true, true, "Only the selected rows (2)"));
        page.Find = "word";
        page.Hits.Should().ContainSingle().Which.Address.Should().Be("0x6040");

        page.OnlySelectedRows = false;

        page.Hits.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("word", "word")]
    [InlineData("0x1018", "")]
    public async Task The_search_text_is_what_is_looked_for_unless_it_is_an_address(string searched, string expected)
    {
        (_, ReplaceViewModel page) = await OpenAsync("sample-device.eds", document => document.SearchText = searched);

        page.Find.Should().Be(expected);
        page.HasSelectedRows.Should().BeFalse();
        page.Scopes.Should().HaveCount(4, "a data sheet configures nothing");
    }

    [Fact]
    public async Task The_page_follows_the_language_and_closes_with_its_document()
    {
        (Harness harness, ReplaceViewModel page) = await OpenAsync();
        page.Find = "500";
        page.With = "x";
        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");
        page.Title.Should().Be("Suchen und Ersetzen in sample-node.dcf");
        page.SelectedScope.Title.Should().Be("Namen und Werte");
        page.SummaryText.Should().StartWith("Gefundene Stellen: 1.");

        page.CancelCommand.Execute(null);
        harness.Main.ShowDocument.Should().BeTrue();
        harness.Document.IsModified.Should().BeFalse();

        harness.Main.ReplaceCommand.Execute(null);
        harness.Main.CloseDocumentCommand.Execute(null);
        harness.Main.ReplaceForm.Should().BeNull();
        harness.Main.Documents.Should().ContainSingle("closing means the page first");
    }

    [Fact]
    public async Task A_document_that_is_locked_meanwhile_is_not_changed()
    {
        (Harness harness, ReplaceViewModel page) = await OpenAsync();
        page.Find = "word";
        page.With = "x";
        harness.Document.History.IsEditable = false;

        page.ReplaceCommand.Execute(null);

        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task Typed_text_that_is_invalid_keeps_the_page_closed()
    {
        var harness = new Harness();
        harness.Main.ReplaceCommand.CanExecute(null).Should().BeFalse("no document is open");
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        harness.Document.GoTo(0x1017, null);
        harness.Document.BeginEditSelected()!.EditText = "none";

        harness.Main.ReplaceCommand.Execute(null);

        harness.Main.ReplaceForm.Should().BeNull();
    }

    [Fact]
    public void The_shortcut_is_not_the_one_that_hides_an_application_on_macOS()
    {
        ShortcutText.Replace(macOS: false).Should().Be("Ctrl+H");
        ShortcutText.Replace(macOS: true).Should().Be("⌥⌘F");
    }

    [Fact]
    public async Task References_and_file_names_are_not_searched()
    {
        (Harness harness, ReplaceViewModel page) = await OpenAsync(prepare: document =>
        {
            var node = document.Document.ObjectDictionary.Objects[0x1017];
            node.ObjectType = 0x2; // Only a DOMAIN names files.
            (node.ParamRefd, node.UploadFile, node.DownloadFile, node.Denotation) = ("zebra", "zebra.up", "zebra.down", "zebra pump");
        });

        page.Find = "zebra";
        page.With = "lion";

        Changes(page).Should().Equal("0x1017 Denotation: zebra pump > lion pump");
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public void Every_attribute_has_a_keyword_of_its_own()
        => Enum.GetValues<ObjectField>().Select(ObjectFieldViewModel.KeywordOf).Should().OnlyHaveUniqueItems();

    [Fact]
    public async Task What_the_document_says_by_now_is_replaced_and_what_was_unticked_stays_so()
    {
        (Harness harness, ReplaceViewModel page) = await OpenAsync();
        page.Find = "word";
        page.With = "Value";
        page.Hits[0].IsSelected = false;

        // As the comparison does while the page is left open.
        ObjectEntryViewModel entry = harness.Document.Entries.Single(e => e.FullAddress == "0x6040");
        entry.NameField.BeginEdit();
        entry.NameField.EditText = "Control Word 2";
        entry.NameField.Commit().Should().BeTrue();

        Changes(page).Should().Equal(
            "0x6000 ParameterName: Status Word > Status Value",
            "0x6040 ParameterName: Control Word 2 > Control Value 2");
        page.Hits.Select(h => h.IsSelected).Should().Equal(false, true);
        page.ReplaceCommand.Execute(null);

        harness.Document.Document.ObjectDictionary.Objects[0x6000].ParameterName.Should().Be("Status Word");
        harness.Document.Document.ObjectDictionary.Objects[0x6040].ParameterName.Should().Be("Control Value 2");
        IReadOnlyList<ReplaceHitViewModel> hits = page.Hits;
        harness.Main.UndoCommand.Execute(null);
        page.Hits.Should().BeSameAs(hits, "a closed page looks at nothing");
    }
}

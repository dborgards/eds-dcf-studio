using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>The configured value of several selected rows of a DCF: one for all, the default of each, or none.</summary>
public sealed class MultiSelectionValueTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    // Of sample-node.dcf (node 5): 0x1017 is UNSIGNED16 and configured with 500, its default is 0;
    // 0x2000 is INTEGER16 with the limits -1000 and 1000 and the default 0; 0x6000 (ro) and
    // 0x6040 (rww) are UNSIGNED16 without a default; 0x1001 is UNSIGNED8 (ro); 0x1018 is a RECORD.
    private static async Task<Harness> OpenAsync(string? path = null)
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path ?? Harness.TestFile("sample-node.dcf"));
        harness.Document.IsTableView = true;
        return harness;
    }

    private static ObjectEntryViewModel Row(Harness harness, string address)
        => harness.Document.Rows.Single(r => r.FullAddress == address);

    private static void Select(Harness harness, params string[] addresses)
        => harness.Document.SelectRows(addresses.Select(a => Row(harness, a)).ToArray());

    // Null for a row without a value, whether the file has never had one or it was removed.
    private static string?[] Values(Harness harness, params string[] addresses)
        => [.. addresses.Select(a => Row(harness, a)).Select(r => r.HasConfiguredValue ? r.Value : null)];

    private static void Type(Harness harness, string text)
    {
        SelectionValueFieldViewModel value = harness.Document.MultiSelection.Value;
        value.BeginEdit();
        value.IsEditing.Should().BeTrue();
        value.EditText = text;
    }

    [Fact]
    public async Task A_value_is_set_for_all_rows_that_can_have_one_as_one_change()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1017", "0x1018", "0x2000", "0x6040");
        MultiSelectionViewModel card = harness.Document.MultiSelection;
        card.Value.Text.Should().BeNull();
        card.Value.Other.Should().Be("Mixed");
        card.AppliesText.Should().StartWith("Applies to 3 of 4 selected rows.");

        Type(harness, " 0x64 ");
        harness.Document.IsEditingValue.Should().BeTrue();
        card.Value.Commit().Should().BeTrue();

        Values(harness, "0x1017", "0x2000", "0x6040").Should().Equal("0x64", "0x64", "0x64");
        Row(harness, "0x1018").HasConfiguredValue.Should().BeFalse();
        card.Value.Text.Should().Be("0x64");
        card.Value.Other.Should().Be("100");
        harness.Document.History.Position.Should().Be(1);
        harness.Main.UndoText.Should().Contain("Set configured value of 3 objects");
        harness.Document.IsEditingValue.Should().BeFalse();

        harness.Document.Undo();

        Values(harness, "0x1017", "0x2000", "0x6040").Should().Equal("500", null, null);
        harness.Document.IsModified.Should().BeFalse();
        harness.Document.SelectedRows.Should().HaveCount(3);

        harness.Document.Redo();
        Values(harness, "0x1017", "0x2000", "0x6040").Should().Equal("0x64", "0x64", "0x64");
    }

    [Fact]
    public async Task The_other_notation_shows_only_where_the_rows_agree_on_it()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1017", "0x2000");

        Type(harness, "0xFFFF");
        harness.Document.MultiSelection.Value.Commit();

        harness.Document.MultiSelection.Value.Text.Should().Be("0xFFFF");
        harness.Document.MultiSelection.Value.Other.Should().BeNull("it is 65535 for one row and -1 for the other");
    }

    [Fact]
    public async Task A_value_one_row_cannot_hold_changes_none()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1017", "0x2000", "0x6040");
        SelectionValueFieldViewModel value = harness.Document.MultiSelection.Value;

        Type(harness, "40000");
        value.Commit().Should().BeFalse();

        value.ErrorText.Should().StartWith("No row was changed. 0x2000: The value does not fit the data type.");
        harness.Document.CommitEditing().Should().BeFalse();
        harness.Document.History.CanUndo.Should().BeFalse();

        value.EditText = "many";
        value.Commit().Should().BeFalse();
        value.ErrorText.Should().StartWith("No row was changed: 3 of 3 rows do not take the value (0x1017, 0x2000, 0x6040). 0x1017: ");

        harness.Localizer.SetLanguage("de");
        value.ErrorText.Should().StartWith("Keine Zeile wurde geändert: 3 von 3 Zeilen");

        harness.Document.CancelEditing();
        value.IsEditing.Should().BeFalse();
        Values(harness, "0x1017", "0x2000", "0x6040").Should().Equal("500", null, null);
    }

    [Fact]
    public async Task Closing_the_text_box_of_different_values_unchanged_changes_nothing()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1017", "0x2000");

        Type(harness, string.Empty);
        harness.Document.HasTypedText.Should().BeFalse();
        harness.Document.CommitEditing().Should().BeTrue();

        harness.Document.History.CanUndo.Should().BeFalse();
        Row(harness, "0x1017").Value.Should().Be("500");
    }

    [Fact]
    public async Task The_default_values_are_taken_over_row_by_row()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1017", "0x1018", "0x2000", "0x6040");
        MultiSelectionViewModel card = harness.Document.MultiSelection;

        card.UseDefaultsCommand.CanExecute(null).Should().BeTrue();
        card.UseDefaultsCommand.Execute(null);

        Values(harness, "0x1017", "0x2000", "0x6040").Should().Equal("0", "0", null);
        harness.Main.UndoText.Should().Contain("Use default value for 2 objects");
        card.UseDefaultsCommand.CanExecute(null).Should().BeFalse("nothing is left to take over");

        harness.Document.Undo();
        Values(harness, "0x1017", "0x2000", "0x6040").Should().Equal("500", null, null);
    }

    [Fact]
    public async Task A_default_with_NODEID_is_calculated()
    {
        string path = _files.Copy("sample-node.dcf");
        string[] lines = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);
        int heartbeat = Array.IndexOf(lines, "[1017]");
        lines[Array.IndexOf(lines, "DefaultValue=0", heartbeat)] = "DefaultValue=$NODEID+0x10";
        await File.WriteAllLinesAsync(path, lines, TestContext.Current.CancellationToken);
        Harness harness = await OpenAsync(path);
        Select(harness, "0x1017", "0x6040");

        harness.Document.MultiSelection.UseDefaultsCommand.Execute(null);

        Row(harness, "0x1017").Value.Should().Be("0x15");
        harness.Main.UndoText.Should().Contain("Change ParameterValue of 0x1017");
    }

    [Fact]
    public async Task The_values_are_removed_together()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1017", "0x2000");
        MultiSelectionViewModel card = harness.Document.MultiSelection;
        Type(harness, "7");
        card.Value.Commit();

        card.RemoveValuesCommand.CanExecute(null).Should().BeTrue();
        card.RemoveValuesCommand.Execute(null);

        Values(harness, "0x1017", "0x2000").Should().Equal(null, null);
        harness.Main.UndoText.Should().Contain("Remove configured value of 2 objects");
        card.RemoveValuesCommand.CanExecute(null).Should().BeFalse();
        card.Value.Text.Should().BeNullOrEmpty();
        card.Value.Other.Should().BeNull();

        Type(harness, "8");
        card.Value.Commit();
        Values(harness, "0x1017", "0x2000").Should().Equal("8", "8");
    }

    [Fact]
    public async Task Values_outside_the_limits_and_for_read_only_entries_are_taken_with_a_word_about_them()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1017", "0x2000", "0x6000");
        MultiSelectionViewModel card = harness.Document.MultiSelection;
        card.HasOutsideLimitsText.Should().BeFalse();
        card.HasUnexpectedValuesText.Should().BeFalse();

        Type(harness, "1500");
        card.Value.Commit().Should().BeTrue();

        card.OutsideLimitsText.Should().Be("Rows with a configured value outside the limits: 1 (0x2000)");
        card.HasOutsideLimitsText.Should().BeTrue();
        card.UnexpectedValuesText.Should().Be("Rows with access type ro or const, where a configured value is not expected: 1 (0x6000)");
        card.HasUnexpectedValuesText.Should().BeTrue();
        Row(harness, "0x2000").Value.Should().Be("1500");
    }

    [Fact]
    public async Task What_was_typed_is_applied_to_the_rows_it_was_typed_for_when_others_are_selected()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1017", "0x2000");
        Type(harness, "7");

        Select(harness, "0x6000", "0x6040");

        Values(harness, "0x1017", "0x2000", "0x6000", "0x6040").Should().Equal("7", "7", null, null);
        harness.Document.SelectedRows.Select(r => r.FullAddress).Should().Equal("0x6000", "0x6040");

        Type(harness, "8");
        harness.Document.GoTo(0x1000, null);

        Values(harness, "0x6000", "0x6040", "0x1000").Should().Equal("8", "8", null);
        harness.Document.MultiSelection.Value.IsEditing.Should().BeFalse();
    }

    [Fact]
    public async Task An_invalid_text_is_dropped_when_the_rows_are_left()
    {
        Harness harness = await OpenAsync();
        Select(harness, "0x1017", "0x2000");
        Type(harness, "many");
        harness.Document.HasTypedText.Should().BeTrue();

        Select(harness, "0x6000", "0x6040");

        harness.Document.MultiSelection.Value.IsEditing.Should().BeFalse();
        harness.Document.History.CanUndo.Should().BeFalse();
    }

    [Theory]
    [InlineData("0x1017", "0x2000", "0x6040")]
    [InlineData("0x6040", "0x1017", "0x2000")]
    public async Task What_was_typed_is_dropped_when_a_search_hides_rows(params string[] addresses)
    {
        // The last one is the primary entry: the search leaves it in the first case and hides it in the second.
        Harness harness = await OpenAsync();
        Select(harness, addresses);
        Type(harness, "7");

        harness.Document.SearchText = "Word";

        harness.Document.MultiSelection.Value.IsEditing.Should().BeFalse();
        harness.Document.History.CanUndo.Should().BeFalse();
        Row(harness, "0x6040").HasConfiguredValue.Should().BeFalse();
    }

    [Fact]
    public async Task Saving_applies_what_was_typed_and_writes_all_rows()
    {
        string path = _files.Copy("sample-node.dcf");
        Harness harness = await OpenAsync(path);
        Select(harness, "0x1017", "0x2000", "0x6040");
        Type(harness, "250");
        harness.Main.CanSave.Should().BeTrue();

        await harness.Main.SaveCommand.ExecuteAsync(null);

        string saved = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        saved.Split("ParameterValue=250").Should().HaveCount(4, "three rows have it");
        saved.Should().NotContain("ParameterValue=500");
    }

    [Fact]
    public async Task An_EDS_and_a_selection_of_rows_with_sub_objects_have_no_value_to_set()
    {
        Harness harness = await OpenAsync(Harness.TestFile("sample-device.eds"));
        Select(harness, "0x1017", "0x2000");
        MultiSelectionViewModel card = harness.Document.MultiSelection;

        card.Value.CanEdit.Should().BeFalse();
        card.UseDefaultsCommand.CanExecute(null).Should().BeFalse();
        card.RemoveValuesCommand.CanExecute(null).Should().BeFalse();
        card.Value.BeginEdit();
        card.Value.IsEditing.Should().BeFalse();
    }
}

using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>The default value and the limits of several selected rows: one for all, or none.</summary>
public sealed class MultiSelectionDefaultsTests
{
    // Of sample-node.dcf: 0x1017 is UNSIGNED16 with the default 0; 0x2000 is INTEGER16 with the limits
    // -1000 and 1000 and the default 0; 0x6040 is UNSIGNED16 without either; 0x1018 is a RECORD.
    private static async Task<Harness> OpenAsync(params string[] addresses)
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        harness.Document.IsTableView = true;
        Select(harness, addresses);
        return harness;
    }

    private static ObjectEntryViewModel Row(Harness harness, string address) => harness.Document.Rows.Single(r => r.FullAddress == address);

    private static void Select(Harness harness, params string[] addresses)
        => harness.Document.SelectRows(addresses.Select(a => Row(harness, a)).ToArray());

    private static void Type(SelectionValueFieldViewModel field, string text)
    {
        field.BeginEdit();
        field.IsEditing.Should().BeTrue();
        field.EditText = text;
    }

    [Fact]
    public async Task A_default_value_is_set_for_all_rows_that_can_have_one_as_one_change()
    {
        Harness harness = await OpenAsync("0x1017", "0x1018", "0x2000", "0x6040");
        MultiSelectionViewModel card = harness.Document.MultiSelection;
        card.CanChangeDefaults.Should().BeTrue();
        (card.DefaultValue.Text, card.DefaultValue.Other).Should().Be((null, "Mixed"));

        Type(card.DefaultValue, " 0x64 ");
        (harness.Document.IsEditingValue, harness.Document.HasTypedText).Should().Be((true, true));
        harness.Document.CommitEditing().Should().BeTrue();

        string?[] Defaults() => [.. new[] { "0x1017", "0x2000", "0x6040" }.Select(a => Row(harness, a).DefaultValue)];
        Defaults().Should().Equal("0x64", "0x64", "0x64");
        Row(harness, "0x1017").Value.Should().Be("500", "the configured value is another attribute");
        (card.DefaultValue.Text, card.DefaultValue.Other).Should().Be(("0x64", "100"));
        harness.Document.History.Position.Should().Be(1);
        harness.Main.UndoText.Should().Contain("Set DefaultValue of 3 objects");

        harness.Document.Undo();
        Defaults()[..2].Should().Equal("0", "0");
        Defaults()[2].Should().BeNullOrEmpty();
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task Nothing_is_said_about_limits_where_no_row_can_have_one()
    {
        Harness harness = await OpenAsync("0x1017");
        foreach (string index in new[] { "2001", "2002" })
        {
            harness.Document.BeginAddObject();
            StructureFormViewModel form = harness.Document.StructureForm!;
            (form.IndexText, form.Name, form.SelectedObjectType) = (index, "Firmware", "DOMAIN");
            form.SubmitCommand.Execute(null);
        }

        Select(harness, "0x2001", "0x2002");

        MultiSelectionViewModel card = harness.Document.MultiSelection;
        (card.DefaultValue.CanEdit, card.LowLimit.CanEdit).Should().Be((true, false), "a DOMAIN has no limits");
        card.HasLimitsAppliesText.Should().BeFalse();

        Select(harness, "0x1017", "0x2001");
        card.HasLimitsAppliesText.Should().BeTrue();
    }

    [Fact]
    public async Task A_limit_one_row_cannot_hold_changes_none()
    {
        Harness harness = await OpenAsync("0x1017", "0x2000");
        SelectionValueFieldViewModel limit = harness.Document.MultiSelection.HighLimit;

        Type(limit, "40000");
        limit.Commit().Should().BeFalse();

        limit.ErrorText.Should().StartWith("No row was changed. 0x2000: The value does not fit the data type.");
        harness.Localizer.SetLanguage("de");
        limit.ErrorText.Should().StartWith("Keine Zeile wurde geändert.");
        harness.Document.History.CanUndo.Should().BeFalse();

        Select(harness, "0x2000", "0x6040");
        limit.IsEditing.Should().BeFalse("it was typed for other rows");
        Row(harness, "0x2000").HighLimit.Should().Be("1000");
    }

    [Fact]
    public async Task Both_limits_go_in_one_step_and_come_back()
    {
        Harness harness = await OpenAsync("0x1017", "0x2000", "0x6040");
        MultiSelectionViewModel card = harness.Document.MultiSelection;
        Type(card.LowLimit, "0");
        card.LowLimit.Commit().Should().BeTrue();
        harness.Main.UndoText.Should().Contain("Set LowLimit of 3 objects");

        card.RemoveLimitsCommand.Execute(null);

        harness.Document.SelectedRows.Should().OnlyContain(r => string.IsNullOrEmpty(r.LowLimit) && string.IsNullOrEmpty(r.HighLimit));
        harness.Main.UndoText.Should().Contain("Remove LowLimit, HighLimit of 3 objects");
        card.RemoveLimitsCommand.CanExecute(null).Should().BeFalse();

        harness.Document.Undo();
        harness.Document.Undo();
        (Row(harness, "0x2000").LowLimit, Row(harness, "0x2000").HighLimit).Should().Be(("-1000", "1000"));
        Row(harness, "0x1017").LowLimit.Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task Default_values_are_removed_where_there_are_any()
    {
        Harness harness = await OpenAsync("0x1017", "0x2000", "0x6040");
        harness.Document.MultiSelection.RemoveDefaultsCommand.Execute(null);

        harness.Document.SelectedRows.Should().HaveCount(3).And.OnlyContain(r => string.IsNullOrEmpty(r.DefaultValue));
        harness.Main.UndoText.Should().Contain("Remove DefaultValue of 2 objects");
        harness.Document.MultiSelection.RemoveDefaultsCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task A_device_type_has_them_too()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("safety-encoder.eds"));
        harness.Document.IsTableView = true;
        Select(harness, "0x6120", "0x6121");

        MultiSelectionViewModel card = harness.Document.MultiSelection;
        (card.CanChangeDefaults, card.Value.CanEdit).Should().Be((true, false));
        Type(card.HighLimit, "100");
        card.HighLimit.Commit().Should().BeTrue();

        harness.Document.SelectedRows.Should().HaveCount(2).And.OnlyContain(r => r.HighLimit == "100");
    }
}

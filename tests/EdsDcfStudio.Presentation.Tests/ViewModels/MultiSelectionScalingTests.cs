using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Changing the configured values of several selected rows of a DCF by a factor and an offset.</summary>
public sealed class MultiSelectionScalingTests
{
    // Of sample-node.dcf: 0x1017 and 0x6040 are UNSIGNED16, 0x2000 is INTEGER16, 0x1001 is UNSIGNED8.
    private static async Task<(Harness Harness, SelectionScalingViewModel Scaling)> OpenAsync(params (string Address, string Value)[] values)
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        harness.Document.IsTableView = true;
        foreach ((string address, string value) in values)
        {
            harness.Document.SelectRows([Row(harness, address)]);
            harness.Document.SetValueOfSelectedRows(value);
        }

        return (harness, harness.Document.MultiSelection.Scaling);
    }

    private static ObjectEntryViewModel Row(Harness harness, string address)
        => harness.Document.Rows.Single(r => r.FullAddress == address);

    private static void Select(Harness harness, params string[] addresses)
        => harness.Document.SelectRows(addresses.Select(a => Row(harness, a)).ToArray());

    private static string?[] Values(Harness harness, params string[] addresses) => [.. addresses.Select(a => Row(harness, a).Value)];

    [Fact]
    public async Task Every_number_is_multiplied_and_added_to_as_one_change()
    {
        (Harness harness, SelectionScalingViewModel scaling) = await OpenAsync(("0x2000", "0x0A"), ("0x6040", "7"));
        int before = harness.Document.History.Position;
        Select(harness, "0x1017", "0x1018", "0x2000", "0x6040");
        scaling.IsVisible.Should().BeTrue();
        scaling.HasPreview.Should().BeFalse();
        scaling.HasError.Should().BeFalse();
        scaling.ApplyCommand.CanExecute(null).Should().BeFalse();

        scaling.Factor = "1,5";
        scaling.Offset = " -2 ";

        scaling.PreviewText.Should().Be(string.Join(Environment.NewLine, "0x1017: 500 → 748", "0x2000: 0x0A → 0x0D", "0x6040: 7 → 9"));
        scaling.HasNote.Should().BeTrue();
        scaling.NoteText.Should().Contain("Applies to 3 of 4 selected rows.").And.Contain("rounded to a whole number: 1 (0x6040)");
        scaling.ApplyCommand.Execute(null);

        Values(harness, "0x1017", "0x2000", "0x6040").Should().Equal("748", "0x0D", "9");
        harness.Document.History.Position.Should().Be(before + 1);
        harness.Main.UndoText.Should().Contain("Change configured value of 3 objects");
        scaling.Factor.Should().BeEmpty("pressed again, the button would change the values again");
        scaling.Offset.Should().BeEmpty();
        scaling.HasPreview.Should().BeFalse();

        harness.Document.Undo();
        Values(harness, "0x1017", "0x2000", "0x6040").Should().Equal("500", "0x0A", "7");
    }

    [Fact]
    public async Task A_result_outside_the_limits_is_told_beforehand_and_can_be_applied()
    {
        // The limits of 0x2000 are -1000 and 1000.
        (Harness harness, SelectionScalingViewModel scaling) = await OpenAsync(("0x2000", "600"), ("0x6040", "7"));
        Select(harness, "0x2000", "0x6040");

        scaling.Factor = "2";

        scaling.NoteText.Should().Be("Results outside the limits: 1 (0x2000)");
        scaling.ApplyCommand.Execute(null);
        Values(harness, "0x2000", "0x6040").Should().Equal("1200", "14");
    }

    [Fact]
    public async Task A_result_one_row_cannot_hold_changes_none()
    {
        (Harness harness, SelectionScalingViewModel scaling) = await OpenAsync(("0x1001", "200"), ("0x2000", "10"));
        Select(harness, "0x1001", "0x2000");

        scaling.Factor = "2";

        scaling.HasError.Should().BeTrue();
        scaling.ErrorText.Should().StartWith("No row was changed. 0x1001: The value does not fit the data type.");
        scaling.HasPreview.Should().BeFalse();
        scaling.ApplyCommand.CanExecute(null).Should().BeFalse();

        harness.Localizer.SetLanguage("de");
        scaling.ErrorText.Should().StartWith("Keine Zeile");
    }

    [Theory]
    [InlineData("0", "")]
    [InlineData("x", "")]
    [InlineData("", "1e3")]
    public async Task Only_numbers_and_a_factor_other_than_0_are_taken(string factor, string offset)
    {
        (Harness harness, SelectionScalingViewModel scaling) = await OpenAsync(("0x2000", "10"));
        Select(harness, "0x1017", "0x2000");

        scaling.Factor = factor;
        scaling.Offset = offset;

        scaling.ErrorText.Should().Be("The factor and the addend must be numbers, and the factor not 0.");
        scaling.ApplyCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Rows_without_a_number_offer_nothing_to_calculate()
    {
        (Harness harness, SelectionScalingViewModel scaling) = await OpenAsync(("0x2000", "$NODEID+1"));

        Select(harness, "0x2000", "0x6040");

        scaling.IsVisible.Should().BeFalse();
        scaling.Offset = "5";
        scaling.HasPreview.Should().BeFalse();
    }

    [Fact]
    public async Task A_change_too_small_for_the_data_type_changes_nothing()
    {
        (Harness harness, SelectionScalingViewModel scaling) = await OpenAsync(("0x2000", "10"));
        Select(harness, "0x1017", "0x2000");

        scaling.Offset = "0.2";

        scaling.HasPreview.Should().BeFalse();
        scaling.NoteText.Should().StartWith("Results rounded to a whole number: 2");
    }

    [Fact]
    public async Task A_value_typed_above_is_applied_first_and_an_invalid_one_stops_the_change()
    {
        (Harness harness, SelectionScalingViewModel scaling) = await OpenAsync(("0x2000", "10"));
        Select(harness, "0x1017", "0x2000");
        scaling.Factor = "2";
        harness.Document.MultiSelection.Value.BeginEdit();
        harness.Document.MultiSelection.Value.EditText = "x";

        scaling.ApplyCommand.Execute(null);
        Values(harness, "0x1017", "0x2000").Should().Equal("500", "10");

        harness.Document.MultiSelection.Value.EditText = "30";
        scaling.ApplyCommand.Execute(null);
        Values(harness, "0x1017", "0x2000").Should().Equal("60", "60");

        scaling.Factor = "2";
        harness.Document.MultiSelection.Value.BeginEdit();
        harness.Document.MultiSelection.Value.EditText = "30000";
        scaling.ApplyCommand.Execute(null);
        Values(harness, "0x1017", "0x2000").Should().Equal(["30000", "30000"], "60000 is too much for 0x2000");
        scaling.HasError.Should().BeTrue();
    }
}

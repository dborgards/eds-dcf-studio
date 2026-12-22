using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>A configured value of a DCF outside <c>LowLimit</c> and <c>HighLimit</c> is taken and warned about.</summary>
public sealed class ConfiguredValueLimitsTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    // sample-node.dcf: node-ID 5; 0x2000 is an INTEGER16 of -1000 … 1000 without a configured value.
    private async Task<Harness> OpenAsync(Func<string, string>? change = null)
    {
        string path = _files.Copy("sample-node.dcf");
        if (change is not null)
        {
            string text = File.ReadAllText(path).ReplaceLineEndings("\n");
            File.WriteAllText(path, change(text));
        }

        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        return harness;
    }

    private static ObjectEntryViewModel Select(Harness harness, ushort index, byte? subIndex = null)
    {
        harness.Document.GoTo(index, subIndex).Should().BeTrue();
        return harness.Document.SelectedEntry!;
    }

    private static bool Type(ObjectFieldViewModel field, string text)
    {
        field.BeginEdit();
        field.IsEditing.Should().BeTrue();
        field.EditText = text;
        return field.Commit();
    }

    private static string? Configured(Harness harness, ushort index)
        => harness.Document.Document.ObjectDictionary.Objects[index].ParameterValue;

    private static Func<string, string> Give(string section, string line)
        => text => text.Replace($"[{section}]\n", $"[{section}]\n{line}\n", StringComparison.Ordinal);

    [Theory]
    [InlineData("-1000")]
    [InlineData("1000")]
    [InlineData("0xFC18")]
    public async Task A_value_within_the_limits_is_taken(string text)
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x2000);

        Type(entry.ValueField, text).Should().BeTrue();

        Configured(harness, 0x2000).Should().Be(text);
        harness.Document.Issues.Should().BeEmpty();
    }

    [Theory]
    [InlineData("1001")]
    [InlineData("-1001")]
    [InlineData("0x3E9")]
    public async Task A_value_outside_the_limits_is_taken_with_a_warning(string text)
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x2000);

        Type(entry.ValueField, text).Should().BeTrue();

        Configured(harness, 0x2000).Should().Be(text);
        entry.IsOutsideConfiguredRange.Should().BeTrue();
        entry.ConfiguredRangeText.Should().Be("Outside the limits: -1000\u00A0…\u00A01000");
        harness.Document.IsModified.Should().BeTrue();
        ValidationIssueViewModel issue = harness.Document.Issues.Should().ContainSingle().Which;
        issue.Code.Should().Be("VAL004");
        issue.IsNewSinceSave.Should().BeTrue();
        new DeviceDocumentService().GetPendingText(harness.Document.Document).Text.Should().Contain($"ParameterValue={text}");

        harness.Document.Undo();
        harness.Document.History.CanUndo.Should().BeFalse("the edit is one step");
        entry.IsOutsideConfiguredRange.Should().BeFalse();
        harness.Document.Issues.Should().BeEmpty();
    }

    [Fact]
    public async Task The_warning_goes_with_a_value_within_the_limits()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x2000);
        Type(entry.ValueField, "5000").Should().BeTrue();
        entry.IsOutsideConfiguredRange.Should().BeTrue();

        Type(entry.ValueField, "500").Should().BeTrue();

        entry.IsOutsideConfiguredRange.Should().BeFalse();
        entry.ConfiguredRangeText.Should().StartWith("Allowed by the limits");
        harness.Document.Issues.Should().BeEmpty();
    }

    [Fact]
    public async Task The_warning_follows_the_language()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x2000);
        Type(entry.ValueField, "5000").Should().BeTrue();

        harness.Main.Settings.SelectedLanguage = harness.Main.Settings.Languages.Single(l => l.Tag == "de");

        entry.ConfiguredRangeText.Should().Be("Außerhalb der Grenzwerte: -1000\u00A0…\u00A01000");
    }

    [Fact]
    public async Task A_value_that_does_not_fit_the_data_type_is_still_said_to_be_that()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x2000);

        Type(entry.ValueField, "40000").Should().BeFalse();

        entry.ValueField.ErrorText.Should().Be("The value does not fit the data type. Allowed: -32768 … 32767.");
    }

    [Fact]
    public async Task Only_entries_with_limits_show_a_range()
    {
        Harness harness = await OpenAsync();

        Select(harness, 0x2000).HasConfiguredRange.Should().BeTrue();
        Select(harness, 0x1017).HasConfiguredRange.Should().BeFalse("the data type's range is shown already");
    }

    [Fact]
    public async Task Limits_and_values_with_the_node_id_are_evaluated()
    {
        Harness harness = await OpenAsync(Give("1017", "LowLimit=$NODEID+0x100\nHighLimit=$NODEID+0x200"));
        ObjectEntryViewModel entry = Select(harness, 0x1017);

        entry.ConfiguredRangeText.Should().EndWith("261\u00A0…\u00A0517");
        Type(entry.ValueField, "$NODEID+0x201").Should().BeTrue();
        entry.IsOutsideConfiguredRange.Should().BeTrue();
        Type(entry.ValueField, "$NODEID+0x100").Should().BeTrue();
        entry.IsOutsideConfiguredRange.Should().BeFalse();

        Configured(harness, 0x1017).Should().Be("$NODEID+0x100");
    }

    [Fact]
    public async Task A_formula_the_data_type_cannot_hold_is_taken_with_a_warning()
    {
        Harness harness = await OpenAsync(Give("1001", "LowLimit=0\nHighLimit=100"));
        ObjectEntryViewModel entry = Select(harness, 0x1001);

        Type(entry.ValueField, "$NODEID+0x200").Should().BeTrue();

        Configured(harness, 0x1001).Should().Be("$NODEID+0x200");
        entry.IsOutsideConfiguredRange.Should().BeTrue();
    }

    [Fact]
    public async Task An_empty_text_removes_the_value_and_is_not_held_against_the_limits()
    {
        Harness harness = await OpenAsync(Give("2000", "LowLimit=10\nParameterValue=20").Then(t => t.Replace("LowLimit=-1000\n", string.Empty)));
        ObjectEntryViewModel entry = Select(harness, 0x2000);

        Type(entry.ValueField, "  ").Should().BeTrue();

        Configured(harness, 0x2000).Should().BeNull();
        string saved = new DeviceDocumentService().GetPendingText(harness.Document.Document).Text!;
        saved[saved.IndexOf("[2000]", StringComparison.Ordinal)..].Should().NotContain("ParameterValue");

        harness.Document.Undo();
        Configured(harness, 0x2000).Should().Be("20");
    }

    [Fact]
    public async Task A_value_the_file_has_outside_the_limits_can_be_left_or_corrected()
    {
        Harness harness = await OpenAsync(Give("2000", "ParameterValue=5000"));
        ObjectEntryViewModel entry = Select(harness, 0x2000);
        harness.Document.Issues.Should().ContainSingle().Which.Code.Should().Be("VAL004");

        Type(entry.ValueField, "5000").Should().BeTrue("nothing new was typed");
        harness.Document.History.CanUndo.Should().BeFalse();

        entry.IsOutsideConfiguredRange.Should().BeTrue("the file's value is warned about as well");
        Type(entry.ValueField, "500").Should().BeTrue();
        entry.IsOutsideConfiguredRange.Should().BeFalse();

        Configured(harness, 0x2000).Should().Be("500");
        harness.Document.Issues.Should().BeEmpty();
    }

    [Fact]
    public async Task A_configured_value_is_undone_and_redone()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x2000);
        Type(entry.ValueField, "7").Should().BeTrue();

        harness.Document.Undo();
        Configured(harness, 0x2000).Should().BeNullOrEmpty();
        harness.Document.IsModified.Should().BeFalse();

        harness.Document.Redo();
        Configured(harness, 0x2000).Should().Be("7");
        entry.ValueField.Text.Should().Be("7");
    }

    [Theory]
    [InlineData(ObjectField.HighLimit, "100")]
    [InlineData(ObjectField.LowLimit, "600")]
    public async Task A_limit_changed_past_the_configured_value_is_taken_and_reported_as_for_a_default(ObjectField which, string limit)
    {
        Harness harness = await OpenAsync(Give("2000", "ParameterValue=500"));
        ObjectEntryViewModel entry = Select(harness, 0x2000);
        ObjectFieldViewModel field = which == ObjectField.HighLimit ? entry.HighLimitField : entry.LowLimitField;

        Type(field, limit).Should().BeTrue();

        // Raising the low limit puts the default (0) outside it as well: VAL003 comes with it.
        ValidationIssueViewModel issue = harness.Document.Issues.Should().ContainSingle(i => i.Code == "VAL004").Which;
        issue.IsNewSinceSave.Should().BeTrue();
        entry.ConfiguredRangeText.Should().Contain(limit, "the range follows the limit");

        harness.Document.Undo();
        harness.Document.Issues.Should().BeEmpty();
    }

    [Theory]
    [InlineData("ro")]
    [InlineData("const")]
    public async Task A_value_for_an_entry_that_takes_none_gets_a_hint_not_a_refusal(string access)
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        entry.ConfiguredAccessHint.Should().BeEmpty("0x1017 is rw");
        entry.SelectedAccess = access;

        Type(entry.ValueField, "600").Should().BeTrue();

        entry.ConfiguredAccessHint.Should().Be($"A configured value is not expected for an entry with access type {access}.");
        Type(entry.ValueField, string.Empty).Should().BeTrue();
        entry.HasConfiguredAccessHint.Should().BeFalse("without a value there is nothing to say");
    }

    // A configured value is set on one entry at a time; what several rows share is the access type.
    [Fact]
    public async Task Setting_the_access_type_of_several_rows_shows_the_hint_on_each_with_a_value()
    {
        Harness harness = await OpenAsync(Give("2000", "ParameterValue=5"));
        DocumentViewModel document = harness.Document;
        document.IsTableView = true;
        ObjectEntryViewModel[] rows = [.. document.Rows.Where(r => r.Index is 0x1017 or 0x2000 or 0x6040)];
        document.SelectRows(rows);

        document.SetAccessOfSelectedRows("const");

        rows.Where(r => r.HasConfiguredAccessHint).Select(r => r.Index).Should().Equal(0x1017, 0x2000);
    }

    [Fact]
    public async Task An_eds_has_no_range_for_configured_values()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));

        Select(harness, 0x2000).HasConfiguredRange.Should().BeFalse();
    }
}

file static class Changes
{
    public static Func<string, string> Then(this Func<string, string> first, Func<string, string> second)
        => text => second(first(text));
}

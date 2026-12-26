using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Changing the object type and the data type in the details, with undo and redo.</summary>
public sealed class RetypingTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    private async Task<Harness> OpenAsync(string testFile = "sample-device.eds")
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(_files.Copy(testFile));
        return harness;
    }

    private static ObjectEntryViewModel Select(Harness harness, ushort index, byte? subIndex = null)
    {
        harness.Document.GoTo(index, subIndex).Should().BeTrue();
        return harness.Document.SelectedEntry!;
    }

    private static void Choose(ChoiceFieldViewModel field, string choice)
    {
        field.BeginEdit();
        field.IsEditing.Should().BeTrue();
        field.Choose(choice);
        field.IsEditing.Should().BeFalse();
    }

    [Fact]
    public async Task Another_data_type_is_one_change_that_can_be_taken_back_and_made_again()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel before = Select(harness, 0x2000);
        before.DataTypeField.Choices.Should().Contain(["INTEGER16", "UNSIGNED8"]);
        before.ShowDataTypeChip.Should().BeFalse();

        Choose(before.DataTypeField, "UNSIGNED8");

        ObjectEntryViewModel after = harness.Document.SelectedEntry!;
        after.FullAddress.Should().Be("0x2000");
        after.DataType.Should().Be("UNSIGNED8");
        after.DataTypeField.Text.Should().Be("UNSIGNED8");
        after.DefaultValue.Should().Be("0");
        after.LowLimit.Should().BeNull();
        after.HighLimit.Should().BeNull();
        after.Access.Should().Be("rww");
        after.PdoMapping.Should().BeTrue();
        after.ValueRangeText.Should().Be("0 … 255");
        harness.Document.Rows.Should().Contain(after).And.NotContain(before);
        harness.Document.History.Position.Should().Be(1);
        harness.Main.UndoText.Should().Be("Undo: Change data type of 0x2000");

        harness.Document.Undo();

        harness.Document.SelectedEntry.Should().BeSameAs(before);
        before.LowLimit.Should().Be("-1000");
        harness.Document.IsModified.Should().BeFalse();

        harness.Document.Redo();

        harness.Document.SelectedEntry.Should().BeSameAs(after);
    }

    [Fact]
    public async Task A_VAR_made_an_ARRAY_gets_its_elements_and_stays_selected_and_expanded()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel variable = Select(harness, 0x2000);
        variable.ObjectTypeField.Choices.Should().Equal("VAR", "ARRAY", "RECORD", "DOMAIN");

        Choose(variable.ObjectTypeField, "ARRAY");

        ObjectEntryViewModel array = harness.Document.SelectedEntry!;
        array.FullAddress.Should().Be("0x2000");
        array.ObjectType.Should().Be("ARRAY");
        array.Children.OfType<ObjectEntryViewModel>().Select(c => c.FullAddress).Should().Equal("0x2000:00", "0x2000:01");
        array.DataTypeField.Text.Should().Be("INTEGER16", "it is the one of the element");
        array.CanEditFlags.Should().BeFalse();
        harness.Document.Entries.Should().HaveCount(harness.Document.Entries.Count(e => e.Index != 0x2000) + 3);
        harness.Main.UndoText.Should().Be("Undo: Change object type of 0x2000");

        array.IsExpanded = true;
        Choose(array.DataTypeField, "REAL32");

        ObjectEntryViewModel real = harness.Document.SelectedEntry!;
        real.IsExpanded.Should().BeTrue();
        real.Children.OfType<ObjectEntryViewModel>().Select(c => c.DataType).Should().Equal("UNSIGNED8", "REAL32");

        harness.Document.Undo();
        harness.Document.Undo();

        harness.Document.SelectedEntry.Should().BeSameAs(variable);
        variable.Children.Should().BeEmpty();
    }

    [Fact]
    public async Task Several_elements_made_a_VAR_are_named_in_the_status_line_and_come_back()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel record = Select(harness, 0x1018);
        int elements = record.Children.Count - 1;
        elements.Should().BeGreaterThan(1);

        Choose(record.ObjectTypeField, "VAR");

        harness.Document.SelectedEntry!.ObjectType.Should().Be("VAR");
        harness.Main.StatusText.Should().Contain(
            $"0x1018 is now a VAR with the value of 0x1018:01. Other sub-objects removed: {elements - 1}. Undo brings them back.");

        harness.Main.UndoCommand.Execute(null);

        harness.Document.SelectedEntry.Should().BeSameAs(record);
        harness.Main.StatusText.Should().Be("0x1018 restored.");
        record.Children.Should().HaveCount(elements + 1);
    }

    [Fact]
    public async Task An_ARRAY_without_elements_becomes_a_VAR_and_says_nothing_of_any()
    {
        Harness harness = await OpenAsync();
        harness.Main.AddObjectCommand.Execute(null);
        StructureFormViewModel form = harness.Document.StructureForm!;
        (form.IndexText, form.Name, form.SelectedObjectType) = ("2001", "Empty", "ARRAY");
        form.SubmitCommand.Execute(null);

        Choose(harness.Document.SelectedEntry!.ObjectTypeField, "VAR");

        harness.Document.SelectedEntry!.DataType.Should().Be("UNSIGNED32");
        harness.Main.StatusText.Should().NotContain("is now a VAR");
    }

    [Fact]
    public async Task A_selected_element_that_goes_leaves_the_object_selected()
    {
        Harness harness = await OpenAsync();
        Choose(Select(harness, 0x2000).ObjectTypeField, "ARRAY");
        Choose(harness.Document.SelectedEntry!.ObjectTypeField, "VAR");

        harness.Document.SelectedEntry!.ObjectType.Should().Be("VAR");
        harness.Document.Entries.Should().NotContain(e => e.Index == 0x2000 && e.IsSubObject);
        harness.Document.History.Position.Should().Be(2);
    }

    [Fact]
    public async Task A_sub_object_of_a_RECORD_keeps_the_selection_and_an_earlier_edit_stays_undoable()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel one = Select(harness, 0x1018, 1);
        one.ObjectTypeField.CanEdit.Should().BeFalse();
        one.DefaultValueField.BeginEdit();
        one.DefaultValueField.EditText = "300";
        one.DefaultValueField.Commit();

        Choose(one.DataTypeField, "UNSIGNED8");

        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1018:01");
        harness.Document.SelectedEntry.DefaultValue.Should().BeNull();
        harness.Main.UndoText.Should().Be("Undo: Change data type of 0x1018:01");

        harness.Document.Undo();
        harness.Document.Undo();

        harness.Document.SelectedEntry.Should().BeSameAs(one);
        one.DefaultValue.Should().Be("0x00000001");
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task Typed_text_is_applied_before_the_list_opens_and_invalid_text_keeps_it_closed()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        entry.DefaultValueField.BeginEdit();
        entry.DefaultValueField.EditText = "70000";

        entry.DataTypeField.BeginEdit();

        entry.DataTypeField.IsEditing.Should().BeFalse();
        entry.DefaultValueField.HasError.Should().BeTrue();
        harness.Document.History.CanUndo.Should().BeFalse();

        entry.DefaultValueField.EditText = "300";
        entry.DataTypeField.BeginEdit();

        entry.DataTypeField.IsEditing.Should().BeTrue();
        entry.DefaultValueField.IsEditing.Should().BeFalse();
        entry.IsEditing.Should().BeTrue();
        entry.DataTypeField.Choose("UNSIGNED8");

        harness.Document.History.Position.Should().Be(2);
        harness.Document.SelectedEntry!.DefaultValue.Should().BeNull("300 does not fit");
    }

    [Fact]
    public async Task One_editor_at_a_time_and_a_choice_of_the_same_value_changes_nothing()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        entry.ObjectTypeField.BeginEdit();

        entry.NameField.BeginEdit();

        entry.ObjectTypeField.IsEditing.Should().BeFalse();
        entry.NameField.IsEditing.Should().BeTrue();

        Choose(entry.DataTypeField, "UNSIGNED16");
        entry.NameField.IsEditing.Should().BeFalse();
        entry.DataTypeField.Choose("BOOLEAN");

        harness.Document.History.CanUndo.Should().BeFalse("the list was closed");

        entry.DataTypeField.BeginEdit();
        harness.Document.CancelEditing();

        entry.IsEditing.Should().BeFalse();
    }

    [Theory]
    [InlineData("roundtrip/lf.xdd")]
    public async Task A_locked_document_offers_neither(string file)
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile(file));
        harness.Document.SetLocked(true);
        ObjectEntryViewModel entry = Select(harness, 0x2000);

        entry.ObjectTypeField.CanEdit.Should().BeFalse();
        entry.DataTypeField.CanEdit.Should().BeFalse();
        entry.ShowTypeEditors.Should().BeFalse();
        entry.ShowObjectTypeChip.Should().BeTrue();
        entry.ShowDataTypeChip.Should().BeTrue();

        entry.DataTypeField.BeginEdit();

        entry.DataTypeField.IsEditing.Should().BeFalse();
    }

    [Fact]
    public async Task The_change_is_saved_and_can_be_taken_back_after_the_save()
    {
        Harness harness = await OpenAsync();
        Choose(Select(harness, 0x2000).ObjectTypeField, "RECORD");

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Document.IsModified.Should().BeFalse();
        (await File.ReadAllTextAsync(harness.Document.Document.FilePath!, TestContext.Current.CancellationToken))
            .Should().Contain("[2000sub1]");

        harness.Document.Undo();
        await harness.Main.SaveCommand.ExecuteAsync(null);

        (await File.ReadAllTextAsync(harness.Document.Document.FilePath!, TestContext.Current.CancellationToken))
            .Should().NotContain("[2000sub1]");
    }

    private async Task<Harness> OpenWithOwnValueAsync(string line)
    {
        string path = _files.Copy("roundtrip/lf.eds");
        string text = (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken))
            .Replace("SupportedObjects=1\n1=0x2000", "SupportedObjects=2\n1=0x2000\n2=0x2100", StringComparison.Ordinal);
        string sections = $"\n[2100]\nParameterName=Own\nObjectType=0x8\nSubNumber=2\n{line}\n\n"
            + "[2100sub0]\nParameterName=Count\nObjectType=0x7\nDataType=0x0005\nAccessType=ro\nDefaultValue=1\nPDOMapping=0\n\n"
            + "[2100sub1]\nParameterName=One\nObjectType=0x7\nDataType=0x0007\nAccessType=rw\nPDOMapping=0\n";
        await File.WriteAllTextAsync(path, text + sections, TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        return harness;
    }

    [Theory]
    [InlineData("DefaultValue=5")]
    [InlineData("LowLimit=1")]
    [InlineData("HighLimit=9")]
    public async Task An_ARRAY_with_a_value_of_its_own_becomes_a_VAR_and_the_line_leaves_the_file(string line)
    {
        Harness harness = await OpenWithOwnValueAsync(line);
        ObjectEntryViewModel array = Select(harness, 0x2100);

        array.ObjectTypeField.Choices.Should().Equal("VAR", "ARRAY", "RECORD");

        Choose(array.ObjectTypeField, "VAR");
        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Document.IsModified.Should().BeFalse();
        harness.Document.Document.SourceText.Should().NotContain(line);
    }

    [Fact]
    public async Task An_ARRAY_with_a_DataType_of_its_own_offers_VAR_but_no_element_type()
    {
        Harness harness = await OpenWithOwnValueAsync("DataType=0x0007");
        ObjectEntryViewModel array = Select(harness, 0x2100);

        array.ObjectTypeField.Choices.Should().Equal("VAR", "ARRAY", "RECORD");
        array.DataTypeField.CanEdit.Should().BeFalse();
        array.ShowDataTypeChip.Should().BeTrue();
    }

    [Fact]
    public async Task The_index_of_a_removed_object_with_values_of_its_own_takes_no_ARRAY_until_saved()
    {
        Harness harness = await OpenWithOwnValueAsync("LowLimit=1");
        Select(harness, 0x2100);
        harness.Main.RemoveEntryCommand.Execute(null);
        harness.Main.AddObjectCommand.Execute(null);
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.IndexText = "2100";
        form.Name = "New";
        form.SelectedObjectType = "ARRAY";

        form.SubmitCommand.Execute(null);

        harness.Document.StructureForm.Should().BeSameAs(form);
        form.ErrorText.Should().Be(harness.Localizer["Form_Error_IndexKeepsValues"]);

        // The message follows the object type: a VAR replaces the old lines.
        form.SelectedObjectType = "VAR";
        form.ErrorText.Should().BeEmpty();
        form.SelectedObjectType = "ARRAY";
        form.ErrorText.Should().Be(harness.Localizer["Form_Error_IndexKeepsValues"]);

        form.CancelCommand.Execute(null);
        await harness.Main.SaveCommand.ExecuteAsync(null);
        harness.Main.AddObjectCommand.Execute(null);
        form = harness.Document.StructureForm!;
        form.IndexText = "2100";
        form.Name = "New";
        form.SelectedObjectType = "ARRAY";
        form.SubmitCommand.Execute(null);

        harness.Document.StructureForm.Should().BeNull();
    }

    [Fact]
    public async Task The_index_of_a_removed_object_with_values_of_its_own_takes_a_VAR_at_once()
    {
        Harness harness = await OpenWithOwnValueAsync("LowLimit=1");
        Select(harness, 0x2100);
        harness.Main.RemoveEntryCommand.Execute(null);
        harness.Main.AddObjectCommand.Execute(null);
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.IndexText = "2100";
        form.Name = "New";

        form.SubmitCommand.Execute(null);
        harness.Document.StructureForm.Should().BeNull();
        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Document.IsModified.Should().BeFalse();
        harness.Document.Document.SourceText.Should().NotContain("LowLimit=1");
    }
}

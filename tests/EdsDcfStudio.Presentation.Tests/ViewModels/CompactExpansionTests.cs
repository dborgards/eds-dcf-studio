using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Expanding an object stored with <c>CompactSubObj</c>, and what is possible afterwards.</summary>
public sealed class CompactExpansionTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    // 2100h: a compact ARRAY with a name; 2200h: one that stays compact.
    private static string Eds(int count = 3)
        => "[FileInfo]\nFileName=compact.eds\nFileVersion=1\nFileRevision=0\nEDSVersion=4.0\n\n"
            + "[DeviceInfo]\nVendorName=Vendor\nProductName=Product\n\n"
            + "[MandatoryObjects]\nSupportedObjects=0\n\n[OptionalObjects]\nSupportedObjects=0\n\n"
            + "[ManufacturerObjects]\nSupportedObjects=2\n1=0x2100\n2=0x2200\n\n"
            + "[2100]\nParameterName=Compact\nObjectType=0x8\nDataType=0x0007\nAccessType=rw\nPDOMapping=0\n"
            + $"CompactSubObj={count}\n\n[2100Name]\nNrOfEntries=1\n1=first\n\n"
            + "[2200]\nParameterName=Other\nObjectType=0x8\nDataType=0x0005\nAccessType=ro\nPDOMapping=0\nCompactSubObj=2\n";

    private string Write(string name, string text)
    {
        string path = Path.Join(_files.Directory, name);
        File.WriteAllText(path, text);
        return path;
    }

    private async Task<Harness> OpenAsync()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Write("compact.eds", Eds()));
        return harness;
    }

    private static ObjectEntryViewModel Select(Harness harness, ushort index, byte? subIndex = null)
    {
        harness.Document.GoTo(index, subIndex).Should().BeTrue();
        return harness.Document.SelectedEntry!;
    }

    [Theory]
    [InlineData(null)]
    [InlineData((byte)2)]
    public async Task The_command_expands_the_object_as_one_step_that_undo_takes_back(byte? subIndex)
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x2100, subIndex);
        entry.CanExpand.Should().BeTrue();
        entry.CanRemove.Should().Be(subIndex is null);
        harness.Main.ExpandObjectCommand.CanExecute(null).Should().BeTrue();
        byte[] before = File.ReadAllBytes(harness.Document.Document.FilePath!);

        harness.Main.ExpandObjectCommand.Execute(null);

        string address = subIndex is null ? "0x2100" : "0x2100:02";
        ObjectEntryViewModel expanded = harness.Document.SelectedEntry!;
        expanded.FullAddress.Should().Be(address);
        expanded.CanExpand.Should().BeFalse();
        expanded.CanRemove.Should().BeTrue();
        harness.Main.ExpandObjectCommand.CanExecute(null).Should().BeFalse();
        harness.Main.UndoText.Should().Be("Undo: Expand 0x2100 into single sub-objects");
        harness.Document.IsModified.Should().BeTrue();
        Select(harness, 0x2100, 1).CanDuplicate.Should().BeTrue();
        Select(harness, 0x2100, 1).CanMove.Should().BeTrue();
        Select(harness, 0x2100).CanAddSubObject.Should().BeTrue();
        Select(harness, 0x2200).CanAddSubObject.Should().BeFalse();
        Select(harness, 0x2200, 1).CanRemove.Should().BeFalse();

        harness.Main.UndoCommand.Execute(null);

        harness.Document.IsModified.Should().BeFalse();
        Select(harness, 0x2100, 1).CanRemove.Should().BeFalse();
        Select(harness, 0x2100).CanExpand.Should().BeTrue();
        await harness.Main.SaveCommand.ExecuteAsync(null);
        File.ReadAllBytes(harness.Document.Document.FilePath!).Should().Equal(before);

        harness.Main.RedoCommand.Execute(null);

        Select(harness, 0x2100, 1).CanRemove.Should().BeTrue();
        await harness.Main.SaveCommand.ExecuteAsync(null);
        string saved = File.ReadAllText(harness.Document.Document.FilePath!);
        saved.Should().Contain("[2100sub3]").And.NotContain("[2100Name]").And.Contain("CompactSubObj=2");
    }

    [Fact]
    public async Task A_compact_VAR_says_that_it_becomes_an_ARRAY()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Write("var.eds", Eds().Replace(
            "ParameterName=Compact\nObjectType=0x8", "ParameterName=Compact\nObjectType=0x7", StringComparison.Ordinal)));
        Select(harness, 0x2200).CompactNote.Should().StartWith("Stored with CompactSubObj. ");
        harness.Main.AddObjectCommand.Execute(null);
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.IndexText = "2100:8";
        form.SubmitCommand.Execute(null);
        form.ErrorText.Should().StartWith("0x2100 is stored with CompactSubObj. Choose");
        form.CancelCommand.Execute(null);
        ObjectEntryViewModel entry = Select(harness, 0x2100);
        entry.CompactNote.Should().Contain("which a VAR must not have");

        harness.Main.ExpandObjectCommand.Execute(null);

        harness.Document.SelectedEntry!.ObjectType.Should().Be("ARRAY");
        await harness.Main.SaveCommand.ExecuteAsync(null);
        File.ReadAllText(harness.Document.Document.FilePath!).Should().Contain("[2100sub3]").And.NotContain("[2100Name]");
    }

    [Fact]
    public async Task Earlier_and_later_changes_of_the_history_stay_valid()
    {
        Harness harness = await OpenAsync();
        ObjectFieldViewModel name = Select(harness, 0x2100).NameField;
        name.BeginEdit();
        name.EditText = "Limits";
        name.Commit().Should().BeTrue();
        harness.Main.ExpandObjectCommand.Execute(null);
        Select(harness, 0x2100, 2);
        harness.Main.RemoveEntryCommand.Execute(null);

        while (harness.Document.CanUndo)
        {
            harness.Document.Undo();
        }

        harness.Document.IsModified.Should().BeFalse();
        Select(harness, 0x2100).Name.Should().Be("Compact");

        while (harness.Document.History.CanRedo)
        {
            harness.Main.RedoCommand.Execute(null);
        }

        Select(harness, 0x2100).Name.Should().Be("Limits");
        harness.Document.GoTo(0x2100, 2).Should().BeFalse();
    }

    [Fact]
    public async Task The_form_names_the_command_until_the_object_is_expanded()
    {
        Harness harness = await OpenAsync();
        harness.Main.AddObjectCommand.Execute(null);
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.IndexText = "2100:8";
        form.Name = "Eighth";
        form.SubmitCommand.Execute(null);
        form.ErrorText.Should().Be("0x2100 is stored with CompactSubObj. Choose “Expand into single sub-objects” on the object first.");
        form.CancelCommand.Execute(null);

        Select(harness, 0x2100);
        harness.Main.ExpandObjectCommand.Execute(null);
        harness.Main.AddObjectCommand.Execute(null);
        form = harness.Document.StructureForm!;
        form.IndexText = "2100:8";
        form.Name = "Eighth";
        form.SubmitCommand.Execute(null);

        harness.Document.StructureForm.Should().BeNull();
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x2100:08");
    }

    [Fact]
    public async Task The_palette_offers_it_and_several_selected_rows_do_not()
    {
        Harness harness = await OpenAsync();
        Select(harness, 0x2100);
        harness.Main.OpenPaletteCommand.Execute(null);
        harness.Main.Palette.Results.Should().Contain(r => r.Title == "Expand into single sub-objects");

        harness.Document.IsTableView = true;
        ObjectEntryViewModel[] rows = [.. harness.Document.Rows.Where(r => r.FullAddress is "0x2100" or "0x2200")];
        harness.Document.SelectRows(rows);

        rows[0].CanExpand.Should().BeFalse();
        harness.Main.ExpandObjectCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task After_the_expansion_what_the_compact_form_withheld_can_be_edited()
    {
        Harness harness = await OpenAsync();
        Select(harness, 0x2100, 1).CanEditObjFlags.Should().BeFalse();

        harness.Main.ExpandObjectCommand.Execute(null);

        Select(harness, 0x2100, 1).CanEditObjFlags.Should().BeTrue();
        Select(harness, 0x2200, 1).CanEditObjFlags.Should().BeFalse();
        harness.Document.Issues.Should().NotContain(i => i.IsNewSinceSave, "expanding brings no finding");
    }

    [Fact]
    public async Task A_sub_object_that_a_comparison_could_not_take_over_is_taken_after_the_expansion()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Write("old.eds", Eds()));
        await harness.Main.OpenFileAsync(Write("new.eds", Eds(count: 4)));
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        await harness.Main.Compare.Running;
        CompareViewModel compare = harness.Main.Compare;
        await compare.TakeToLeftCommand.ExecuteAsync(compare.Rows.Single(r => r.Address == "0x2100:04"));
        compare.Left!.Document!.Document.ObjectDictionary.Objects[0x2100].SubObjects.Should().NotContainKey((byte)4);
        compare.Left.Document.IsModified.Should().BeFalse();

        compare.Left.Document.GoTo(0x2100, null).Should().BeTrue();
        compare.Left.Document.Run(StructureAction.Expand);
        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        await compare.Running;

        ComparisonRowViewModel row = compare.Rows.Single(r => r.Address == "0x2100:04");
        row.CanTakeToLeft.Should().BeTrue();
        await compare.TakeToLeftCommand.ExecuteAsync(row);
        compare.Left.Document.Document.ObjectDictionary.Objects[0x2100].SubObjects.Should().ContainKey((byte)4);
    }
}

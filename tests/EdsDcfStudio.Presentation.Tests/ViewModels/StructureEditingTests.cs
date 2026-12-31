using EdsDcfNet;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Adding, duplicating, moving and removing objects and sub-objects, with undo and redo.</summary>
public sealed class StructureEditingTests : IDisposable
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

    private static string? Selected(Harness harness) => harness.Document.SelectedEntry?.FullAddress;

    private static StructureFormViewModel AddObjectForm(Harness harness, string index, string name, string type = "VAR")
    {
        harness.Main.AddObjectCommand.Execute(null);
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.IndexText = index;
        form.Name = name;
        form.SelectedObjectType = type;
        return form;
    }

    [Fact]
    public async Task A_DOMAIN_and_a_DEFTYPE_can_be_added()
    {
        Harness harness = await OpenAsync();
        StructureFormViewModel form = AddObjectForm(harness, "2001", "Firmware", "DOMAIN");
        form.ShowDataType.Should().BeFalse("a DOMAIN has one data type only");
        form.IndexPlaceholder.Should().Be("0x2000 or 0x2000:01");
        form.SubmitCommand.Execute(null);
        harness.Document.SelectedEntry!.ObjectType.Should().Be("DOMAIN");
        harness.Document.SelectedEntry!.DataType.Should().Be("DOMAIN");

        form = AddObjectForm(harness, "2002", "Own type", "DEFTYPE");
        form.ShowDataType.Should().BeTrue();
        form.IndexPlaceholder.Should().Be("Hexadecimal, 0001 to 025F");
        form.SubmitCommand.Execute(null);
        form.ErrorText.Should().Be("The index of a DEFTYPE must be from 0x0001 to 0x025F.");
        form.IndexText = "60";
        form.HasError.Should().BeFalse();
        form.SubmitCommand.Execute(null);
        Selected(harness).Should().Be("0x0060");
        harness.Document.SelectedEntry!.Access.Should().Be("ro");

        harness.Document.SelectedEntry!.DuplicateCommand.Execute(null);
        harness.Document.StructureForm!.IndexPlaceholder.Should().Be("Hexadecimal, 0001 to 025F");
        harness.Document.StructureForm!.IndexText = "61";
        harness.Document.StructureForm!.SubmitCommand.Execute(null);
        Selected(harness).Should().Be("0x0061");

        harness.Document.SelectRows(harness.Document.Entries.Where(e => e.Index is 0x0060 or 0x0061));
        harness.Document.Run(StructureAction.Duplicate);
        harness.Document.StructureForm!.IndexPlaceholder.Should().Be("Hexadecimal, 0001 to 025F");
        harness.Document.Run(StructureAction.Move);
        form = harness.Document.StructureForm!;
        form.IndexPlaceholder.Should().Be("Hexadecimal, 0001 to 025F");
        form.IndexText = "25F";
        form.SubmitCommand.Execute(null);
        form.ErrorText.Should().Be("0x0260: The index of a DEFTYPE must be from 0x0001 to 0x025F.");
        form.IndexText = "61";
        form.SubmitCommand.Execute(null);
        harness.Document.SelectedRows.Select(r => r.FullAddress).Should().Equal("0x0061", "0x0063");
    }

    [Fact]
    public async Task A_DEFSTRUCT_is_added_with_members_whose_data_types_can_be_changed()
    {
        Harness harness = await OpenAsync();
        AddObjectForm(harness, "40", "Angle", "DEFTYPE").SubmitCommand.Execute(null);
        StructureFormViewModel form = AddObjectForm(harness, "60", "Sample", "DEFSTRUCT");
        form.ShowDataType.Should().BeFalse("its members have one each");
        form.IndexPlaceholder.Should().Be("Hexadecimal, 0001 to 025F");
        form.SubmitCommand.Execute(null);
        harness.Document.SelectedEntry!.ObjectType.Should().Be("DEFSTRUCT");

        harness.Document.SelectedEntry!.AddSubObjectCommand.Execute(null);
        form = harness.Document.StructureForm!;
        form.DataTypes.Should().EndWith("0x0040 Angle");
        form.Name = "Position";
        form.SelectedDataType = "0x0040 Angle";
        form.SubmitCommand.Execute(null);

        ObjectEntryViewModel member = harness.Document.SelectedEntry!;
        (member.FullAddress, member.DataType, member.Access, member.DefaultValue).Should().Be(("0x0060:01", "UNSIGNED16", "ro", "0x0040"));
        member.ShowTypeEditors.Should().BeTrue();
        member.DataTypeField.CanEdit.Should().BeFalse();
        member.MemberTypeField.Text.Should().Be("0x0040 Angle");

        member.MemberTypeField.BeginEditCommand.Execute(null);
        member.MemberTypeField.Choose("REAL32");
        harness.Document.SelectedEntry!.DefaultValue.Should().Be("0x0008");
        harness.Document.SelectedEntry!.MemberTypeField.Text.Should().Be("REAL32");
        harness.Main.UndoText.Should().Be("Undo: Change data type of 0x0060:01");

        harness.Main.UndoCommand.Execute(null);
        harness.Document.SelectedEntry!.MemberTypeField.Text.Should().Be("0x0040 Angle");
        Select(harness, 0x1018).MemberTypeField.CanEdit.Should().BeFalse();
    }

    [Fact]
    public async Task The_data_types_of_a_member_follow_the_DEFTYPE_objects_of_the_file()
    {
        Harness harness = await OpenAsync();
        AddObjectForm(harness, "60", "Sample", "DEFSTRUCT").SubmitCommand.Execute(null);
        harness.Document.SelectedEntry!.AddSubObjectCommand.Execute(null);
        harness.Document.StructureForm!.Name = "Position";
        harness.Document.StructureForm!.SubmitCommand.Execute(null);
        ChoiceFieldViewModel type = harness.Document.SelectedEntry!.MemberTypeField;
        type.Choices.Should().NotContain("0x0040 Angle");

        AddObjectForm(harness, "40", "Angle", "DEFTYPE").SubmitCommand.Execute(null);
        type.Choices.Should().Contain("0x0040 Angle");

        ObjectFieldViewModel name = harness.Document.SelectedEntry!.NameField;
        name.BeginEditCommand.Execute(null);
        name.EditText = "Degrees";
        name.Commit().Should().BeTrue();
        type.Choices.Should().Contain("0x0040 Degrees").And.NotContain("0x0040 Angle");

        harness.Document.SelectedEntry!.RemoveCommand.Execute(null);
        type.Choices.Should().NotContain("0x0040 Degrees");

        harness.Main.UndoCommand.Execute(null);
        type.Choices.Should().Contain("0x0040 Degrees");
    }

    [Fact]
    public async Task A_member_follows_its_DEFTYPE_and_is_named_where_it_is_used()
    {
        Harness harness = await OpenAsync();
        AddObjectForm(harness, "40", "Angle", "DEFTYPE").SubmitCommand.Execute(null);
        AddObjectForm(harness, "60", "Sample", "DEFSTRUCT").SubmitCommand.Execute(null);
        harness.Document.SelectedEntry!.AddSubObjectCommand.Execute(null);
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.Name = "Position";
        form.SelectedDataType = "0x0040 Angle";
        form.SubmitCommand.Execute(null);

        Select(harness, 0x40);
        harness.Document.References.Select(r => r.ToString()).Should().Equal("0x0060:01, Position, DEFSTRUCT · DefaultValue, → 0x0040");

        Move("41");
        harness.Main.StatusText.Should().Be("0x0040 moved to 0x0041. References that followed: 1.");
        harness.Document.HasLeftBehind.Should().BeFalse();
        Select(harness, 0x60, 1).MemberTypeField.Text.Should().Be("0x0041 Angle");
        Select(harness, 0x60, 1).DefaultValue.Should().Be("0x0041");

        harness.Document.Undo();
        Select(harness, 0x60, 1).MemberTypeField.Text.Should().Be("0x0040 Angle");
        Select(harness, 0x60, 1).DefaultValue.Should().Be("0x0040");

        harness.Document.Document.ObjectDictionary.Objects[0x60].SubObjects[1].DataType = 0x05;
        Move("100");
        harness.Document.LeftBehind.Select(r => r.Address).Should().Equal("0x0060:01");
        harness.Document.Undo();

        Select(harness, 0x40).RemoveCommand.Execute(null);
        harness.Document.LeftBehind.Select(r => r.Address).Should().Equal("0x0060:01");

        void Move(string index)
        {
            Select(harness, 0x40).MoveCommand.Execute(null);
            harness.Document.StructureForm!.IndexText = index;
            harness.Document.StructureForm!.SubmitCommand.Execute(null);
        }
    }

    [Fact]
    public async Task The_data_type_of_an_object_follows_its_DEFTYPE_and_is_named_where_it_is_used()
    {
        Harness harness = await OpenAsync();
        AddObjectForm(harness, "40", "Angle", "DEFTYPE").SubmitCommand.Execute(null);
        harness.Document.Document.ObjectDictionary.Objects[0x1017].DataType = 0x40;
        Select(harness, 0x1018);

        Select(harness, 0x40);
        harness.Document.References.Select(r => (r.Address, r.Detail, r.Target)).Should().Equal(("0x1017", "DataType", "→ 0x0040"));

        Select(harness, 0x40).MoveCommand.Execute(null);
        harness.Document.StructureForm!.HasWarning.Should().BeFalse();
        harness.Document.StructureForm!.IndexText = "41";
        harness.Document.StructureForm!.SubmitCommand.Execute(null);
        harness.Main.StatusText.Should().Be("0x0040 moved to 0x0041. References that followed: 1.");
        Select(harness, 0x1017).DataType.Should().Be("0x0041");

        harness.Document.Undo();
        Select(harness, 0x1017).DataType.Should().Be("0x0040");

        Select(harness, 0x40).RemoveCommand.Execute(null);
        harness.Document.LeftBehind.Select(r => r.Address).Should().Equal("0x1017");
    }

    // The data types of the file are for members only, also when the address names the object.
    [Fact]
    public async Task The_data_types_to_choose_from_follow_the_object_that_is_typed()
    {
        Harness harness = await OpenAsync();
        AddObjectForm(harness, "40", "Angle", "DEFTYPE").SubmitCommand.Execute(null);
        AddObjectForm(harness, "60", "Sample", "DEFSTRUCT").SubmitCommand.Execute(null);
        StructureFormViewModel form = AddObjectForm(harness, "60:3", "Position", "VAR");
        form.SelectedDataType = "0x0040 Angle";

        form.IndexText = "1018:9";
        form.DataTypes.Should().NotContain("0x0040 Angle");
        form.SelectedDataType.Should().Be("UNSIGNED32");

        form.IndexText = "60:3";
        form.SelectedDataType = "0x0040 Angle";
        form.SubmitCommand.Execute(null);
        Selected(harness).Should().Be("0x0060:03");
        harness.Document.SelectedEntry!.DefaultValue.Should().Be("0x0040");
    }

    private static string[] TreeObjects(Harness harness)
        => [.. harness.Document.Areas.OfType<ObjectAreaViewModel>().SelectMany(a => a.Children.OfType<ObjectEntryViewModel>()).Select(e => e.IndexText)];

    [Fact]
    public async Task Adding_an_object_selects_it_and_can_be_taken_back_and_made_again()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel before = Select(harness, 0x1017);
        int count = harness.Document.ObjectCount;
        StructureFormViewModel form = AddObjectForm(harness, "0x2001", " Speed ");
        form.SelectedDataType = "INTEGER16";

        form.SubmitCommand.Execute(null);

        harness.Document.StructureForm.Should().BeNull();
        ObjectEntryViewModel added = harness.Document.SelectedEntry!;
        added.FullAddress.Should().Be("0x2001");
        added.Name.Should().Be("Speed");
        added.DataType.Should().Be("INTEGER16");
        added.Access.Should().Be("rw");
        added.PdoMapping.Should().BeFalse();
        harness.Document.ObjectCount.Should().Be(count + 1);
        harness.Document.Rows.Should().Contain(added);
        TreeObjects(harness).Should().Contain("0x2001");
        harness.Document.IsModified.Should().BeTrue();
        harness.Main.CanSave.Should().BeTrue();
        harness.Main.UndoText.Should().Be("Undo: Add object 0x2001");

        harness.Main.UndoCommand.Execute(null);

        TreeObjects(harness).Should().NotContain("0x2001");
        harness.Document.Entries.Should().NotContain(added);
        harness.Document.ObjectCount.Should().Be(count);
        harness.Document.SelectedEntry.Should().BeSameAs(before);
        harness.Document.IsModified.Should().BeFalse();

        harness.Main.RedoCommand.Execute(null);

        harness.Document.SelectedEntry.Should().BeSameAs(added, "the changes of the history hold on to it");
    }

    [Theory]
    [InlineData("", "n", "Enter a hexadecimal index, for example 2000 or 0x2000.")]
    [InlineData("xyz", "n", "Enter a hexadecimal index, for example 2000 or 0x2000.")]
    [InlineData("FFF", "n", "The index must be from 0x1000 to 0xFFFF.")]
    [InlineData("1017", "n", "There is an object at this index already.")]
    [InlineData("2001", "  ", "The name must not be empty.")]
    public async Task Input_that_cannot_be_used_keeps_the_form_open_with_a_message(string index, string name, string message)
    {
        Harness harness = await OpenAsync();
        StructureFormViewModel form = AddObjectForm(harness, index, name);

        form.SubmitCommand.Execute(null);

        harness.Document.StructureForm.Should().BeSameAs(form);
        form.ErrorText.Should().Be(message);
        harness.Document.History.CanUndo.Should().BeFalse();

        harness.Localizer.SetLanguage("de");

        form.ErrorText.Should().NotBe(message).And.NotBeEmpty();
        form.Title.Should().Be("Objekt hinzufügen");

        form.CancelCommand.Execute(null);

        harness.Document.StructureForm.Should().BeNull();
    }

    [Fact]
    public async Task A_new_array_gets_elements_of_the_data_type_of_the_first()
    {
        Harness harness = await OpenAsync();
        AddObjectForm(harness, "6100", "Speeds", "ARRAY").SubmitCommand.Execute(null);
        ObjectEntryViewModel array = harness.Document.SelectedEntry!;
        array.Children.Should().ContainSingle();

        harness.Main.AddSubObjectCommand.Execute(null);
        StructureFormViewModel first = harness.Document.StructureForm!;
        first.Title.Should().Be("Add sub-object to 0x6100");
        first.CanChooseDataType.Should().BeTrue();
        first.ShowIndex.Should().BeFalse();
        first.Name = "Speed 1";
        first.SelectedDataType = "INTEGER16";
        first.SubmitCommand.Execute(null);

        Selected(harness).Should().Be("0x6100:01");
        harness.Document.SelectedEntry!.Parent.Should().BeSameAs(array);
        array.Children.OfType<ObjectEntryViewModel>().First().DefaultValue.Should().Be("1");

        // From a sub-object the same command adds to its object.
        harness.Main.AddSubObjectCommand.Execute(null);
        StructureFormViewModel second = harness.Document.StructureForm!;
        second.CanChooseDataType.Should().BeFalse();
        second.SelectedDataType.Should().Be("INTEGER16");
        second.Name = "Speed 2";
        second.SubmitCommand.Execute(null);

        Selected(harness).Should().Be("0x6100:02");
        harness.Main.UndoText.Should().Be("Undo: Add sub-object 0x6100:02");

        harness.Main.UndoCommand.Execute(null);

        Selected(harness).Should().Be("0x6100:01");
        array.Children.Should().HaveCount(2);
        array.Children.OfType<ObjectEntryViewModel>().First().DefaultValue.Should().Be("1");
    }

    [Fact]
    public async Task An_index_with_a_sub_index_adds_a_sub_object_and_selects_it()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel identity = Select(harness, 0x1018);
        int count = harness.Document.ObjectCount;
        StructureFormViewModel form = AddObjectForm(harness, "0x1018:05", "Extra");
        form.SelectedDataType = "INTEGER8";

        form.SubmitCommand.Execute(null);

        harness.Document.StructureForm.Should().BeNull();
        ObjectEntryViewModel added = harness.Document.SelectedEntry!;
        added.FullAddress.Should().Be("0x1018:05");
        added.Parent.Should().BeSameAs(identity);
        added.Name.Should().Be("Extra");
        added.DataType.Should().Be("INTEGER8");
        harness.Document.ObjectCount.Should().Be(count);
        harness.Main.UndoText.Should().Be("Undo: Add sub-object 0x1018:05");

        harness.Main.UndoCommand.Execute(null);

        identity.Children.OfType<ObjectEntryViewModel>().Should().NotContain(added);
        harness.Document.SelectedEntry.Should().BeSameAs(identity);
        harness.Document.IsModified.Should().BeFalse();

        harness.Main.RedoCommand.Execute(null);

        harness.Document.SelectedEntry.Should().BeSameAs(added);
    }

    [Theory]
    [InlineData("ARRAY")]
    [InlineData("RECORD")]
    public async Task An_object_type_chosen_before_the_colon_was_typed_is_not_used(string type)
    {
        Harness harness = await OpenAsync();
        int count = harness.Document.ObjectCount;
        StructureFormViewModel form = AddObjectForm(harness, "1018", "Extra", type);
        form.ShowObjectType.Should().BeTrue();
        form.ShowDataType.Should().BeFalse();

        form.IndexText = "1018:";

        form.ShowObjectType.Should().BeFalse();
        form.ShowDataType.Should().BeTrue();

        form.IndexText = "1018:5";
        form.SubmitCommand.Execute(null);

        ObjectEntryViewModel added = harness.Document.SelectedEntry!;
        added.FullAddress.Should().Be("0x1018:05");
        added.Model.SubObjects[5].ObjectType.Should().Be(CanOpenObjectType.Var);
        added.Model.SubObjects[5].DataType.Should().Be(CanOpenDataType.Unsigned32);
        harness.Document.ObjectCount.Should().Be(count);
    }

    [Fact]
    public async Task The_object_type_comes_back_when_the_colon_goes()
    {
        Harness harness = await OpenAsync();
        StructureFormViewModel form = AddObjectForm(harness, "1018:1", "n", "ARRAY");

        form.IndexText = "2001";

        form.ShowObjectType.Should().BeTrue();
        form.ShowDataType.Should().BeFalse();
    }

    [Fact]
    public async Task A_sub_object_typed_into_an_ARRAY_gets_the_data_type_of_its_elements()
    {
        Harness harness = await OpenAsync();
        AddObjectForm(harness, "6100", "Speeds", "ARRAY").SubmitCommand.Execute(null);

        // Without an element yet, the choice is free.
        StructureFormViewModel first = AddObjectForm(harness, "6100:05", "Speed 5");
        first.CanChooseDataType.Should().BeTrue();
        first.SelectedDataType = "INTEGER16";
        first.SubmitCommand.Execute(null);
        Selected(harness).Should().Be("0x6100:05");

        StructureFormViewModel second = AddObjectForm(harness, "6100", "Speed 2");
        second.SelectedDataType = "BOOLEAN";

        second.IndexText = "6100:02";

        second.CanChooseDataType.Should().BeFalse();
        second.SelectedDataType.Should().Be("INTEGER16");

        second.IndexText = "2001";

        second.CanChooseDataType.Should().BeTrue();
        second.SelectedDataType.Should().Be("BOOLEAN", "the own choice is kept");

        second.IndexText = "6100:02";
        second.SubmitCommand.Execute(null);

        Selected(harness).Should().Be("0x6100:02");
        harness.Document.SelectedEntry!.DataType.Should().Be("INTEGER16");
    }

    [Theory]
    [InlineData("zz:1", "Enter a hexadecimal index, for example 2000 or 0x2000.")]
    [InlineData("10000:1", "The index must be from 0x1000 to 0xFFFF.")]
    [InlineData("0x1234:12", "There is no object 0x1234 to add a sub-object to.")]
    [InlineData("1017:1", "0x1017 is a VAR and has no sub-objects.")]
    [InlineData("1018:", "Enter a hexadecimal sub-index, for example 01 or 0x01.")]
    [InlineData("1018:xy", "Enter a hexadecimal sub-index, for example 01 or 0x01.")]
    [InlineData("1018:0", "The sub-index must be from 0x01 to 0xFE.")]
    [InlineData("1018:FF", "The sub-index must be from 0x01 to 0xFE.")]
    [InlineData("1018:100", "The sub-index must be from 0x01 to 0xFE.")]
    [InlineData("1018:01", "There is a sub-object at this sub-index already.")]
    public async Task A_sub_object_that_cannot_be_added_keeps_the_form_open_with_a_message(string address, string message)
    {
        Harness harness = await OpenAsync();
        StructureFormViewModel form = AddObjectForm(harness, address, "n");

        form.SubmitCommand.Execute(null);

        harness.Document.StructureForm.Should().BeSameAs(form);
        form.ErrorText.Should().Be(message);
        harness.Document.History.CanUndo.Should().BeFalse();

        harness.Localizer.SetLanguage("de");

        form.ErrorText.Should().NotBe(message).And.NotBeEmpty();
    }

    [Fact]
    public async Task A_message_follows_what_is_corrected_in_the_form()
    {
        Harness harness = await OpenAsync();
        StructureFormViewModel form = AddObjectForm(harness, "1018:01", "n");
        form.SubmitCommand.Execute(null);
        form.ErrorText.Should().Be("There is a sub-object at this sub-index already.");

        form.IndexText = "1018:FF";
        form.ErrorText.Should().Be("The sub-index must be from 0x01 to 0xFE.");

        form.IndexText = "1018:12";
        form.HasError.Should().BeFalse();

        form.Name = string.Empty;
        form.ErrorText.Should().Be("The name must not be empty.");

        form.Name = "Extra";
        form.HasError.Should().BeFalse();
        harness.Document.History.CanUndo.Should().BeFalse("only Enter or the button adds");
    }

    [Fact]
    public async Task Nothing_is_refused_before_the_form_was_submitted()
    {
        Harness harness = await OpenAsync();
        StructureFormViewModel form = AddObjectForm(harness, "1018:01", "n");

        form.HasError.Should().BeFalse();
        form.IndexText = string.Empty;
        form.Name = string.Empty;

        form.HasError.Should().BeFalse();
    }

    [Theory]
    [InlineData(StructureAction.Duplicate, null)]
    [InlineData(StructureAction.Move, null)]
    [InlineData(StructureAction.Move, (byte)1)]
    public async Task A_message_about_a_new_address_goes_when_the_address_is_corrected(StructureAction action, byte? subIndex)
    {
        Harness harness = await OpenAsync();
        Select(harness, subIndex is null ? (ushort)0x1017 : (ushort)0x1018, subIndex);
        harness.Document.Run(action);
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.SubmitCommand.Execute(null);
        form.HasError.Should().BeTrue();

        form.IndexText = subIndex is null ? "2001" : "20";

        form.HasError.Should().BeFalse();
    }

    [Fact]
    public async Task A_sub_object_address_names_the_target_in_the_title_and_below_the_box()
    {
        Harness harness = await OpenAsync();
        StructureFormViewModel form = AddObjectForm(harness, "1018", "n");
        form.Title.Should().Be("Add object");
        form.HasTargetText.Should().BeFalse();

        form.IndexText = "1018:12";

        string name = harness.Document.Entries.Single(e => e.Index == 0x1018 && !e.IsSubObject).Name;
        form.Title.Should().Be("Add sub-object to 0x1018");
        form.TargetText.Should().Be($"Sub-object 0x1018:12 (sub-index 18 decimal) of {name}");

        form.IndexText = "0x1018:9";
        form.TargetText.Should().Be($"Sub-object 0x1018:09 of {name}");

        harness.Localizer.SetLanguage("de");
        form.Title.Should().Be("Subobjekt zu 0x1018 hinzufügen");
        form.TargetText.Should().Be($"Subobjekt 0x1018:09 von {name}");
        harness.Localizer.SetLanguage("en");

        // An address that cannot be added: no target is announced.
        form.IndexText = "1018:01";
        form.Title.Should().Be("Add sub-object to 0x1018");
        form.HasTargetText.Should().BeFalse();

        form.IndexText = "1018:";
        form.HasTargetText.Should().BeFalse();

        foreach (string refused in new[] { "1234:12", "1017:1", "zz:1" })
        {
            form.IndexText = refused;
            form.Title.Should().Be("Add object", refused);
            form.HasTargetText.Should().BeFalse(refused);
        }
    }

    [Fact]
    public async Task Duplicating_copies_the_object_with_its_sub_objects()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel identity = Select(harness, 0x1018);

        identity.DuplicateCommand.Execute(null);
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.Title.Should().Be("Duplicate 0x1018");
        form.ShowName.Should().BeFalse();
        form.ShowDataType.Should().BeFalse();
        form.IndexText = "2018";
        form.SubmitCommand.Execute(null);

        ObjectEntryViewModel copy = harness.Document.SelectedEntry!;
        copy.FullAddress.Should().Be("0x2018");
        copy.Name.Should().Be(identity.Name);
        copy.Children.Should().HaveCount(identity.Children.Count);
        harness.Main.UndoText.Should().Be("Undo: Duplicate 0x1018 to 0x2018");

        harness.Document.Undo();

        harness.Document.SelectedEntry.Should().BeSameAs(identity);
        TreeObjects(harness).Should().NotContain("0x2018");
    }

    [Fact]
    public async Task Removing_an_object_selects_the_next_one_and_undo_brings_it_back()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel removed = Select(harness, 0x1017);
        string[] tree = TreeObjects(harness);

        harness.Main.RemoveEntryCommand.Execute(null);

        TreeObjects(harness).Should().Equal(tree.Where(i => i != "0x1017"));
        Selected(harness).Should().Be(tree[Array.IndexOf(tree, "0x1017") + 1]);
        harness.Main.UndoText.Should().Be("Undo: Remove object 0x1017");

        harness.Document.Undo();

        TreeObjects(harness).Should().Equal(tree);
        harness.Document.SelectedEntry.Should().BeSameAs(removed);

        harness.Document.Redo();

        TreeObjects(harness).Should().NotContain("0x1017");
    }

    [Fact]
    public async Task Removing_the_last_object_selects_the_one_before()
    {
        Harness harness = await OpenAsync();
        string[] tree = TreeObjects(harness);
        harness.Document.GoTo(Convert.ToUInt16(tree[^1], 16), null).Should().BeTrue();

        harness.Main.RemoveEntryCommand.Execute(null);

        Selected(harness).Should().Be(tree[^2]);
    }

    [Fact]
    public async Task In_the_table_the_next_row_is_selected_as_the_table_sorts_them()
    {
        Harness harness = await OpenAsync();
        harness.Document.IsTableView = true;
        harness.Document.SortBy(ObjectTableColumn.Name);
        Select(harness, 0x1017);
        ObjectEntryViewModel next = harness.Document.Rows.SkipWhile(e => e.Index != 0x1017).First(e => e.Index != 0x1017);

        harness.Main.RemoveEntryCommand.Execute(null);

        harness.Document.SelectedEntry.Should().BeSameAs(next);
    }

    [Fact]
    public async Task A_sub_object_is_removed_and_sub_index_0_is_not()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel zero = Select(harness, 0x1018, 0);
        zero.CanRemove.Should().BeFalse();
        harness.Main.RemoveEntryCommand.CanExecute(null).Should().BeFalse();

        ObjectEntryViewModel one = Select(harness, 0x1018, 1);
        harness.Main.RemoveEntryCommand.CanExecute(null).Should().BeTrue();
        harness.Main.RemoveEntryCommand.Execute(null);

        Selected(harness).Should().Be("0x1018:02");
        harness.Main.UndoText.Should().Be("Undo: Remove sub-object 0x1018:01");

        harness.Main.RemoveEntryCommand.Execute(null);

        Selected(harness).Should().Be("0x1018:00");
        zero.DefaultValue.Should().Be("0", "it followed the highest sub-index from 2 on");

        harness.Document.Undo();
        harness.Document.Undo();

        harness.Document.SelectedEntry.Should().BeSameAs(one);
        zero.DefaultValue.Should().Be("2");
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task A_value_edit_stays_undoable_after_its_object_was_removed_and_brought_back()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        entry.DefaultValueField.BeginEdit();
        entry.DefaultValueField.EditText = "5";
        entry.DefaultValueField.Commit();
        harness.Main.RemoveEntryCommand.Execute(null);

        harness.Document.Undo();
        harness.Document.Undo();

        harness.Document.SelectedEntry.Should().BeSameAs(entry);
        entry.DefaultValue.Should().Be("0");
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task Typed_text_is_applied_first_and_invalid_text_stops_the_action()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        entry.DefaultValueField.BeginEdit();
        entry.DefaultValueField.EditText = "70000";

        harness.Main.RemoveEntryCommand.Execute(null);
        harness.Main.AddObjectCommand.Execute(null);

        harness.Document.StructureForm.Should().BeNull();
        harness.Document.Entries.Should().Contain(entry);
        entry.DefaultValueField.HasError.Should().BeTrue();

        entry.DefaultValueField.EditText = "7";
        harness.Main.RemoveEntryCommand.Execute(null);

        harness.Document.History.Position.Should().Be(2, "the value and the removal");
        harness.Document.Undo();
        entry.DefaultValue.Should().Be("7");
    }

    [Fact]
    public async Task A_text_box_that_opens_closes_the_form_and_so_does_undo()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        harness.Main.AddObjectCommand.Execute(null);

        entry.DefaultValueField.BeginEdit();

        harness.Document.StructureForm.Should().BeNull();
        entry.DefaultValueField.EditText = "3";
        entry.DefaultValueField.Commit();
        harness.Main.AddObjectCommand.Execute(null);
        harness.Document.Undo();

        harness.Document.StructureForm.Should().BeNull();
    }

    [Fact]
    public async Task A_text_box_in_a_card_of_the_overview_closes_the_form_too()
    {
        Harness harness = await OpenAsync();
        harness.Main.AddObjectCommand.Execute(null);
        harness.Document.StructureForm.Should().NotBeNull();

        FileRowViewModel row = harness.Document.Sections.SelectMany(s => s.Rows).First(r => r.HasField);
        row.Field!.BeginEdit();

        harness.Document.StructureForm.Should().BeNull();
        row.Field.IsEditing.Should().BeTrue();
    }

    [Fact]
    public async Task A_new_entry_the_search_would_hide_clears_the_search()
    {
        Harness harness = await OpenAsync();
        harness.Document.SearchText = "Heartbeat";

        AddObjectForm(harness, "2001", "Speed").SubmitCommand.Execute(null);

        harness.Document.SearchText.Should().BeEmpty();
        Selected(harness).Should().Be("0x2001");
    }

    [Fact]
    public async Task The_filter_offers_the_object_types_and_areas_that_occur()
    {
        Harness harness = await OpenAsync();
        ObjectFilterViewModel filter = harness.Document.Filter;
        filter.ObjectTypes.Select(o => o.Key).Should().NotContain("ARRAY");

        AddObjectForm(harness, "A000", "Speeds", "ARRAY").SubmitCommand.Execute(null);

        filter.ObjectTypes.Select(o => o.Key).Should().StartWith("ARRAY");
        filter.Areas.Select(o => o.Key).Should().EndWith("Other");
        filter.Areas[^1].Label.Should().Be(harness.Localizer["Area_Other"]);

        harness.Document.Undo();

        filter.ObjectTypes.Select(o => o.Key).Should().NotContain("ARRAY");
        filter.Areas.Select(o => o.Key).Should().NotContain("Other");
    }

    [Fact]
    public async Task A_collapsed_area_stays_collapsed()
    {
        Harness harness = await OpenAsync();
        Select(harness, 0x2000);
        harness.Document.Areas.OfType<ObjectAreaViewModel>().First().IsExpanded = false;

        harness.Main.RemoveEntryCommand.Execute(null);

        harness.Document.Areas.OfType<ObjectAreaViewModel>().First().IsExpanded.Should().BeFalse();
    }

    [Fact]
    public async Task Moving_an_object_selects_it_at_the_new_index_and_undo_at_the_old_one()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel original = Select(harness, 0x1017);
        int count = harness.Document.ObjectCount;

        harness.Main.MoveEntryCommand.Execute(null);
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.Title.Should().Be("Move 0x1017");
        form.IndexLabel.Should().Be("New index");
        form.SubmitText.Should().Be("Move");
        form.ShowIndex.Should().BeTrue();
        (form.ShowName || form.ShowObjectType || form.ShowDataType).Should().BeFalse();
        form.IndexText = "0x2017";
        form.SubmitCommand.Execute(null);

        harness.Document.StructureForm.Should().BeNull();
        ObjectEntryViewModel moved = harness.Document.SelectedEntry!;
        moved.FullAddress.Should().Be("0x2017");
        moved.Name.Should().Be(original.Name);
        harness.Document.ObjectCount.Should().Be(count);
        TreeObjects(harness).Should().Contain("0x2017").And.NotContain("0x1017");
        harness.Main.UndoText.Should().Be("Undo: Move 0x1017 to 0x2017");

        harness.Document.Undo();

        harness.Document.SelectedEntry.Should().BeSameAs(original);
        TreeObjects(harness).Should().Contain("0x1017").And.NotContain("0x2017");
        harness.Document.IsModified.Should().BeFalse();

        harness.Document.Redo();

        harness.Document.SelectedEntry.Should().BeSameAs(moved);
    }

    [Fact]
    public async Task Value_edits_before_and_after_a_move_stay_undoable()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel original = Select(harness, 0x1017);
        Edit(original, "5");
        original.MoveCommand.Execute(null);
        harness.Document.StructureForm!.IndexText = "2017";
        harness.Document.StructureForm.SubmitCommand.Execute(null);
        ObjectEntryViewModel moved = harness.Document.SelectedEntry!;
        Edit(moved, "7");

        harness.Document.Undo();
        harness.Document.Undo();
        harness.Document.Undo();

        harness.Document.SelectedEntry.Should().BeSameAs(original);
        original.DefaultValue.Should().Be("0");

        harness.Document.Redo();
        harness.Document.Redo();
        harness.Document.Redo();

        harness.Document.SelectedEntry.Should().BeSameAs(moved);
        moved.DefaultValue.Should().Be("7");
    }

    [Theory]
    [InlineData("", "Enter a hexadecimal index, for example 2000 or 0x2000.")]
    [InlineData("FFF", "The index must be from 0x1000 to 0xFFFF.")]
    [InlineData("1017", "There is an object at this index already.")]
    public async Task An_index_an_object_cannot_move_to_keeps_the_form_open(string index, string message)
    {
        Harness harness = await OpenAsync();
        Select(harness, 0x1017);
        harness.Main.MoveEntryCommand.Execute(null);
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.IndexText = index;

        form.SubmitCommand.Execute(null);

        harness.Document.StructureForm.Should().BeSameAs(form);
        form.ErrorText.Should().Be(message);
        harness.Document.History.CanUndo.Should().BeFalse();
    }

    [Theory]
    [InlineData((ushort)0x1000, null)]
    [InlineData((ushort)0x1001, null)]
    [InlineData((ushort)0x1018, null)]
    [InlineData((ushort)0x1018, (byte)0)]
    public async Task The_mandatory_objects_and_sub_index_0_are_not_offered_a_move(ushort index, byte? subIndex)
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, index, subIndex);

        entry.CanMove.Should().BeFalse();
        harness.Main.MoveEntryCommand.CanExecute(null).Should().BeFalse();
        harness.Document.Run(StructureAction.Move);
        harness.Document.StructureForm.Should().BeNull();
    }

    [Fact]
    public async Task Moving_a_sub_object_selects_it_at_the_new_sub_index()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel one = Select(harness, 0x1018, 1);

        harness.Main.MoveEntryCommand.Execute(null);
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.Title.Should().Be("Move sub-object 0x1018:01");
        form.IndexLabel.Should().Be("New sub-index");
        form.IndexPlaceholder.Should().Be("Hexadecimal, 01 to FE");
        form.IndexText = "2";
        form.SubmitCommand.Execute(null);
        form.ErrorText.Should().Be("There is a sub-object at this sub-index already.");
        harness.Localizer.SetLanguage("de");
        form.IndexLabel.Should().Be("Neuer Subindex");
        form.SubmitText.Should().Be("Verschieben");
        harness.Localizer.SetLanguage("en");
        form.IndexText = "FF";
        form.SubmitCommand.Execute(null);
        form.ErrorText.Should().Be("The sub-index must be from 0x01 to 0xFE.");
        form.IndexText = "0A";
        form.SubmitCommand.Execute(null);

        Selected(harness).Should().Be("0x1018:0A");
        ObjectEntryViewModel moved = harness.Document.SelectedEntry!;
        moved.Name.Should().Be(one.Name);
        moved.Parent!.Children.OfType<ObjectEntryViewModel>().Select(e => e.SubIndex).Should().Equal((byte)0, (byte)2, (byte)10);
        moved.Parent.Children.OfType<ObjectEntryViewModel>().First().DefaultValue.Should().Be("10");
        harness.Main.UndoText.Should().Be("Undo: Move sub-object 0x1018:01 to 0x1018:0A");

        harness.Document.Undo();

        harness.Document.SelectedEntry.Should().BeSameAs(one);
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task Duplicating_a_sub_object_needs_no_form_and_selects_the_copy()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel one = Select(harness, 0x1018, 1);
        one.CanDuplicate.Should().BeTrue();

        harness.Main.DuplicateObjectCommand.Execute(null);

        harness.Document.StructureForm.Should().BeNull();
        Selected(harness).Should().Be("0x1018:03");
        ObjectEntryViewModel copy = harness.Document.SelectedEntry!;
        copy.Name.Should().Be(one.Name);
        copy.DefaultValue.Should().Be(one.DefaultValue);
        copy.Access.Should().Be(one.Access);
        harness.Main.UndoText.Should().Be("Undo: Duplicate sub-object 0x1018:01 to 0x1018:03");

        harness.Document.Undo();

        harness.Document.SelectedEntry.Should().BeSameAs(one);
        harness.Document.Entries.Should().NotContain(copy);
        harness.Document.IsModified.Should().BeFalse();

        harness.Document.Redo();

        harness.Document.SelectedEntry.Should().BeSameAs(copy);
    }

    [Fact]
    public async Task Sub_index_0_is_not_offered_a_duplicate()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel zero = Select(harness, 0x1018, 0);

        zero.CanDuplicate.Should().BeFalse();
        harness.Main.DuplicateObjectCommand.CanExecute(null).Should().BeFalse();
    }

    [Theory]
    [InlineData(StructureAction.Move, (byte)1)]
    [InlineData(StructureAction.Duplicate, (byte)1)]
    [InlineData(StructureAction.Move, null)]
    public async Task Typed_text_is_applied_before_a_move_or_duplicate_and_invalid_text_stops_it(StructureAction action, byte? subIndex)
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, subIndex is null ? (ushort)0x1017 : (ushort)0x1018, subIndex);
        entry.DefaultValueField.BeginEdit();
        entry.DefaultValueField.EditText = "not a number";

        harness.Document.Run(action);

        harness.Document.StructureForm.Should().BeNull();
        harness.Document.History.CanUndo.Should().BeFalse();
        entry.DefaultValueField.HasError.Should().BeTrue();

        entry.DefaultValueField.EditText = "7";
        harness.Document.Run(action);
        if (harness.Document.StructureForm is { } form)
        {
            form.IndexText = subIndex is null ? "2017" : "5";
            form.SubmitCommand.Execute(null);
        }

        harness.Document.History.Position.Should().Be(2, "the value and the change of the structure");
        harness.Document.SelectedEntry!.DefaultValue.Should().Be("7");
    }

    [Fact]
    public async Task The_palette_offers_a_move_where_the_selection_allows_it()
    {
        Harness harness = await OpenAsync();
        Select(harness, 0x1018);
        harness.Main.Palette.Open();
        harness.Main.Palette.Query = "Move";
        harness.Main.Palette.Results.Single(r => r.Title == "Move…").IsAvailable.Should().BeFalse();

        Select(harness, 0x1017);
        harness.Main.Palette.Open();
        harness.Main.Palette.Query = "Move";
        harness.Main.Palette.Run(harness.Main.Palette.Results.Single(r => r.Title == "Move…"));

        harness.Document.StructureForm!.Title.Should().Be("Move 0x1017");
    }

    private static void Edit(ObjectEntryViewModel entry, string text)
    {
        entry.DefaultValueField.BeginEdit();
        entry.DefaultValueField.EditText = text;
        entry.DefaultValueField.Commit();
    }

    [Fact]
    public async Task Added_and_removed_objects_are_saved_and_read_again()
    {
        Harness harness = await OpenAsync();
        AddObjectForm(harness, "2001", "Speed").SubmitCommand.Execute(null);
        Select(harness, 0x1017);
        harness.Main.RemoveEntryCommand.Execute(null);
        string path = harness.Document.Document.FilePath!;

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Document.IsModified.Should().BeFalse();
        var again = new Harness();
        await again.Main.OpenFileAsync(path);
        again.Document.Entries.Select(e => e.FullAddress).Should().Contain("0x2001").And.NotContain("0x1017");

        // The history goes on after the save.
        harness.Document.Undo();
        harness.Document.Entries.Select(e => e.FullAddress).Should().Contain("0x1017");
    }

    [Fact]
    public async Task A_new_document_can_be_changed_and_its_preview_follows()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        harness.Document.ShowSource = true;

        AddObjectForm(harness, "2001", "Speed").SubmitCommand.Execute(null);

        harness.Document.Source!.Lines.Select(l => l.Text).Should().Contain("[2001]");
    }

    [Theory]
    [InlineData("roundtrip/lf.xdd")]
    public async Task A_locked_document_offers_none_of_it(string file)
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile(file));
        harness.Document.SetLocked(true);
        ObjectEntryViewModel entry = Select(harness, 0x1018);

        harness.Document.CanAddObject.Should().BeFalse();
        (entry.ShowStructureActions || entry.CanAddSubObject || entry.CanDuplicate || entry.CanMove || entry.CanRemove).Should().BeFalse();
        harness.Main.AddObjectCommand.CanExecute(null).Should().BeFalse();
        harness.Main.AddSubObjectCommand.CanExecute(null).Should().BeFalse();
        harness.Main.DuplicateObjectCommand.CanExecute(null).Should().BeFalse();
        harness.Main.MoveEntryCommand.CanExecute(null).Should().BeFalse();
        harness.Main.RemoveEntryCommand.CanExecute(null).Should().BeFalse();

        harness.Document.BeginAddObject();
        harness.Document.Run(StructureAction.Remove);

        harness.Document.StructureForm.Should().BeNull();
        harness.Document.History.CanUndo.Should().BeFalse();
        harness.Main.Palette.Open();
        harness.Main.Palette.Query = "object";
        harness.Main.Palette.Results.Select(r => r.Title).Should().NotContain("Add object…");
    }

    [Fact]
    public async Task The_palette_offers_what_the_selection_allows()
    {
        Harness harness = await OpenAsync();
        Select(harness, 0x1018);

        harness.Main.Palette.Open();
        harness.Main.Palette.Query = "sub-object";
        harness.Main.Palette.Results.Select(r => r.Title).Should().Contain("Add sub-object…");
        harness.Main.Palette.Query = "Remove";
        harness.Main.Palette.Results.Single(r => r.Title == "Remove").Shortcut.Should().Be(ShortcutText.Remove());

        harness.Main.Palette.Run(harness.Main.Palette.Results.Single(r => r.Title == "Remove"));

        harness.Document.Entries.Should().NotContain(e => e.Index == 0x1018);
    }
}

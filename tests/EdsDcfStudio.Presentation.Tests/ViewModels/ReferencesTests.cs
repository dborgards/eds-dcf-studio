using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Where the selected object is used, and what a move says about the references it leaves behind.</summary>
public sealed class ReferencesTests : IDisposable
{
    private static readonly string[] LeftByThePressure =
        ["0x1A00:02", "0x2100", "[DynamicChannels] Range1", "[M1SubExtends]"];

    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    private async Task<Harness> OpenAsync(string testFile = "references.dcf")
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

    private static StructureFormViewModel MoveForm(Harness harness, ushort index, byte? subIndex = null)
    {
        Select(harness, index, subIndex).MoveCommand.Execute(null);
        return harness.Document.StructureForm!;
    }

    private static void Move(Harness harness, ushort index, byte? subIndex, string to)
    {
        StructureFormViewModel form = MoveForm(harness, index, subIndex);
        form.IndexText = to;
        form.SubmitCommand.Execute(null);
        harness.Document.StructureForm.Should().BeNull();
    }

    private static IEnumerable<string> Left(Harness harness) => harness.Document.LeftBehind.Select(r => r.Address);

    [Fact]
    public async Task The_places_that_use_the_selected_object_are_listed_and_lead_there()
    {
        Harness harness = await OpenAsync();
        harness.Document.ShowReferences.Should().BeFalse("nothing is selected");

        Select(harness, 0x2000);

        harness.Document.ShowReferences.Should().BeTrue();
        harness.Document.References.Select(r => r.ToString()).Should().Equal(
            "0x1381:01, Plain data, SRDO 1 · DefaultValue, → 0x2000:01",
            "0x1A00:01, First object, TPDO 1 · DefaultValue, ParameterValue, → 0x2000:01",
            "0x1A00:02, Second object, TPDO 1 · DefaultValue, → 0x2000:02",
            "0x1FA0:01, Block, MPDO · DefaultValue, → 0x2000:01 … 0x2000:02",
            "0x1FD0:01, Received, MPDO · DefaultValue, → 0x2000:03",
            "0x2100, Pressure inverted, ObjectLinks 1, → 0x2000",
            "0x2100, Pressure inverted, ObjectLinks 2, → 0x2000",
            "0x2100, Pressure inverted, InvertedSRAD, → 0x2000:01",
            "[DynamicChannels] Range1, → 0x2000 … 0x20FF",
            "[M1SubExtends], → 0x2000");

        ObjectReferenceViewModel mapping = harness.Document.References[1];
        mapping.CanGo.Should().BeTrue();
        harness.Document.GoToReferenceCommand.Execute(null);
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x2000");
        (mapping.HasName, mapping.HasDetail).Should().Be((true, true));
        (harness.Document.References[^1].HasName, harness.Document.References[^1].HasDetail).Should().Be((false, false));

        harness.Document.GoToReferenceCommand.Execute(mapping);

        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1A00:01");
        harness.Document.HasNoReferences.Should().BeTrue();
    }

    [Theory]
    [InlineData("[DynamicChannels] Range1", "Range1=0x2000-0x20FF")]
    [InlineData("[M1SubExtends]", "1=0x2000")]
    public async Task A_place_no_object_holds_leads_to_its_line_in_the_text(string place, string line)
    {
        Harness harness = await OpenAsync();
        Select(harness, 0x2000);
        ObjectReferenceViewModel reference = harness.Document.References.Single(r => r.Address == place);
        reference.CanGo.Should().BeTrue();

        harness.Document.GoToReferenceCommand.Execute(reference);

        harness.Document.ShowSource.Should().BeTrue();
        harness.Document.Source!.SelectedLine!.Text.Should().Be(line);
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x2000", "the list stays in sight");
    }

    [Fact]
    public async Task A_place_the_text_does_not_have_opens_the_text_only()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        var reference = new ObjectReference(ObjectReferenceKind.DynamicChannel, null, null, null, "[DynamicChannels] Range1", 0x2000, null, 0x20FF, null);

        harness.Document.GoToReferenceCommand.Execute(ObjectReferenceViewModel.Rows([reference], (_, _) => null, hasSections: true).Single());

        harness.Document.ShowSource.Should().BeTrue();
        harness.Document.Source!.SelectedLine.Should().BeNull();
    }

    [Fact]
    public async Task The_list_follows_an_edit_its_undo_and_the_selection()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x1FA0, 1);
        entry.DefaultValueField.BeginEditCommand.Execute(null);
        entry.DefaultValueField.EditText = "0x01600000";
        entry.DefaultValueField.Commit();
        Select(harness, 0x6000);
        harness.Document.References.Should().ContainSingle(r => r.Address == "0x1FA0:01");

        harness.Document.Undo();
        Select(harness, 0x6000);
        harness.Document.References.Should().BeEmpty();

        harness.Document.SelectedNode = null;
        harness.Document.ShowReferences.Should().BeFalse();
        harness.Document.References.Should().BeEmpty();
    }

    [Fact]
    public async Task The_form_of_a_move_names_what_cannot_follow_in_the_language_of_the_user()
    {
        Harness harness = await OpenAsync();

        StructureFormViewModel form = MoveForm(harness, 0x2000);

        form.HasWarning.Should().BeTrue();
        form.WarningText.Should().Be(
            "References that cannot be updated and will keep the old address: 4 (0x1A00:02, 0x2100, [DynamicChannels] Range1, [M1SubExtends])");
        harness.Localizer.SetLanguage("de");
        form.WarningText.Should().StartWith("Verweise, die nicht mitgeführt werden können");

        MoveForm(harness, 0x6040).HasWarning.Should().BeFalse("nothing names it");
        Select(harness, 0x2000).DuplicateCommand.Execute(null);
        harness.Document.StructureForm!.HasWarning.Should().BeFalse("a copy leaves the object where it is");
        harness.Document.StructureForm!.WarningText.Should().BeEmpty();
    }

    [Fact]
    public async Task A_move_warns_of_what_it_left_behind_until_it_is_taken_back()
    {
        Harness harness = await OpenAsync();
        harness.Document.HasLeftBehind.Should().BeFalse();

        Move(harness, 0x2000, null, "2200");

        harness.Main.StatusText.Should().Be("0x2000 moved to 0x2200. References that followed: 6. Left behind: 4.");
        Left(harness).Should().Equal(LeftByThePressure);
        harness.Document.References.Select(r => r.Address).Should().Equal("0x1381:01", "0x1A00:01", "0x1FA0:01", "0x1FD0:01", "0x2100", "0x2100");

        harness.Document.Undo();

        harness.Main.StatusText.Should().Be("0x2200 moved to 0x2000. References that followed: 6.");
        harness.Document.HasLeftBehind.Should().BeFalse();

        harness.Document.Redo();

        Left(harness).Should().Equal(LeftByThePressure);

        harness.Document.DismissLeftBehindCommand.Execute(null);

        harness.Document.HasLeftBehind.Should().BeFalse();
    }

    // Lists of multiplexed PDOs follow like a mapping, and what is shown has to as well.
    [Fact]
    public async Task An_entry_of_an_MPDO_list_shows_the_value_a_move_gave_it()
    {
        Harness harness = await OpenAsync();
        string before = Select(harness, 0x1FD0, 1).DefaultValue!;

        Move(harness, 0x2000, null, "2200");
        Select(harness, 0x1FD0, 1).DefaultValue.Should().NotBe(before)
            .And.Be(harness.Document.Document.ObjectDictionary.Objects[0x1FD0].SubObjects[1].DefaultValue);

        harness.Document.Undo();
        Select(harness, 0x1FD0, 1).DefaultValue.Should().Be(before);
    }

    [Fact]
    public async Task A_place_that_is_corrected_leaves_the_warning()
    {
        Harness harness = await OpenAsync();
        Move(harness, 0x2000, 1, "9");
        Left(harness).Should().Equal(["0x1FA0:01"], "a block cannot follow one of its sub-objects");

        ObjectEntryViewModel entry = Select(harness, 0x1FA0, 1);
        entry.DefaultValueField.BeginEditCommand.Execute(null);
        entry.DefaultValueField.EditText = "0x01200009";
        entry.DefaultValueField.Commit();

        harness.Document.HasLeftBehind.Should().BeFalse();
    }

    // The first address is empty and the block asks for it, even though it has the new one as well.
    [Theory]
    [InlineData((byte)1, (ushort)0x1FA0, "0x04200001", "0x01200004")]
    [InlineData((byte)3, (ushort)0x1FD0, "0x0220000321000005", "0x0120000421000005")]
    public async Task A_block_of_an_MPDO_list_with_the_old_and_the_new_sub_index_stays_in_the_warning(
        byte moved, ushort list, string both, string corrected)
    {
        Harness harness = await OpenAsync();
        string address = FormattableString.Invariant($"0x{list:X4}:01");
        SetEntry(both);

        Move(harness, 0x2000, moved, "4");
        Left(harness).Should().Contain(address);

        SetEntry(corrected);
        Left(harness).Should().NotContain(address);

        void SetEntry(string value)
        {
            ObjectEntryViewModel entry = Select(harness, list, 1);
            entry.DefaultValueField.BeginEditCommand.Execute(null);
            entry.DefaultValueField.EditText = value;
            entry.DefaultValueField.Commit();
        }
    }

    [Fact]
    public async Task Removing_a_used_object_warns_of_what_still_names_it_until_it_is_taken_back()
    {
        Harness harness = await OpenAsync();

        Select(harness, 0x2000).RemoveCommand.Execute(null);

        harness.Main.StatusText.Should().Be("0x2000 removed. Places that still name it: 8.");
        Left(harness).Should().Equal(
            ["0x1381:01", "0x1A00:01", "0x1A00:02", "0x1FA0:01", "0x1FD0:01", "0x2100", "0x2100", "0x2100"],
            "the range of a dynamic channel and the list of a module do without the object");

        harness.Document.Undo();

        harness.Main.StatusText.Should().Be("0x2000 restored.");
        harness.Document.HasLeftBehind.Should().BeFalse();

        harness.Document.Redo();

        Left(harness).Should().HaveCount(8);
    }

    [Fact]
    public async Task Removing_a_sub_object_warns_of_what_names_that_sub_object()
    {
        Harness harness = await OpenAsync();

        Select(harness, 0x2000, 3).RemoveCommand.Execute(null);

        harness.Main.StatusText.Should().Be("0x2000:03 removed. Places that still name it: 1.");
        Left(harness).Should().Equal("0x1FD0:01");
    }

    [Fact]
    public async Task Removing_what_nothing_names_does_not_warn()
    {
        Harness harness = await OpenAsync();

        Select(harness, 0x6040).RemoveCommand.Execute(null);

        harness.Main.StatusText.Should().Be("0x6040 removed.");
        harness.Document.HasLeftBehind.Should().BeFalse();
    }

    // The address was given up by a move once; what counts is how it was given up last.
    [Fact]
    public async Task A_removal_after_a_move_that_was_undone_warns_as_a_removal()
    {
        Harness harness = await OpenAsync();
        Move(harness, 0x2000, null, "2200");
        harness.Document.Undo();

        Select(harness, 0x2000).RemoveCommand.Execute(null);

        Left(harness).Should().HaveCount(8).And.NotContain("[M1SubExtends]");
    }

    // 0x1FA0:01 names 0x2200 before anything is there, which is no change's doing.
    [Fact]
    public async Task A_removal_that_was_undone_does_not_warn_when_its_address_empties_again()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x1FA0, 1);
        entry.DefaultValueField.BeginEditCommand.Execute(null);
        entry.DefaultValueField.EditText = "0x01220001";
        entry.DefaultValueField.Commit();
        Move(harness, 0x6040, null, "2200");
        Select(harness, 0x2200).RemoveCommand.Execute(null);
        Left(harness).Should().Equal("0x1FA0:01");

        harness.Document.Undo();
        harness.Document.Undo();

        harness.Document.GoTo(0x2200, null).Should().BeFalse();
        harness.Document.HasLeftBehind.Should().BeFalse();
    }

    [Fact]
    public async Task Undoing_a_later_removal_leaves_the_warning_of_an_earlier_one()
    {
        Harness harness = await OpenAsync();
        Select(harness, 0x2000).RemoveCommand.Execute(null);
        Move(harness, 0x6040, null, "2000");
        harness.Document.HasLeftBehind.Should().BeFalse("the address is taken again");
        Select(harness, 0x2000).RemoveCommand.Execute(null);

        harness.Document.Undo();
        harness.Document.Undo();

        Left(harness).Should().HaveCount(8);
    }

    [Fact]
    public async Task A_closed_warning_stays_closed_when_the_removal_is_undone_and_returns_when_it_is_made_again()
    {
        Harness harness = await OpenAsync();
        Select(harness, 0x2000).RemoveCommand.Execute(null);
        harness.Document.DismissLeftBehindCommand.Execute(null);

        harness.Document.Undo();
        harness.Document.HasLeftBehind.Should().BeFalse();

        harness.Document.Redo();
        Left(harness).Should().HaveCount(8);
    }

    [Fact]
    public void A_place_in_a_module_says_which_and_leads_nowhere()
    {
        var reference = new ObjectReference(ObjectReferenceKind.PdoMapping, 0x1A00, 1, 2, "DefaultValue", 0x2000, 1, 0x2000, 1);

        ObjectReferenceViewModel row = ObjectReferenceViewModel.Rows([reference], (_, _) => "not asked", hasSections: false).Single();

        row.ToString().Should().Be("M2 0x1A00:01, TPDO 1 · DefaultValue, → 0x2000:01");
        row.CanGo.Should().BeFalse();
    }

    [Fact]
    public void A_place_whose_object_has_no_entry_is_shown_without_a_name()
    {
        var reference = new ObjectReference(ObjectReferenceKind.PdoMapping, 0x1600, 1, null, "DefaultValue", 0x2000, 1, 0x2000, 1);

        ObjectReferenceViewModel.Rows([reference], (_, _) => null, hasSections: false).Single().ToString()
            .Should().Be("0x1600:01, RPDO 1 · DefaultValue, → 0x2000:01");
    }

    [Fact]
    public async Task A_sub_object_that_goes_with_the_object_type_leaves_a_warning_until_that_is_taken_back()
    {
        Harness harness = await OpenWithOneChannelAsync(text => text);
        ObjectEntryViewModel entry = Select(harness, 0x2000);

        ChooseVar(entry);

        harness.Document.Document.ObjectDictionary.Objects[0x2000].SubObjects.Should().BeEmpty();
        Left(harness).Should().BeEquivalentTo(["0x1381:01", "0x1A00:01", "0x1FA0:01", "0x2100"], "the object itself is still there");
        harness.Main.StatusText.Should().Be("Places that name what is gone: 4.");

        harness.Document.Undo();

        harness.Document.HasLeftBehind.Should().BeFalse();
        harness.Main.StatusText.Should().Be("Taken back: Change object type of 0x2000");

        harness.Document.Redo();

        Left(harness).Should().HaveCount(4);
    }

    [Fact]
    public async Task Sub_index_0_is_not_missed_because_it_names_an_object_without_sub_objects()
    {
        Harness harness = await OpenWithOneChannelAsync(text => text.Replace("0x02200001", "0x01200000", StringComparison.Ordinal));

        ChooseVar(Select(harness, 0x2000));

        Left(harness).Should().Contain("0x1A00:01").And.NotContain("0x1FA0:01");
    }

    [Fact]
    public async Task What_nothing_names_goes_with_the_object_type_without_a_warning()
    {
        Harness harness = await OpenAsync();

        ChooseVar(Select(harness, 0x1FD0));

        harness.Document.Document.ObjectDictionary.Objects[0x1FD0].SubObjects.Should().BeEmpty();
        harness.Document.HasLeftBehind.Should().BeFalse();
        harness.Main.StatusText.Should().NotContain("gone");
    }

    [Fact]
    public async Task Objects_that_go_with_a_take_over_leave_a_warning()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(_files.Copy("references.dcf"));
        DocumentViewModel used = harness.Document;
        string other = Path.Join(_files.Directory, "other.dcf");
        string text = File.ReadAllText(Harness.TestFile("references.dcf"));
        await File.WriteAllTextAsync(other, WithoutPressure(text), TestContext.Current.CancellationToken);
        await harness.Main.OpenFileAsync(other);
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        await harness.Main.Compare.Running;

        await harness.Main.Compare.TakeToLeftCommand.ExecuteAsync(harness.Main.Compare.Rows.First(r => r.Address == "0x2000"));

        used.Document.ObjectDictionary.Objects.Should().NotContainKey(0x2000);
        used.LeftBehind.Should().HaveCount(8);
        harness.Main.StatusText.Should().Be("0x2000 taken over into references.dcf, not saved yet. Places that name what is gone: 8.");

        used.Undo();

        used.HasLeftBehind.Should().BeFalse();
        harness.Main.StatusText.Should().Be("0x2000 in references.dcf is as it was before.");
    }

    [Fact]
    public async Task A_document_without_a_status_line_keeps_the_warning_in_its_card()
    {
        Harness harness = await OpenWithOneChannelAsync(text => text);
        var alone = new DocumentViewModel(harness.Document.Document, new DeviceDocumentService(), harness.Localizer, harness.Clipboard);
        alone.GoTo(0x2000, null);

        ChooseVar(alone.SelectedEntry!);

        alone.LeftBehind.Should().HaveCount(4);
    }

    private static void ChooseVar(ObjectEntryViewModel entry)
    {
        entry.ObjectTypeField.BeginEdit();
        entry.ObjectTypeField.Choose("VAR");
    }

    // Only an ARRAY of one element can become a VAR.
    private async Task<Harness> OpenWithOneChannelAsync(Func<string, string> change)
    {
        string text = await File.ReadAllTextAsync(Harness.TestFile("references.dcf"), TestContext.Current.CancellationToken);
        int second = text.IndexOf("[2000sub2]", StringComparison.Ordinal);
        int next = text.IndexOf("[2100]", StringComparison.Ordinal);
        string path = Path.Join(_files.Directory, "one-channel.dcf");
        await File.WriteAllTextAsync(path, change(text[..second] + text[next..]), TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        return harness;
    }

    // The same file without the sections of 0x2000.
    private static string WithoutPressure(string text)
    {
        int first = text.IndexOf("[2000]", StringComparison.Ordinal);
        int next = text.IndexOf("[2100]", StringComparison.Ordinal);
        return text[..first] + text[next..];
    }

    [Fact]
    public async Task A_range_the_object_stays_in_is_not_left_behind()
    {
        Harness harness = await OpenAsync();

        Move(harness, 0x2000, null, "2080");

        Left(harness).Should().Equal(LeftByThePressure.Where(a => a != "[DynamicChannels] Range1"));
    }
}

using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Changes of SRDO mappings, of the attributes that belong to them, and the signature that follows.</summary>
public sealed class SrdoEditingTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    // The sample encoder; each change must meet something in the file.
    private async Task<Harness> OpenAsync(string name = "safety-encoder.dcf", params (string Old, string New)[] changes)
    {
        string text = (await File.ReadAllTextAsync(Harness.TestFile(name), TestContext.Current.CancellationToken)).ReplaceLineEndings("\n");
        foreach ((string old, string @new) in changes)
        {
            text.Should().Contain(old);
            text = text.Replace(old, @new, StringComparison.Ordinal);
        }

        string path = Path.Join(_files.Directory, name);
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        return harness;
    }

    private static SrdoViewModel Srdo(Harness harness, int number)
    {
        harness.Document.ShowSrdos = true;
        return harness.Document.Srdos!.Srdos[number - 1];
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

    private static string? Signature(Harness harness, byte number) => Select(harness, 0x13FF, number).Value;

    [Fact]
    public async Task The_signature_of_an_EDS_with_formulas_follows_for_its_node_id()
    {
        Harness harness = await OpenAsync("safety-encoder.eds",
            ("DefaultValue=0x00000101", "DefaultValue=0xFF+2*$NODEID"), ("DefaultValue=0x00000102", "DefaultValue=0x100+2*$NODEID"));

        Srdo(harness, 1).Pairs[0].RemoveCommand.Execute(null);

        Srdo(harness, 1).SignatureText.Should().Contain("with node-ID 1.").And.NotContain("0x5609");
        Srdo(harness, 1).IsSignatureRight.Should().BeTrue();
    }

    [Fact]
    public async Task A_signature_written_as_a_formula_is_left_alone()
    {
        // The configuration has node-ID 5.
        Harness harness = await OpenAsync("safety-encoder.dcf", ("DefaultValue=0x5609", "DefaultValue=0x5609\nParameterValue=$NODEID+0x5604"));
        Srdo(harness, 1).IsSignatureRight.Should().BeTrue();

        Srdo(harness, 1).Pairs[0].RemoveCommand.Execute(null);

        Signature(harness, 1).Should().Be("$NODEID+0x5604");
        Srdo(harness, 1).IsSignatureRight.Should().BeFalse();
    }

    [Fact]
    public async Task A_pair_is_removed_and_mapped_again_and_the_signature_follows()
    {
        Harness harness = await OpenAsync();
        Srdo(harness, 1).Pairs[0].RemoveName.Should().Be("Remove the pair from the SRDO, 1");

        Srdo(harness, 1).Pairs[0].RemoveCommand.Execute(null);

        Srdo(harness, 1).Pairs.Single().Entries.Select(e => e.Address).Should().Equal("0x6130:00", "0x6131:00");
        Srdo(harness, 1).IsSignatureRight.Should().BeTrue();
        harness.Main.StatusText.Should().Be("The signature in 0x13FF was calculated anew: SRDO 1.");
        harness.Main.UndoText.Should().Contain("Remove 0x6120:00 from SRDO 1");

        Select(harness, 0x6120);
        Srdo(harness, 1).OfferText.Should().Be("Map 0x6120:00 with 0x6121:00");
        Srdo(harness, 1).MapOfferedCommand.Execute(null);

        Srdo(harness, 1).Entries.Select(e => e.Address).Should().Equal("0x6130:00", "0x6131:00", "0x6120:00", "0x6121:00");
        Srdo(harness, 1).IsSignatureRight.Should().BeTrue();
    }

    [Fact]
    public async Task A_pair_moves_with_the_selection_and_the_signature_follows()
    {
        Harness harness = await OpenAsync();
        SrdoPairViewModel first = Srdo(harness, 1).Pairs[0];
        (first.MoveUpName, first.MoveDownName).Should().Be(("Move the pair towards the start, 1", "Move the pair towards the end, 1"));
        (first.MoveUpCommand.CanExecute(null), first.MoveDownCommand.CanExecute(null)).Should().Be((false, true));
        Srdo(harness, 2).Pairs.Single().Should().Match<SrdoPairViewModel>(p => !p.CanMoveUp && !p.CanMoveDown, "it is alone");

        first.MoveDownCommand.Execute(null);

        Srdo(harness, 1).Entries.Select(e => e.Address).Should().Equal("0x6130:00", "0x6131:00", "0x6120:00", "0x6121:00");
        Srdo(harness, 1).IsSignatureRight.Should().BeTrue();
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1381:03");
        harness.Main.UndoText.Should().Contain("Move 0x6120:00 in SRDO 1");
        SrdoPairViewModel last = Srdo(harness, 1).Pairs[1];
        (last.MoveUpCommand.CanExecute(null), last.MoveDownCommand.CanExecute(null)).Should().Be((true, false));

        last.MoveUpCommand.Execute(null);

        Srdo(harness, 1).Entries.Select(e => e.Address).Should().Equal("0x6120:00", "0x6121:00", "0x6130:00", "0x6131:00");
        harness.Document.Undo();
        harness.Document.Undo();
        harness.Document.IsModified.Should().BeFalse();
        Srdo(harness, 1).IsSignatureRight.Should().BeTrue();
    }

    [Fact]
    public async Task Undo_and_redo_take_the_signature_along()
    {
        Harness harness = await OpenAsync();
        Signature(harness, 1).Should().BeNullOrEmpty("the file has the default only");

        Type(Select(harness, 0x1301, 3).ValueField, "30").Should().BeTrue();

        string? written = Signature(harness, 1);
        written.Should().StartWith("0x");
        Srdo(harness, 1).IsSignatureRight.Should().BeTrue();

        harness.Document.Undo();

        harness.Main.StatusText.Should().Be("The signature in 0x13FF is as before: SRDO 1.");
        Signature(harness, 1).Should().BeNullOrEmpty();
        harness.Document.IsModified.Should().BeFalse();
        Srdo(harness, 1).IsSignatureRight.Should().BeTrue();

        harness.Document.Redo();

        Signature(harness, 1).Should().Be(written);
        Srdo(harness, 1).IsSignatureRight.Should().BeTrue();
    }

    [Fact]
    public async Task A_wrong_signature_stays_wrong_until_it_is_written_on_purpose()
    {
        Harness harness = await OpenAsync();
        Type(Select(harness, 0x1303, 3).ValueField, "30").Should().BeTrue();
        Srdo(harness, 3).IsSignatureRight.Should().BeFalse("nobody confirmed these parameters");
        Srdo(harness, 1).CanStoreSignature.Should().BeFalse("it is stored already");
        Srdo(harness, 1).StoreSignatureCommand.CanExecute(null).Should().BeFalse();

        Srdo(harness, 3).StoreSignatureCommand.Execute(null);

        Srdo(harness, 3).IsSignatureRight.Should().BeTrue();
        Srdo(harness, 3).CanStoreSignature.Should().BeFalse();
        harness.Main.StatusText.Should().Be("The signature in 0x13FF was calculated anew: SRDO 3.");
        harness.Main.UndoText.Should().Contain("Write the signature of SRDO 3");

        harness.Document.Undo();

        Srdo(harness, 3).IsSignatureRight.Should().BeFalse();
        harness.Main.StatusText.Should().Be("The signature in 0x13FF is as before: SRDO 3.");
    }

    [Fact]
    public async Task What_was_typed_last_is_part_of_the_signature_and_can_keep_it_from_being_written()
    {
        Harness harness = await OpenAsync();
        SrdoViewModel shown = Srdo(harness, 3);
        ObjectFieldViewModel field = Select(harness, 0x13FF, 3).ValueField;
        field.BeginEdit();
        field.EditText = "no number";

        shown.StoreSignatureCommand.Execute(null);
        harness.Document.IsModified.Should().BeFalse("the text that was typed is refused");

        // The right one, typed just now: nothing is left to write.
        field.EditText = "0x06C3";
        shown.StoreSignatureCommand.Execute(null);
        harness.Main.UndoText.Should().Contain("ParameterValue");
        Srdo(harness, 3).IsSignatureRight.Should().BeTrue();
    }

    [Fact]
    public async Task A_move_takes_the_mapping_along_and_says_so_with_the_signature()
    {
        Harness harness = await OpenAsync();
        Select(harness, 0x6121).MoveCommand.Execute(null);
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.HasWarning.Should().BeFalse();
        form.IndexText = "6129";
        form.SubmitCommand.Execute(null);

        harness.Main.StatusText.Should().Be("0x6121 moved to 0x6129. References that followed: 2. The signature in 0x13FF was calculated anew: SRDO 1.");
        Srdo(harness, 1).Entries.Select(e => e.Address).Should().StartWith(["0x6120:00", "0x6129:00"]);
        Srdo(harness, 1).IsSignatureRight.Should().BeTrue();
        Select(harness, 0x6120).InvertedSradField.Other.Should().Be("0x6129:00");
    }

    [Fact]
    public async Task The_selected_object_is_offered_or_the_view_says_why_it_cannot_be_mapped()
    {
        Harness harness = await OpenAsync();
        Select(harness, 0x6126, 1);
        (Srdo(harness, 1).HasOffer, Srdo(harness, 3).HasOffer, Srdo(harness, 3).HasOfferNote).Should().Be((true, false, false), "SRDO 3 is received");
        SrdoMapViewModel map = harness.Document.Srdos!;
        map.Accepts(harness.Document.SelectedEntry!).Should().BeTrue();
        Srdo(harness, 1).Accepts(null).Should().BeFalse();

        ObjectEntryViewModel record = Select(harness, 0x6126);
        Srdo(harness, 1).HasOffer.Should().BeFalse("its sub-object is mapped, not the ARRAY");
        Srdo(harness, 1).MapOfferedCommand.Execute(null);
        Srdo(harness, 1).Map(record);
        harness.Document.IsModified.Should().BeFalse();

        Srdo(harness, 1).Map(Select(harness, 0x6126, 1));
        Srdo(harness, 1).Entries.Select(e => e.Address).Should().EndWith(["0x6126:01", "0x6127:01"]);
        Srdo(harness, 1).Map(Select(harness, 0x6120));
        Srdo(harness, 1).OfferNote.Should().Be("0x6120:00 needs more bits than are free");

        Type(Select(harness, 0x6120).InvertedSradField, string.Empty).Should().BeTrue();
        Srdo(harness, 2).OfferNote.Should().Be("InvertedSRAD of 0x6120:00 names no object of the same length that can be mapped");
    }

    [Fact]
    public async Task A_document_that_is_locked_takes_nothing()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x6120);
        SrdoViewModel srdo = Srdo(harness, 1);
        srdo.CanChange.Should().BeTrue();

        harness.Document.SetLocked(true);
        harness.Document.Srdos!.Reload();

        Srdo(harness, 1).CanChange.Should().BeFalse();
        Srdo(harness, 1).HasOffer.Should().BeFalse();
        Srdo(harness, 1).Accepts(entry).Should().BeFalse();
        Srdo(harness, 3).CanStoreSignature.Should().BeFalse();
        srdo.Pairs[0].RemoveCommand.Execute(null);
        ((IPdoHost)harness.Document).StoreSignature(3);
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task The_attributes_of_a_safety_relevant_object_can_be_changed()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x6120);
        (entry.InvertedSradField.CanEdit, entry.CanEditSrdoMapping, entry.ShowFlagEditors, entry.ShowSrdoChip).Should().Be((true, true, true, false));
        entry.InvertedSradField.Other.Should().Be("0x6121:00");

        Type(entry.InvertedSradField, "nothing").Should().BeFalse();
        entry.InvertedSradField.ErrorText.Should().StartWith("Enter the address of an object in hexadecimal");
        entry.InvertedSradField.EditText = "6131";
        entry.InvertedSradField.Commit().Should().BeTrue();
        (entry.InvertedSradField.Text, entry.InvertedSradField.Other).Should().Be(("0x613100", "0x6131:00"));
        harness.Main.UndoText.Should().Contain("InvertedSRAD");

        entry.IsSrdoMapped = entry.SrdoMapping;
        entry.IsSrdoMapped.Should().BeTrue();
        entry.IsSrdoMapped = false;
        entry.Model.SrdoMapping.Should().BeFalse();
        harness.Main.UndoText.Should().Contain("SRDOMapping");
        harness.Document.Undo();
        entry.IsSrdoMapped.Should().BeTrue();

        ObjectEntryViewModel sub = Select(harness, 0x6126, 1);
        Type(sub.InvertedSradField, "0x6131:00").Should().BeTrue();
        sub.InvertedSradField.Text.Should().Be("0x613100");
        sub.IsSrdoMapped = false;
        sub.Model.SubObjects[1].SrdoMapping.Should().BeFalse();
        harness.Document.Undo();
        (sub.IsSrdoMapped, sub.ObjectLinksField.IsVisible).Should().Be((true, false));
    }

    [Fact]
    public async Task Undo_leaves_a_file_without_the_key_without_it()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x1000);
        entry.Model.SrdoMappingSpecified.Should().BeFalse();

        entry.IsSrdoMapped = true;
        (entry.Model.SrdoMapping, entry.Model.SrdoMappingSpecified).Should().Be((true, true));
        harness.Document.Undo();

        (entry.Model.SrdoMapping, entry.Model.SrdoMappingSpecified).Should().Be((false, false));
    }

    [Fact]
    public async Task ParamRefd_and_the_links_can_be_changed()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x6120);
        Type(entry.ParamRefdField, new string('x', 250)).Should().BeFalse();
        entry.ParamRefdField.ErrorText.Should().Be("The text can have at most 249 characters.");
        entry.ParamRefdField.EditText = "=A1-B2";
        entry.ParamRefdField.Commit().Should().BeTrue();
        (entry.ParamRefdField.Text, entry.Model.ParamRefd).Should().Be(("=A1-B2", "=A1-B2"));
        ObjectEntryViewModel sub = Select(harness, 0x6126, 1);
        Type(sub.ParamRefdField, "=A1-B3").Should().BeTrue();
        sub.ParamRefdField.Text.Should().Be("=A1-B3");

        entry = Select(harness, 0x6120);
        Type(entry.ObjectLinksField, "6121 and more").Should().BeFalse();
        entry.ObjectLinksField.ErrorText.Should().StartWith("Enter indices in hexadecimal");
        entry.ObjectLinksField.EditText = "6121; 0x1381";
        entry.ObjectLinksField.Commit().Should().BeTrue();
        entry.ObjectLinksField.Text.Should().Be("0x6121, 0x1381");
        harness.Main.UndoText.Should().Contain("ObjectLinks");
        harness.Document.Undo();
        entry.ObjectLinksField.HasText.Should().BeFalse();
    }

    [Fact]
    public async Task A_device_without_SRDOs_is_not_offered_their_attributes_until_it_has_one()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(_files.Copy("sample-node.dcf"));
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        (entry.InvertedSradField.IsVisible, entry.CanEditSrdoMapping, entry.ObjectLinksField.CanEdit).Should().Be((false, false, true));

        harness.Document.BeginAddObject();
        StructureFormViewModel form = harness.Document.StructureForm!;
        form.IndexText = "1301";
        form.Name = "SRDO communication parameter";
        form.SubmitCommand.Execute(null);

        harness.Document.HasSrdos.Should().BeTrue();
        (entry.InvertedSradField.IsVisible, entry.CanEditSrdoMapping).Should().Be((true, true));
        harness.Document.Undo();
        (entry.InvertedSradField.IsVisible, entry.CanEditSrdoMapping).Should().Be((false, false));
    }

    [Fact]
    public async Task A_view_that_is_out_of_date_changes_nothing_that_is_not_there()
    {
        Harness harness = await OpenAsync();
        Select(harness, 0x6126, 1);
        SrdoViewModel shown = Srdo(harness, 1);

        // Mapped a second time there is no room for a third.
        shown.MapOfferedCommand.Execute(null);
        shown.MapOfferedCommand.Execute(null);
        shown.MapOfferedCommand.Execute(null);
        Srdo(harness, 1).Pairs.Should().HaveCount(4);
        SrdoViewModel full = Srdo(harness, 1);
        harness.Document.Undo();
        harness.Document.Undo();
        full.Pairs[3].RemoveCommand.Execute(null);
        Srdo(harness, 1).Pairs.Should().HaveCount(2);

        Type(Select(harness, 0x1381, 0).ValueField, "3").Should().BeTrue();
        Srdo(harness, 1).CanChange.Should().BeFalse("half of a pair is missing");
        shown.Pairs[0].RemoveCommand.Execute(null);
        harness.Main.UndoText.Should().Contain("ParameterValue");

        Select(harness, 0x1381).RemoveCommand.Execute(null);
        Select(harness, 0x1301).RemoveCommand.Execute(null);
        shown.Pairs[0].RemoveCommand.Execute(null);
        shown.MapOfferedCommand.Execute(null);
        shown.StoreSignatureCommand.Execute(null);
        ((IPdoHost)harness.Document).StoreSignature(1);
        harness.Main.UndoText.Should().Contain("0x1301");
        shown.Offer((0x5FFF, null));
        shown.HasOffer.Should().BeFalse("there is no such object");
    }

    [Fact]
    public async Task A_mapping_without_a_free_entry_says_so()
    {
        Harness harness = await OpenAsync(changes: ("ParameterName=Number of mapped objects\n", "ParameterName=Number of mapped objects\nHighLimit=4\n"));
        Select(harness, 0x6126, 1);

        Srdo(harness, 1).OfferNote.Should().Be("No entry of the mapping is left for 0x6126:01");
        Srdo(harness, 1).HasOffer.Should().BeFalse();
    }

    // In a device type the mapping parameter loses its last two entries, and with them maybe the selection.
    [Theory]
    [InlineData((ushort)0x1381, (byte)4, "0x1381:02")]
    [InlineData((ushort)0x1381, (byte)1, "0x1381:01")]
    [InlineData((ushort)0x1381, null, "0x1381")]
    [InlineData((ushort)0x1382, (byte)2, "0x1382:02")]
    public async Task The_selection_stays_where_it_can(ushort index, byte? subIndex, string after)
    {
        Harness harness = await OpenAsync("safety-encoder.eds");
        Select(harness, index, subIndex);

        Srdo(harness, 1).Pairs[0].RemoveCommand.Execute(null);

        harness.Document.SelectedEntry!.FullAddress.Should().Be(after);
        harness.Document.Undo();
        Srdo(harness, 1).Pairs.Should().HaveCount(2);
    }

    [Fact]
    public async Task Without_a_selection_there_is_nothing_to_offer()
    {
        Harness harness = await OpenAsync("safety-encoder.eds");
        harness.Document.SelectedEntry.Should().BeNull();

        Srdo(harness, 1).Pairs[0].RemoveCommand.Execute(null);

        harness.Document.SelectedEntry.Should().BeNull();
        Srdo(harness, 1).HasOffer.Should().BeFalse();
    }

    [Fact]
    public async Task A_signature_that_cannot_be_calculated_any_more_is_left_as_it_is()
    {
        Harness harness = await OpenAsync("safety-encoder.eds");

        Type(Select(harness, 0x1301, 3).DefaultValueField, string.Empty).Should().BeTrue();

        Srdo(harness, 1).SignatureText.Should().Contain("0x1301:03");
        Srdo(harness, 1).CanStoreSignature.Should().BeFalse();
        Select(harness, 0x13FF, 1).DefaultValue.Should().Be("0x5609");
    }

    [Fact]
    public async Task What_a_file_has_can_be_changed_without_SRDOs_but_not_while_it_is_locked()
    {
        string text = (await File.ReadAllTextAsync(Harness.TestFile("sample-node.dcf"), TestContext.Current.CancellationToken)).ReplaceLineEndings("\n");
        int at = text.IndexOf("ParameterName=", text.IndexOf("[1017]", StringComparison.Ordinal), StringComparison.Ordinal);
        string path = Path.Join(_files.Directory, "mapped.dcf");
        await File.WriteAllTextAsync(path, text.Insert(at, "SRDOMapping=1\nInvertedSRAD=0x100000\n"), TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        (entry.CanEditSrdoMapping, entry.InvertedSradField.CanEdit).Should().Be((true, true));

        harness.Document.SetLocked(true);

        (entry.CanEditSrdoMapping, entry.ShowSrdoChip, entry.InvertedSradField.CanEdit).Should().Be((false, true, false));
        entry.IsSrdoMapped = false;
        entry.IsSrdoMapped.Should().BeTrue();
    }

    [Fact]
    public async Task XML_has_no_place_for_these_attributes()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(_files.Copy("convert-device.xdd"));
        ObjectEntryViewModel entry = harness.Document.Areas.SelectMany(a => a.Children).OfType<ObjectEntryViewModel>().First(e => e.DefaultValueField.CanEdit);

        (entry.CanEditSrdoMapping, entry.InvertedSradField.CanEdit, entry.ParamRefdField.CanEdit, entry.ObjectLinksField.CanEdit)
            .Should().Be((false, false, false, false));
    }

    [Theory]
    [InlineData((ushort)0x1381)]
    [InlineData((ushort)0x1301)]
    public async Task An_object_of_a_shown_SRDO_can_become_a_VAR_and_back(ushort index)
    {
        Harness harness = await OpenAsync();
        Srdo(harness, 1).CanChange.Should().BeTrue();
        ObjectEntryViewModel entry = Select(harness, index);

        entry.ObjectTypeField.BeginEdit();
        entry.ObjectTypeField.Choose("VAR");

        harness.Document.Document.ObjectDictionary.Objects[index].SubObjects.Should().BeEmpty();
        harness.Document.SelectedEntry!.FullAddress.Should().Be($"0x{index:X4}");
        harness.Main.UndoCommand.Execute(null);
        Srdo(harness, 1).Pairs.Should().HaveCount(2);
        Srdo(harness, 1).CanChange.Should().BeTrue();
    }
}

using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Editing the attributes of objects in the details panel: values, names, flags, undo and redo.</summary>
public sealed class EditingTests
{
    private static async Task<Harness> OpenAsync(string testFile, Harness? harness = null)
    {
        harness ??= new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile(testFile));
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

    [Fact]
    public async Task A_default_value_is_edited_in_place_and_stored_exactly_as_typed()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        ObjectEntryViewModel entry = Select(harness, 0x1017);

        Type(entry.DefaultValueField, "  0x1F4 ").Should().BeTrue();

        harness.Document.Document.ObjectDictionary.Objects[0x1017].DefaultValue.Should().Be("0x1F4", "trimmed, and not re-spelled as 500");
        entry.DefaultValue.Should().Be("0x1F4");
        entry.DefaultValueField.Text.Should().Be("0x1F4");
        entry.DefaultValueField.Other.Should().Be("500", "the other notation follows");
        entry.DefaultValueField.IsEditing.Should().BeFalse();
        harness.Document.History.Position.Should().Be(1);
    }

    [Fact]
    public async Task Committing_the_text_that_is_there_already_makes_no_history_entry()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        ObjectEntryViewModel entry = Select(harness, 0x1017);

        Type(entry.DefaultValueField, "0").Should().BeTrue();
        Type(entry.NameField, "Producer Heartbeat Time").Should().BeTrue();

        harness.Document.History.CanUndo.Should().BeFalse();
        harness.Document.IsModified.Should().BeFalse();
        entry.DefaultValueField.IsEditing.Should().BeFalse();
    }

    [Fact]
    public async Task Cancelling_drops_the_text()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        ObjectEntryViewModel entry = Select(harness, 0x1017);

        entry.DefaultValueField.BeginEdit();
        entry.DefaultValueField.EditText = "99";
        entry.DefaultValueField.Cancel();

        entry.DefaultValueField.IsEditing.Should().BeFalse();
        entry.DefaultValue.Should().Be("0");
        harness.Document.History.CanUndo.Should().BeFalse();
    }

    [Fact]
    public async Task Text_the_data_type_does_not_allow_keeps_the_text_box_open_with_a_message()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        ObjectEntryViewModel entry = Select(harness, 0x1017); // UNSIGNED16

        Type(entry.DefaultValueField, "70000").Should().BeFalse();

        entry.DefaultValueField.IsEditing.Should().BeTrue();
        entry.DefaultValueField.HasError.Should().BeTrue();
        entry.DefaultValueField.ErrorText.Should().Be("The value does not fit the data type. Allowed: 0 … 65535.");
        entry.DefaultValue.Should().Be("0");
        harness.Document.History.CanUndo.Should().BeFalse();

        entry.DefaultValueField.EditText = "abc";
        entry.DefaultValueField.Commit().Should().BeFalse();
        entry.DefaultValueField.ErrorText.Should().StartWith("Enter a whole number");

        harness.Localizer.SetLanguage("de");
        entry.DefaultValueField.ErrorText.Should().StartWith("Ganze Zahl eingeben", "the message follows the language");

        entry.DefaultValueField.EditText = "0x20";
        entry.DefaultValueField.Commit().Should().BeTrue();
        entry.DefaultValueField.HasError.Should().BeFalse();
        entry.DefaultValue.Should().Be("0x20");
    }

    [Fact]
    public async Task An_empty_text_removes_an_optional_value_and_undo_brings_it_back()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        ObjectEntryViewModel entry = Select(harness, 0x1017);

        Type(entry.DefaultValueField, "  ").Should().BeTrue();

        harness.Document.Document.ObjectDictionary.Objects[0x1017].DefaultValue.Should().BeNull();
        entry.DefaultValueField.HasText.Should().BeFalse();
        entry.DefaultValueField.IsVisible.Should().BeTrue("a value can be entered again");

        harness.Document.Undo();

        harness.Document.Document.ObjectDictionary.Objects[0x1017].DefaultValue.Should().Be("0");
    }

    [Fact]
    public async Task The_name_must_not_be_empty_and_stays_one_line()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        ObjectEntryViewModel entry = Select(harness, 0x1017);

        Type(entry.NameField, "  ").Should().BeFalse();
        entry.NameField.ErrorText.Should().Be("The name must not be empty.");

        entry.NameField.EditText = "Two\nlines";
        entry.NameField.Commit().Should().BeFalse();
        entry.NameField.ErrorText.Should().Be("The value must be on one line.");

        entry.NameField.EditText = "Heartbeat";
        entry.NameField.Commit().Should().BeTrue();
        entry.Name.Should().Be("Heartbeat");
        harness.Document.Document.ObjectDictionary.Objects[0x1017].ParameterName.Should().Be("Heartbeat");
    }

    [Fact]
    public async Task A_sub_object_is_edited_like_an_object()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        ObjectEntryViewModel sub = Select(harness, 0x1018, 0x01);

        Type(sub.DefaultValueField, "0x00000042").Should().BeTrue();
        Type(sub.NameField, "Vendor").Should().BeTrue();

        CanOpenSubObject model = harness.Document.Document.ObjectDictionary.Objects[0x1018].SubObjects[1];
        model.DefaultValue.Should().Be("0x00000042");
        model.ParameterName.Should().Be("Vendor");
        harness.Document.History.UndoDescription!(harness.Localizer).Should().Be("Change ParameterName of 0x1018:01");
    }

    [Fact]
    public async Task The_access_type_and_the_pdo_mapping_are_chosen()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        entry.CanEditFlags.Should().BeTrue();
        ObjectEntryViewModel.AccessChoices.Should().Equal("ro", "wo", "rw", "rwr", "rww", "const");

        entry.SelectedAccess = "const";
        entry.IsPdoMapped = true;

        CanOpenObject model = harness.Document.Document.ObjectDictionary.Objects[0x1017];
        model.AccessType.Should().Be(AccessType.Constant);
        model.PdoMapping.Should().BeTrue();
        entry.Access.Should().Be("const");
        entry.PdoMapping.Should().BeTrue();
        entry.ShowAccessChip.Should().BeFalse("the choice box replaces the chip");

        harness.Document.Undo();
        harness.Document.Undo();

        model.AccessType.Should().Be(AccessType.ReadWrite);
        model.PdoMapping.Should().BeFalse();
        entry.SelectedAccess.Should().Be("rw");
        harness.Document.IsModified.Should().BeFalse();

        entry.SelectedAccess = "rw";
        entry.SelectedAccess = null;
        harness.Document.History.CanRedo.Should().BeTrue();
        harness.Document.History.Position.Should().Be(0, "choosing what is there already, or nothing, changes nothing");
    }

    [Fact]
    public async Task An_object_with_sub_objects_has_no_access_or_value_to_edit_but_a_name()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        ObjectEntryViewModel record = Select(harness, 0x1018);

        record.CanEditFlags.Should().BeFalse();
        record.NameField.CanEdit.Should().BeTrue();
        record.DefaultValueField.CanEdit.Should().BeFalse();
        record.ShowValues.Should().BeFalse();
    }

    [Fact]
    public async Task The_configured_value_is_edited_in_a_dcf_only()
    {
        Harness dcf = await OpenAsync("sample-node.dcf");
        Harness eds = await OpenAsync("sample-device.eds");

        ObjectEntryViewModel inDcf = Select(dcf, 0x1017);
        ObjectEntryViewModel inEds = Select(eds, 0x1017);

        inDcf.ValueField.CanEdit.Should().BeTrue();
        inEds.ValueField.CanEdit.Should().BeFalse();
        inEds.ValueField.IsVisible.Should().BeFalse("an EDS has no configured value to show");

        Type(inDcf.ValueField, "$NODEID+0x200").Should().BeTrue();

        dcf.Document.Document.ObjectDictionary.Objects[0x1017].ParameterValue.Should().Be("$NODEID+0x200");
        inDcf.ValueField.Other.Should().Be("0x205 · 517", "the node-ID of sample-node.dcf is 5");
        inDcf.HasConfiguredValue.Should().BeTrue();
    }

    [Fact]
    public async Task Undo_and_redo_refresh_what_shows_the_value_and_go_to_the_entry()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        Type(entry.NameField, "Heartbeat");
        Select(harness, 0x6000);

        harness.Document.Undo();

        entry.Name.Should().Be("Producer Heartbeat Time");
        harness.Document.SelectedEntry.Should().BeSameAs(entry, "undo shows where the change was");
        harness.Document.History.CanRedo.Should().BeTrue();

        Select(harness, 0x6000);
        harness.Document.Redo();

        entry.Name.Should().Be("Heartbeat");
        harness.Document.SelectedEntry.Should().BeSameAs(entry);
    }

    [Fact]
    public async Task The_modified_flag_follows_the_history_position()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        harness.Document.IsModified.Should().BeFalse();

        Type(entry.DefaultValueField, "1");
        harness.Document.IsModified.Should().BeTrue();
        harness.Document.ShowModifiedMark.Should().BeTrue();
        harness.Document.HasUnsavedChanges.Should().BeTrue();

        harness.Document.Undo();
        harness.Document.IsModified.Should().BeFalse("undone back to what was opened");
        harness.Document.HasUnsavedChanges.Should().BeFalse();

        harness.Document.Redo();
        harness.Document.IsModified.Should().BeTrue();
    }

    [Fact]
    public async Task The_window_title_carries_the_mark_while_the_document_is_modified()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        ObjectEntryViewModel entry = Select(harness, 0x1017);

        Type(entry.DefaultValueField, "1");
        harness.Main.WindowTitle.Should().Be("● sample-device.eds – EdsDcf Studio");

        harness.Document.Undo();
        harness.Main.WindowTitle.Should().Be("sample-device.eds – EdsDcf Studio");
    }

    [Fact]
    public async Task Every_edit_undo_and_redo_validates_the_document_again()
    {
        var documents = new ScriptedDocuments();
        Harness harness = await OpenAsync("sample-device.eds", new Harness(documents: documents));
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        int validations = documents.Validations;

        Type(entry.DefaultValueField, "1");
        documents.Validations.Should().Be(validations + 1);

        harness.Document.Undo();
        documents.Validations.Should().Be(validations + 2);

        harness.Document.Redo();
        documents.Validations.Should().Be(validations + 3);

        Type(entry.DefaultValueField, "1");
        documents.Validations.Should().Be(validations + 3, "no change, no validation");
    }

    [Fact]
    public async Task The_findings_follow_the_edit()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        int before = harness.Document.Issues.Count;

        // CiA 306 allows 241 characters for a name: the model validation and the validator of the text the
        // file would hold say so, as both would after loading it.
        Type(entry.NameField, new string('x', 300));

        harness.Document.Issues.Count.Should().Be(before + 2);
        entry.HasFindings.Should().BeTrue();
        harness.Document.SelectedEntryIssues.Should().HaveCount(2).And.OnlyContain(i => i.Message.Contains("241"));
        harness.Document.Areas.Cast<ObjectAreaViewModel>().Should().Contain(a => a.HasFindings, "the area counts follow");

        harness.Document.Undo();

        harness.Document.Issues.Count.Should().Be(before);
        entry.HasFindings.Should().BeFalse();
    }

    [Fact]
    public async Task A_changed_name_shows_in_the_search_and_the_problem_list()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        harness.Document.SearchText = "Heartbeat";
        harness.Document.Rows.Should().Contain(entry);

        Type(entry.NameField, "Watchdog");

        harness.Document.Rows.Should().NotContain(entry, "the search is applied again");
        harness.Document.SearchText = "Watchdog";
        harness.Document.Rows.Should().Contain(entry);
    }

    [Fact]
    public async Task The_table_is_sorted_again_after_an_edit_and_the_filter_offers_new_access_types()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        harness.Document.IsTableView = true;
        harness.Document.SortBy(ObjectTableColumn.Name);
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        harness.Document.Filter.AccessTypes.Select(o => o.Key).Should().NotContain("wo");

        Type(entry.NameField, "AAA first");
        entry.SelectedAccess = "wo";

        harness.Document.Rows[0].Should().BeSameAs(entry);
        harness.Document.Filter.AccessTypes.Select(o => o.Key).Should().Contain("wo");
        harness.Document.SelectedRow.Should().BeSameAs(entry);
    }

    [Fact]
    public async Task Moving_the_selection_closes_an_open_text_box()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        entry.DefaultValueField.BeginEdit();

        Select(harness, 0x6000);

        entry.DefaultValueField.IsEditing.Should().BeFalse();
    }

    [Fact]
    public async Task Edit_selected_opens_the_default_value_or_else_the_name()
    {
        Harness harness = await OpenAsync("sample-device.eds");

        harness.Main.EditSelectedCommand.Execute(null);
        harness.Document.SelectedEntry.Should().BeNull();

        ObjectEntryViewModel var = Select(harness, 0x1017);
        harness.Main.EditSelectedCommand.Execute(null);
        var.DefaultValueField.IsEditing.Should().BeTrue();
        var.DefaultValueField.Cancel();

        ObjectEntryViewModel record = Select(harness, 0x1018);
        harness.Main.EditSelectedCommand.Execute(null);
        record.NameField.IsEditing.Should().BeTrue();
    }

    [Fact]
    public async Task An_opened_xdd_is_read_only_and_says_why()
    {
        Harness harness = await OpenAsync("roundtrip/crlf.xdd");
        ObjectEntryViewModel entry = harness.Document.Entries.First(e => !e.IsSubObject && e.Children.Count == 0);
        harness.Document.GoTo(entry).Should().BeTrue();

        harness.Document.IsReadOnly.Should().BeTrue();
        entry.IsReadOnly.Should().BeTrue("the details panel shows the hint");
        entry.CanEditFlags.Should().BeFalse();
        entry.NameField.CanEdit.Should().BeFalse();
        entry.DefaultValueField.CanEdit.Should().BeFalse();
        entry.NameField.BeginEdit();
        entry.NameField.IsEditing.Should().BeFalse();
        entry.SelectedAccess = "wo";
        entry.IsPdoMapped = !entry.PdoMapping;
        harness.Document.BeginEditSelected().Should().BeNull();
        harness.Document.History.CanUndo.Should().BeFalse();
        harness.Document.IsModified.Should().BeFalse();
        harness.Main.CanSave.Should().BeFalse();
    }

    [Fact]
    public async Task An_opened_xdc_is_read_only_too()
    {
        Harness harness = await OpenAsync("roundtrip/crlf.xdc");

        harness.Document.IsReadOnly.Should().BeTrue();
        harness.Document.Entries.Should().OnlyContain(e => e.IsReadOnly && !e.NameField.CanEdit);
    }

    [Fact]
    public async Task An_eds_and_a_dcf_show_no_read_only_hint()
    {
        Harness eds = await OpenAsync("sample-device.eds");
        Harness dcf = await OpenAsync("sample-node.dcf");

        eds.Document.IsReadOnly.Should().BeFalse();
        dcf.Document.IsReadOnly.Should().BeFalse();
        Select(eds, 0x1017).IsReadOnly.Should().BeFalse();
    }

    [Fact]
    public void A_new_document_is_edited_and_its_preview_follows()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        DocumentViewModel document = harness.Document;
        document.IsNew.Should().BeTrue();
        document.IsModified.Should().BeFalse();
        document.ShowSource = true;
        ObjectEntryViewModel entry = document.Entries.First(e => e.Index == 0x1000 && !e.IsSubObject);
        document.GoTo(entry);

        Type(entry.NameField, "Renamed in the editor");

        document.IsModified.Should().BeTrue();
        document.IsNew.Should().BeTrue("the document keeps its own mark");
        document.ShowModifiedMark.Should().BeFalse();
        document.Source!.Lines.Select(l => l.Text).Should().Contain("ParameterName=Renamed in the editor");

        document.Undo();

        document.Source.Lines.Select(l => l.Text).Should().NotContain("ParameterName=Renamed in the editor");
    }

    [Fact]
    public async Task The_source_of_an_opened_file_shows_what_saving_would_write_while_it_is_changed()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        harness.Document.ShowSource = true;
        ObjectEntryViewModel entry = Select(harness, 0x1017);

        Type(entry.NameField, "Heartbeat");

        harness.Document.Source!.Lines.Select(l => l.Text).Should().Contain("ParameterName=Heartbeat")
            .And.NotContain("ParameterName=Producer Heartbeat Time");
        harness.Document.Source.IsPreview.Should().BeTrue();
        harness.Document.Source.IsBehindEdits.Should().BeFalse();

        harness.Document.Undo();
        harness.Document.Source.Lines.Select(l => l.Text).Should().Contain("ParameterName=Producer Heartbeat Time");
        harness.Document.Source.IsPreview.Should().BeFalse();
    }
    [Fact]
    public async Task The_heading_of_a_sub_object_reads_as_its_address_is_copied()
    {
        Harness harness = await OpenAsync("sample-device.eds");

        ObjectEntryViewModel sub = Select(harness, 0x1018, 0x01);
        (sub.IndexText + sub.SubIndexSuffix).Should().Be("0x1018:01").And.Be(sub.FullAddress);

        ObjectEntryViewModel record = Select(harness, 0x1018);
        (record.IndexText + record.SubIndexSuffix).Should().Be("0x1018");
    }

}

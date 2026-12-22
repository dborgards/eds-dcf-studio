using EdsDcfNet.Models;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary><c>ObjFlags</c>, <c>Denotation</c> and the transfer files in the details and on several rows.</summary>
public sealed class AttributeEditingTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    private async Task<Harness> OpenAsync(string testFile = "sample-node.dcf")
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

    private static void Type(ObjectFieldViewModel field, string text)
    {
        field.BeginEdit();
        field.EditText = text;
        field.Commit().Should().BeTrue();
    }

    private static CanOpenObject Object(Harness harness, ushort index) => harness.Document.Document.ObjectDictionary.Objects[index];

    [Fact]
    public async Task A_flag_is_set_and_cleared_as_one_step_each_and_keeps_the_other_bits()
    {
        Harness harness = await OpenAsync();
        Object(harness, 0x2000).ObjFlags = 0x80000000;
        ObjectEntryViewModel entry = Select(harness, 0x2000);
        entry.CanEditObjFlags.Should().BeTrue();

        entry.RefusesWriteOnDownload = true;

        Object(harness, 0x2000).ObjFlags.Should().Be(0x80000001);
        entry.RefusesWriteOnDownload.Should().BeTrue();
        entry.RefusesReadOnScan.Should().BeFalse();
        entry.OtherObjFlagsText.Should().Be("0x80000001");

        harness.Document.Undo();
        entry.RefusesWriteOnDownload.Should().BeFalse();
        Object(harness, 0x2000).ObjFlags.Should().Be(0x80000000);
        harness.Document.CanUndo.Should().BeFalse();

        harness.Document.Redo();
        Object(harness, 0x2000).ObjFlags.Should().Be(0x80000001);
    }

    [Fact]
    public async Task The_two_bits_alone_show_no_raw_value_and_a_RECORD_has_them_too()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel record = Select(harness, 0x1018);
        record.CanEditFlags.Should().BeFalse();
        record.CanEditObjFlags.Should().BeTrue();

        record.RefusesReadOnScan = true;
        record.RefusesWriteOnDownload = true;

        Object(harness, 0x1018).ObjFlags.Should().Be(3);
        record.HasOtherObjFlags.Should().BeFalse();
    }

    [Fact]
    public async Task A_DCF_takes_a_denotation_for_an_object_and_a_sub_object_and_empty_removes_it()
    {
        Harness harness = await OpenAsync();
        ObjectEntryViewModel entry = Select(harness, 0x2000);
        entry.DenotationField.IsVisible.Should().BeTrue();
        entry.DenotationField.CanEdit.Should().BeTrue();

        Type(entry.DenotationField, "  Inlet valve  ");
        Object(harness, 0x2000).Denotation.Should().Be("Inlet valve");
        entry.DenotationField.Text.Should().Be("Inlet valve");
        entry.DenotationField.Other.Should().BeNull();

        Type(entry.DenotationField, string.Empty);
        Object(harness, 0x2000).Denotation.Should().BeNull();

        harness.Document.Undo();
        Object(harness, 0x2000).Denotation.Should().Be("Inlet valve");
        harness.Document.Undo();
        Object(harness, 0x2000).Denotation.Should().BeNullOrEmpty();
        harness.Document.Redo();
        Object(harness, 0x2000).Denotation.Should().Be("Inlet valve");

        ObjectEntryViewModel sub = Select(harness, 0x1018, 1);
        Type(sub.DenotationField, "Maker");
        Object(harness, 0x1018).SubObjects[1].Denotation.Should().Be("Maker");
    }

    [Fact]
    public async Task A_denotation_with_a_control_character_is_refused()
    {
        Harness harness = await OpenAsync();
        ObjectFieldViewModel field = Select(harness, 0x2000).DenotationField;
        field.BeginEdit();
        field.EditText = "a\u0001b";

        field.Commit().Should().BeFalse();

        field.ErrorText.Should().Be("The text must not contain control characters.");
    }

    [Fact]
    public async Task An_EDS_has_flags_but_no_denotation_and_no_transfer_files()
    {
        Harness harness = await OpenAsync("sample-device.eds");
        ObjectEntryViewModel entry = Select(harness, 0x2000);

        entry.CanEditObjFlags.Should().BeTrue();
        entry.DenotationField.IsVisible.Should().BeFalse();
        entry.UploadFileField.IsVisible.Should().BeFalse();
        entry.DownloadFileField.IsVisible.Should().BeFalse();
    }

    [Fact]
    public async Task A_DOMAIN_object_of_a_DCF_takes_the_transfer_files()
    {
        Harness harness = await OpenAsync("convert-node.dcf");
        ObjectEntryViewModel program = Select(harness, 0x1F50);
        program.UploadFileField.CanEdit.Should().BeTrue();
        program.DownloadFileField.Text.Should().Be("down.bin");
        program.ShowValues.Should().BeTrue();
        Select(harness, 0x1014).UploadFileField.IsVisible.Should().BeFalse();

        Type(Select(harness, 0x1F50).DownloadFileField, "firmware.bin");
        Object(harness, 0x1F50).DownloadFile.Should().Be("firmware.bin");
        harness.Document.Undo();
        Object(harness, 0x1F50).DownloadFile.Should().Be("down.bin");
    }

    // 0x1003 is stored with CompactSubObj.
    [Fact]
    public async Task A_compact_sub_object_has_no_flags_but_a_denotation()
    {
        Harness harness = await OpenAsync("convert-node.dcf");

        Select(harness, 0x1003).CanEditObjFlags.Should().BeTrue();
        ObjectEntryViewModel element = Select(harness, 0x1003, 1);
        element.CanEditObjFlags.Should().BeFalse();
        element.DenotationField.CanEdit.Should().BeTrue();
        element.RefusesWriteOnDownload = true;
        Object(harness, 0x1003).SubObjects[1].ObjFlags.Should().Be(0);
        Select(harness, 0x1003, 0).DenotationField.CanEdit.Should().BeFalse();
    }

    [Fact]
    public async Task An_opened_XDD_offers_the_flags_and_no_denotation()
    {
        Harness harness = await OpenAsync("roundtrip/crlf.xdd");
        ObjectEntryViewModel entry = Select(harness, 0x2000);

        entry.CanEditObjFlags.Should().BeTrue();
        entry.DenotationField.IsVisible.Should().BeFalse();
    }

    [Fact]
    public async Task Several_rows_show_a_mixed_flag_and_set_it_as_one_step()
    {
        Harness harness = await OpenAsync();
        harness.Document.IsTableView = true;
        Object(harness, 0x1017).ObjFlags = 0x80000001;
        ObjectEntryViewModel[] rows = [.. harness.Document.Rows.Where(r => r.FullAddress is "0x1017" or "0x1018" or "0x2000")];
        rows[0].Reload();
        harness.Document.SelectRows(rows);
        MultiSelectionViewModel card = harness.Document.MultiSelection;

        card.RefusesWriteOnDownload.Should().BeNull("one of three rows has the bit");
        card.RefusesReadOnScan.Should().BeFalse();
        card.HasObjFlagsAppliesText.Should().BeFalse("a RECORD has flags of its own");

        card.ToggleRefuseWriteCommand.Execute(null);

        card.RefusesWriteOnDownload.Should().BeTrue();
        rows.Select(r => r.ObjFlags).Should().Equal(0x80000001, 1, 1);

        harness.Document.Undo();

        rows.Select(r => r.ObjFlags).Should().Equal(0x80000001, 0, 0);
        harness.Document.CanUndo.Should().BeFalse("one step for all rows");
        harness.Document.SelectedRows.Should().Equal(rows[1], rows[2]);
        card.RefusesWriteOnDownload.Should().BeFalse("the rows that were changed are selected again");

        harness.Document.Redo();
        rows.Select(r => r.ObjFlags).Should().Equal(0x80000001, 1, 1);
    }

    [Fact]
    public async Task Rows_of_a_compact_object_are_left_out_and_said_so()
    {
        Harness harness = await OpenAsync("convert-node.dcf");
        harness.Document.IsTableView = true;
        harness.Document.SelectRows(harness.Document.Rows.Where(r => r.FullAddress is "0x1003" or "0x1003:01").ToArray());
        MultiSelectionViewModel card = harness.Document.MultiSelection;

        card.ObjFlagsAppliesText.Should().StartWith("ObjFlags apply to 1 of 2 selected rows.");
        card.ToggleRefuseReadCommand.Execute(null);

        Object(harness, 0x1003).ObjFlags.Should().Be(2);
        Object(harness, 0x1003).SubObjects[1].ObjFlags.Should().Be(0);
    }

    // A save writes no PDOMapping for a DOMAIN object (0x1F50).
    [Fact]
    public async Task A_DOMAIN_object_offers_no_PDO_mapping_but_shows_the_one_it_has()
    {
        Harness harness = await OpenAsync("convert-node.dcf");
        ObjectEntryViewModel program = Select(harness, 0x1F50);
        program.CanEditFlags.Should().BeTrue();
        program.CanEditPdoMapping.Should().BeFalse();
        program.ShowPdoChip.Should().BeFalse();

        program.IsPdoMapped = true;

        Object(harness, 0x1F50).PdoMapping.Should().BeFalse();
        harness.Document.CanUndo.Should().BeFalse();

        Object(harness, 0x1F50).PdoMapping = true;
        program.Reload();
        program.ShowPdoChip.Should().BeTrue();
    }

    [Fact]
    public async Task Several_rows_set_the_PDO_mapping_only_where_a_save_writes_it()
    {
        Harness harness = await OpenAsync("convert-node.dcf");
        harness.Document.IsTableView = true;
        harness.Document.SelectRows(harness.Document.Rows.Where(r => r.FullAddress is "0x1014" or "0x1F50").ToArray());
        MultiSelectionViewModel card = harness.Document.MultiSelection;

        card.HasAppliesText.Should().BeFalse("both rows have an access type");
        card.CanChangePdoMapping.Should().BeTrue();
        card.PdoAppliesText.Should().StartWith("PDO mapping applies to 1 of 2 selected rows.");

        card.TogglePdoMappingCommand.Execute(null);

        Object(harness, 0x1014).PdoMapping.Should().BeTrue();
        Object(harness, 0x1F50).PdoMapping.Should().BeFalse();
        card.PdoMapping.Should().BeTrue();
    }

    // A save writes no limits for a DOMAIN, and no access type, default or limits for a DEFSTRUCT,
    // ARRAY or RECORD without sub-objects.
    private async Task<Harness> OpenUnwrittenAsync()
    {
        string path = _files.Copy("sample-node.dcf");
        const string Values = "DataType=0x0007\nAccessType=rw\nDefaultValue=1\nLowLimit=0\nHighLimit=9\nParameterValue=3\n";
        string added = $"""
            [2100]
            ParameterName=Domain
            ObjectType=0x2
            {Values}
            [2101]
            ParameterName=Structure
            ObjectType=0x6
            {Values}
            [2102]
            ParameterName=Array
            ObjectType=0x8
            {Values}
            [2103]
            ParameterName=Record
            ObjectType=0x9
            {Values}
            """;
        string text = (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken))
            .ReplaceLineEndings("\n")
            .Replace(
                "SupportedObjects=1\n1=0x2000\n",
                "SupportedObjects=5\n1=0x2000\n2=0x2100\n3=0x2101\n4=0x2102\n5=0x2103\n",
                StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, $"{text}\n{added.ReplaceLineEndings("\n")}", TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        return harness;
    }

    [Fact]
    public async Task A_DOMAIN_object_offers_no_limits_but_shows_the_ones_it_has()
    {
        Harness harness = await OpenUnwrittenAsync();
        ObjectEntryViewModel domain = Select(harness, 0x2100);

        domain.CanEditAccess.Should().BeTrue();
        domain.DefaultValueField.CanEdit.Should().BeTrue();
        domain.ValueField.CanEdit.Should().BeTrue();
        ObjectFieldViewModel[] limitSet = [domain.LowLimitField, domain.HighLimitField];
        foreach (ObjectFieldViewModel limit in limitSet)
        {
            limit.CanEdit.Should().BeFalse();
            limit.IsVisible.Should().BeTrue();
            limit.BeginEdit();
            limit.IsEditing.Should().BeFalse();
        }

        domain.LowLimitField.Text.Should().Be("0");
        domain.HighLimitField.Text.Should().Be("9");
    }

    [Theory]
    [InlineData(0x2101)]
    [InlineData(0x2102)]
    [InlineData(0x2103)]
    public async Task Without_sub_objects_a_structure_offers_the_configured_value_only(int index)
    {
        Harness harness = await OpenUnwrittenAsync();
        ObjectEntryViewModel entry = Select(harness, (ushort)index);

        entry.CanEditFlags.Should().BeTrue();
        entry.CanEditAccess.Should().BeFalse();
        entry.CanEditPdoMapping.Should().BeFalse();
        entry.ShowAccessChip.Should().BeTrue();
        entry.Access.Should().Be("rw");
        entry.NameField.CanEdit.Should().BeTrue();
        entry.ValueField.CanEdit.Should().BeTrue();
        ObjectFieldViewModel[] fieldSet = [entry.DefaultValueField, entry.LowLimitField, entry.HighLimitField];
        foreach (ObjectFieldViewModel field in fieldSet)
        {
            field.CanEdit.Should().BeFalse();
            field.IsVisible.Should().BeTrue();
        }

        entry.DefaultValueField.Text.Should().Be("1");

        entry.SelectedAccess = "const";

        entry.Access.Should().Be("rw");
        harness.Document.CanUndo.Should().BeFalse();
    }

    [Fact]
    public async Task Several_rows_set_the_access_type_only_where_a_save_writes_it()
    {
        Harness harness = await OpenUnwrittenAsync();
        harness.Document.IsTableView = true;
        harness.Document.SelectRows(harness.Document.Rows.Where(r => r.FullAddress is "0x2100" or "0x2101").ToArray());
        MultiSelectionViewModel card = harness.Document.MultiSelection;

        card.HasAppliesText.Should().BeFalse("neither row has sub-objects");
        card.CanChange.Should().BeTrue();
        card.SelectedAccess.Should().Be("rw");
        card.AccessAppliesText.Should().StartWith("The access type applies to 1 of 2 selected rows.");

        card.SelectedAccess = "const";

        Object(harness, 0x2100).AccessType.Should().Be(AccessType.Constant);
        Object(harness, 0x2101).AccessType.Should().Be(AccessType.ReadWrite);
        card.SelectedAccess.Should().Be("const");

        harness.Document.SelectRows(harness.Document.Rows.Where(r => r.FullAddress is "0x2101" or "0x2102").ToArray());

        card.CanChange.Should().BeFalse();
        card.SelectedAccess.Should().BeNull();
    }

    [Fact]
    public async Task A_finding_about_ObjFlags_goes_when_the_value_is_written_anew_and_comes_back_on_undo()
    {
        string path = _files.Copy("sample-device.eds");
        string text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        int section = text.IndexOf("[2000]", StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, text.Insert(text.IndexOf("ParameterName", section, StringComparison.Ordinal), "ObjFlags=abc\n"), TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        int before = harness.Document.Issues.Count;
        before.Should().BeGreaterThan(0);

        Select(harness, 0x2000).RefusesReadOnScan = true;

        harness.Document.Issues.Count.Should().BeLessThan(before);
        harness.Document.Undo();
        harness.Document.Issues.Should().HaveCount(before);
    }
}

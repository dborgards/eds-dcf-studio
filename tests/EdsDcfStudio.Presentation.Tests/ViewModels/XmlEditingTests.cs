using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Editing opened XDD and XDC files through the view models, up to the file read again.</summary>
public sealed class XmlEditingTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<(Harness Harness, string Path)> OpenAsync(string testFile, Func<string, string>? change = null)
    {
        string path = _files.Copy(testFile);
        if (change is not null)
        {
            await File.WriteAllTextAsync(path, change(await File.ReadAllTextAsync(path, Token)), Token);
        }

        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        return (harness, path);
    }

    private static ObjectEntryViewModel Select(Harness harness, ushort index, byte? subIndex = null)
    {
        harness.Document.GoTo(index, subIndex).Should().BeTrue();
        return harness.Document.SelectedEntry!;
    }

    private static void Type(EditableFieldViewModel field, string text)
    {
        field.BeginEdit();
        field.IsEditing.Should().BeTrue();
        field.EditText = text;
        field.Commit().Should().BeTrue();
    }

    private static async Task<DeviceDocument> ReopenAsync(string path)
        => await new DeviceDocumentService().OpenAsync(path, Token);

    [Fact]
    public async Task Edits_of_an_XDC_are_saved_and_read_again()
    {
        (Harness harness, string path) = await OpenAsync("roundtrip/crlf.xdc");
        ObjectEntryViewModel entry = Select(harness, 0x1017);
        Type(entry.NameField, "Heartbeat");
        Type(entry.ValueField, "700");
        Type(entry.DenotationField, "Beat");
        entry.RefusesReadOnScan = true;
        entry.SelectedAccess = "ro";
        Type(harness.Document.ProductNameField, "Another product");
        Type(harness.Document.NodeNameField, "Node nine");

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Document.HasUnsavedChanges.Should().BeFalse();
        DeviceDocument read = await ReopenAsync(path);
        CanOpenObject saved = read.ObjectDictionary.Objects[0x1017];
        (saved.ParameterName, saved.ParameterValue, saved.Denotation, saved.ObjFlags, saved.AccessType)
            .Should().Be(("Heartbeat", "700", "Beat", 2u, AccessType.ReadOnly));
        read.DeviceInfo.ProductName.Should().Be("Another product");
        read.Commissioning!.NodeName.Should().Be("Node nine");
    }

    [Fact]
    public async Task The_access_types_offered_are_those_XML_can_write()
    {
        (Harness xml, _) = await OpenAsync("roundtrip/lf.xdd");
        (Harness ini, _) = await OpenAsync("sample-device.eds");

        Select(xml, 0x1017).OfferedAccessChoices.Should().Equal("ro", "wo", "rw", "const");
        Select(ini, 0x1017).OfferedAccessChoices.Should().Equal("ro", "wo", "rw", "rwr", "rww", "const");
        xml.Document.SelectRows(xml.Document.Rows.Take(2));
        xml.Document.MultiSelection.AccessChoices.Should().Equal("ro", "wo", "rw", "const");
    }

    [Fact]
    public async Task An_entry_with_rww_in_an_XDD_keeps_its_access_type()
    {
        (Harness harness, _) = await OpenAsync(
            "roundtrip/lf.xdd",
            t => t.Replace("accessType=\"rw\" defaultValue=\"0\" PDOmapping=\"no\"", "accessType=\"rww\" defaultValue=\"0\" PDOmapping=\"no\"", StringComparison.Ordinal));
        ObjectEntryViewModel entry = Select(harness, 0x1017);

        entry.CanEditAccess.Should().BeFalse();
        entry.ShowAccessChip.Should().BeTrue();
        entry.CanEditPdoMapping.Should().BeTrue();
        entry.ShowFlagEditors.Should().BeTrue("the PDO mapping is offered without the access type");
    }

    [Fact]
    public async Task Undoing_a_change_of_the_PDO_mapping_keeps_the_direction_the_file_had()
    {
        (Harness harness, string path) = await OpenAsync(
            "roundtrip/lf.xdd",
            t => t.Replace("accessType=\"rw\" defaultValue=\"0\" PDOmapping=\"no\"", "accessType=\"rw\" defaultValue=\"0\" PDOmapping=\"TPDO\"", StringComparison.Ordinal));
        byte[] before = await File.ReadAllBytesAsync(path, Token);
        ObjectEntryViewModel entry = Select(harness, 0x1017);

        entry.IsPdoMapped = false;
        harness.Main.UndoCommand.Execute(null);

        harness.Document.Document.ObjectDictionary.Objects[0x1017].PdoMappingMode.Should().Be(PdoMappingMode.Tpdo);
        harness.Document.IsModified.Should().BeFalse();
        Type(entry.NameField, "Renamed");
        await harness.Main.SaveCommand.ExecuteAsync(null);
        (await File.ReadAllTextAsync(path, Token)).Should().Contain("PDOmapping=\"TPDO\"");
        File.ReadAllBytes(path + ".bak").Should().Equal(before);
    }

    [Fact]
    public async Task A_change_the_file_cannot_keep_is_said_and_not_written()
    {
        (Harness harness, string path) = await OpenAsync("convert-device.xdd");
        byte[] before = await File.ReadAllBytesAsync(path, Token);
        ObjectEntryViewModel entry = Select(harness, 0x2000);

        // The default value comes from the ApplicationProcess; the file has nothing to take out.
        Type(entry.DefaultValueField, string.Empty);

        harness.Document.HasSaveNotice.Should().BeTrue();
        await harness.Main.SaveCommand.ExecuteAsync(null);
        (await File.ReadAllBytesAsync(path, Token)).Should().Equal(before);
        harness.Document.IsModified.Should().BeTrue();
    }

    [Fact]
    public async Task The_source_pane_previews_the_text_a_save_would_write()
    {
        (Harness harness, string path) = await OpenAsync("roundtrip/lf.xdd");
        harness.Document.ShowSource = true;

        Type(Select(harness, 0x1017).NameField, "Previewed");

        harness.Document.Source!.Lines.Should().Contain(l => l.Text.Contains("name=\"Previewed\"", StringComparison.Ordinal));
        (await File.ReadAllTextAsync(path, Token)).Should().NotContain("Previewed");
    }

    [Fact]
    public async Task A_difference_is_taken_over_into_an_opened_XDD_and_saved()
    {
        (Harness harness, string path) = await OpenAsync("roundtrip/lf.xdd");
        string newer = Path.Join(_files.Directory, "newer.xdd");
        await File.WriteAllTextAsync(newer, (await File.ReadAllTextAsync(path, Token)).Replace("defaultValue=\"0\" PDOmapping=\"no\"", "defaultValue=\"9\" PDOmapping=\"no\"", StringComparison.Ordinal), Token);
        await harness.Main.OpenFileAsync(newer);
        harness.Main.SwitchViewCommand.Execute(ShellView.Compare);
        CompareViewModel compare = harness.Main.Compare;
        await compare.Running;
        compare.SelectedRow = compare.Rows.Single(r => r.Address == "0x1017");

        await compare.TakeToLeftCommand.ExecuteAsync(null);

        DocumentViewModel left = harness.Main.Documents.Single(d => d.Title == "lf.xdd");
        left.Document.ObjectDictionary.Objects[0x1017].DefaultValue.Should().Be("9");
        harness.Main.ActiveDocument = left;
        await harness.Main.SaveCommand.ExecuteAsync(null);
        (await ReopenAsync(path)).ObjectDictionary.Objects[0x1017].DefaultValue.Should().Be("9");
    }
}

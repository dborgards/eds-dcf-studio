using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Editing <c>[DeviceInfo]</c> in the device card and the device details of the overview.</summary>
public sealed class DeviceInfoEditingTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    private async Task<(Harness Harness, string Path)> OpenCopyAsync(string testFile = "sample-device.eds", string? saveTo = null, IDeviceDocumentService? documents = null)
    {
        string path = _files.Copy(testFile);
        var harness = new Harness(saveTo: saveTo, documents: documents ?? new DeviceDocumentService(new FrozenTime()));
        await harness.Main.OpenFileAsync(path);
        return (harness, path);
    }

    private static IReadOnlyList<FileRowViewModel> Rows(Harness harness)
        => harness.Document.Sections.Single(s => s.Id == "Device").Rows;

    // The editor of a text or number, wherever the overview shows it.
    private static DeviceFieldViewModel Field(Harness harness, string keyword)
        => keyword switch
        {
            "ProductName" => harness.Document.ProductNameField,
            "VendorName" => harness.Document.VendorNameField,
            "RevisionNumber" => harness.Document.RevisionNumberField,
            "OrderCode" => harness.Document.OrderCodeField,
            _ => Rows(harness).Select(r => r.Field).OfType<DeviceFieldViewModel>().Single(f => f.Keyword == keyword),
        };

    private static ToggleViewModel Toggle(Harness harness, string keyword)
        => Rows(harness).SelectMany(r => r.Toggle is { } t ? [t] : r.Toggles.Cast<ToggleViewModel>()).Single(t => t.Keyword == keyword);

    private static DeviceFieldViewModel Type(Harness harness, string keyword, string text)
    {
        DeviceFieldViewModel field = Field(harness, keyword);
        field.BeginEdit();
        field.IsEditing.Should().BeTrue();
        field.EditText = text;
        return field;
    }

    private static Task<string[]> LinesAsync(string path) => File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Every_entry_of_the_overview_is_editable()
    {
        (Harness harness, _) = await OpenCopyAsync();

        // The holder of the vendor number comes from CiA's list, not from the file.
        string holder = harness.Localizer["Device_VendorHolder"];
        Rows(harness).Where(r => r.Label != holder).Should().OnlyContain(r => r.IsEditable && !r.ShowText && !r.ShowChips);
        Rows(harness).Single(r => r.Label == holder).IsEditable.Should().BeFalse();
        Rows(harness).SelectMany(r => r.Toggles).Select(t => t.Label).Should().Equal(
            "10 kbit/s", "20 kbit/s", "50 kbit/s", "125 kbit/s", "250 kbit/s", "500 kbit/s", "800 kbit/s", "1000 kbit/s");
        new[] { "ProductName", "VendorName", "RevisionNumber", "OrderCode" }.Should().OnlyContain(k => Field(harness, k).CanEdit);
    }

    [Theory]
    [InlineData("roundtrip/lf.xdd")]
    [InlineData("roundtrip/crlf.xdc")]
    public async Task The_order_code_and_the_revision_number_of_an_xml_file_are_saved(string file)
    {
        (Harness harness, string path) = await OpenCopyAsync(file);
        string before = harness.Document.OrderCodeField.Text!;
        Type(harness, "OrderCode", "OC-2").Commit().Should().BeTrue();
        Type(harness, "RevisionNumber", "0x7").Commit().Should().BeTrue();

        harness.Document.Undo();
        harness.Document.Undo();
        harness.Document.OrderCodeField.Text.Should().Be(before);
        harness.Document.IsModified.Should().BeFalse();
        harness.Document.Redo();
        harness.Document.Redo();
        await harness.Main.SaveCommand.ExecuteAsync(null);

        string text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        text.Should().Contain("<co:orderNumber>OC-2</co:orderNumber>").And.Contain("<co:version versionType=\"FW\">7</co:version>");
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task A_firmware_version_that_is_a_text_leaves_no_revision_number_to_edit()
    {
        string path = _files.Copy("roundtrip/lf.xdd");
        string text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(path, text.Replace("\"FW\">65538<", "\"FW\">V1.04<", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);

        harness.Document.OrderCodeField.CanEdit.Should().BeTrue();
        DeviceFieldViewModel field = harness.Document.RevisionNumberField;
        field.CanEdit.Should().BeFalse();
        field.BeginEdit();
        field.IsEditing.Should().BeFalse();
    }

    [Theory]
    [InlineData("ProductName", "New product", "ProductName=New product")]
    [InlineData("VendorName", "New vendor", "VendorName=New vendor")]
    [InlineData("OrderCode", "", "OrderCode=")]
    [InlineData("RevisionNumber", "0x0002000a", "RevisionNumber=0x2000A")]
    [InlineData("VendorNumber", "427", "VendorNumber=0x1AB")]
    [InlineData("ProductNumber", "0xFFFFFFFF", "ProductNumber=0xFFFFFFFF")]
    [InlineData("Granularity", "64", "Granularity=64")]
    [InlineData("Granularity", "0", "Granularity=0")]
    [InlineData("DynamicChannelsSupported", "255", "DynamicChannelsSupported=255")]
    [InlineData("NrOfRXPDO", "65535", "NrOfRXPDO=65535")]
    [InlineData("NrOfTXPDO", "4", "NrOfTXPDO=4")]
    public async Task Each_text_and_number_is_written_under_its_key(string keyword, string text, string line)
    {
        (Harness harness, string path) = await OpenCopyAsync();
        Type(harness, keyword, text).Commit().Should().BeTrue();

        await harness.Main.SaveCommand.ExecuteAsync(null);

        (await LinesAsync(path)).Should().Contain(line);
    }

    [Theory]
    [InlineData("BaudRate_10", "BaudRate_10=1")]
    [InlineData("BaudRate_20", "BaudRate_20=1")]
    [InlineData("BaudRate_50", "BaudRate_50=1")]
    [InlineData("BaudRate_125", "BaudRate_125=0")]
    [InlineData("BaudRate_250", "BaudRate_250=0")]
    [InlineData("BaudRate_500", "BaudRate_500=0")]
    [InlineData("BaudRate_800", "BaudRate_800=1")]
    [InlineData("BaudRate_1000", "BaudRate_1000=0")]
    [InlineData("SimpleBootUpMaster", "SimpleBootUpMaster=1")]
    [InlineData("SimpleBootUpSlave", "SimpleBootUpSlave=0")]
    [InlineData("GroupMessaging", "GroupMessaging=1")]
    [InlineData("LSS_Supported", "LSS_Supported=1")]
    public async Task Each_switch_is_written_under_its_key(string keyword, string line)
    {
        (Harness harness, string path) = await OpenCopyAsync();
        ToggleViewModel toggle = Toggle(harness, keyword);

        toggle.IsChecked = !toggle.IsChecked;
        await harness.Main.SaveCommand.ExecuteAsync(null);

        (await LinesAsync(path)).Should().Contain(line);
    }

    [Theory]
    [InlineData("ProductName", "Changed", "Changed")]
    [InlineData("RevisionNumber", "7", "0x00000007")]
    [InlineData("NrOfRXPDO", "12", "12")]
    public async Task A_typed_change_can_be_undone_and_redone(string keyword, string text, string shown)
    {
        (Harness harness, _) = await OpenCopyAsync();
        IReadOnlyList<FileSectionViewModel> sections = harness.Document.Sections;
        DeviceFieldViewModel field = Field(harness, keyword);
        string before = field.Text!;

        Type(harness, keyword, text).Commit().Should().BeTrue();

        field.Text.Should().Be(shown);
        harness.Main.UndoText.Should().Be($"Undo: Change {keyword} of [DeviceInfo]");
        harness.Document.Undo();
        field.Text.Should().Be(before);
        harness.Document.IsModified.Should().BeFalse();
        harness.Document.Redo();
        field.Text.Should().Be(shown);
        harness.Document.Sections.Should().BeSameAs(sections);
    }

    [Theory]
    [InlineData("BaudRate_800")]
    [InlineData("LSS_Supported")]
    public async Task A_switch_can_be_undone_and_redone(string keyword)
    {
        (Harness harness, _) = await OpenCopyAsync();
        IReadOnlyList<FileSectionViewModel> sections = harness.Document.Sections;
        ToggleViewModel toggle = Toggle(harness, keyword);

        toggle.IsChecked = true;

        harness.Document.IsModified.Should().BeTrue();
        harness.Main.UndoText.Should().Be($"Undo: Change {keyword} of [DeviceInfo]");
        harness.Document.Undo();
        toggle.IsChecked.Should().BeFalse();
        harness.Document.IsModified.Should().BeFalse();
        harness.Document.Redo();
        toggle.IsChecked.Should().BeTrue();
        harness.Document.Sections.Should().BeSameAs(sections);
    }

    [Theory]
    [InlineData("VendorNumber", "1")]
    [InlineData("VendorNumber", "0x1")]
    [InlineData("RevisionNumber", "65538")]
    [InlineData("Granularity", " 8 ")]
    [InlineData("ProductName", "Sample Valve Controller")]
    public async Task The_value_the_model_has_already_is_no_change(string keyword, string text)
    {
        (Harness harness, _) = await OpenCopyAsync();

        Type(harness, keyword, text).Commit().Should().BeTrue();

        harness.Document.CanUndo.Should().BeFalse();
    }

    [Theory]
    [InlineData("VendorNumber", "0 … 4294967295", "4294967296", "0x100000000", "x", "", "$NODEID+1", "-1", "010")]
    [InlineData("ProductNumber", "0 … 4294967295", "4294967296", "1.5", "0x", "", "$NODEID")]
    [InlineData("RevisionNumber", "0 … 4294967295", "99999999999", "one", "", "$NODEID")]
    [InlineData("Granularity", "0 … 64", "65", "0x8", "eight", "", "$NODEID", "08")]
    [InlineData("DynamicChannelsSupported", "0 … 255", "256", "x", "", "$NODEID")]
    [InlineData("NrOfRXPDO", "0 … 65535", "65536", "x", "", "$NODEID")]
    [InlineData("NrOfTXPDO", "0 … 65535", "65536", "x", "", "$NODEID")]
    public async Task A_number_that_is_not_allowed_is_refused_with_the_range(string keyword, string range, params string[] refused)
    {
        (Harness harness, _) = await OpenCopyAsync();
        DeviceFieldViewModel field = Field(harness, keyword);

        foreach (string text in refused)
        {
            Type(harness, keyword, text);
            field.Commit().Should().BeFalse($"'{text}' is not allowed");
            field.ErrorText.Should().StartWith($"Enter a whole number in the range {range}");
            field.Cancel();
        }

        harness.Document.CanUndo.Should().BeFalse();
    }

    [Fact]
    public async Task An_open_message_follows_the_language()
    {
        (Harness harness, _) = await OpenCopyAsync();
        DeviceFieldViewModel field = Type(harness, "Granularity", "65");
        field.Commit().Should().BeFalse();

        harness.Localizer.SetLanguage("de");

        field.ErrorText.Should().Be("Gib eine ganze Zahl im Bereich 0 … 64 ein, ohne führende Nullen.");
        Field(harness, "Granularity").Should().BeSameAs(field);
    }

    [Fact]
    public async Task Save_applies_the_typed_text()
    {
        (Harness harness, string path) = await OpenCopyAsync();
        Type(harness, "OrderCode", "Typed, not applied");
        harness.Main.CanSave.Should().BeTrue();

        await harness.Main.SaveCommand.ExecuteAsync(null);

        (await LinesAsync(path)).Should().Contain("OrderCode=Typed, not applied");
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task Closing_applies_typed_text_and_asks()
    {
        (Harness harness, _) = await OpenCopyAsync();
        Type(harness, "VendorName", "Somebody else");
        harness.Confirmation.Answer = false;

        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Confirmation.Asked.Should().Equal("sample-device.eds");
        harness.Document.Document.DeviceInfo.VendorName.Should().Be("Somebody else");
    }

    [Fact]
    public async Task Invalid_text_stops_a_save()
    {
        (Harness harness, string path) = await OpenCopyAsync();
        byte[] before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        DeviceFieldViewModel field = Type(harness, "RevisionNumber", "x");
        harness.Document.IsTableView = true;

        await harness.Main.SaveCommand.ExecuteAsync(null);

        field.HasError.Should().BeTrue();
        harness.Document.ShowOverview.Should().BeTrue("the message is in the overview, which must be in sight");
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
    }

    [Fact]
    public async Task There_is_one_text_box_across_the_cards_and_the_object_details()
    {
        (Harness harness, _) = await OpenCopyAsync();
        DeviceFieldViewModel name = Type(harness, "ProductName", "From the device card");
        var description = (FileFieldViewModel)harness.Document.Sections.Single(s => s.Id == "File").Rows.Single(r => r.Label == "Description").Field!;

        description.BeginEdit();

        description.IsEditing.Should().BeTrue();
        name.IsEditing.Should().BeFalse();
        harness.Document.Document.DeviceInfo.ProductName.Should().Be("From the device card");

        DeviceFieldViewModel number = Type(harness, "NrOfRXPDO", "3");
        description.IsEditing.Should().BeFalse();
        harness.Document.GoTo(0x1017, null);
        ObjectFieldViewModel value = harness.Document.SelectedEntry!.DefaultValueField;

        value.BeginEdit();

        value.IsEditing.Should().BeTrue();
        number.IsEditing.Should().BeFalse();
        harness.Document.Document.DeviceInfo.NrOfRxPdo.Should().Be(3);

        value.EditText = "not a number";
        name.BeginEdit();
        name.IsEditing.Should().BeFalse("the invalid text keeps the turn");

        value.Cancel();
        number = Type(harness, "NrOfRXPDO", "x");
        value.BeginEdit();
        value.IsEditing.Should().BeFalse();
        number.IsEditing.Should().BeTrue();
        harness.Document.CancelEditing();
        harness.Document.IsEditingValue.Should().BeFalse();
    }

    [Fact]
    public async Task A_box_of_the_device_card_stays_open_through_a_save_and_the_cards_stay()
    {
        var gate = new TaskCompletionSource();
        var documents = new ScriptedDocuments { BeforeSave = (_, _) => gate.Task };
        (Harness harness, _) = await OpenCopyAsync(documents: documents);
        Toggle(harness, "GroupMessaging").IsChecked = true;

        Task saving = harness.Main.SaveCommand.ExecuteAsync(null);
        IReadOnlyList<FileSectionViewModel> sections = harness.Document.Sections;
        DeviceFieldViewModel field = Type(harness, "OrderCode", "still typing");
        gate.SetResult();
        await saving;

        field.IsEditing.Should().BeTrue();
        field.EditText.Should().Be("still typing");
        harness.Document.Sections.Should().BeSameAs(sections);
        harness.Document.OrderCodeField.Should().BeSameAs(field);
    }

    [Fact]
    public async Task A_new_document_saved_as_it_is_edited_keeps_the_entries()
    {
        string target = Path.Join(_files.Directory, "created.eds");
        var harness = new Harness(saveTo: target);
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        Toggle(harness, "BaudRate_800").IsChecked = true;
        Type(harness, "VendorNumber", "0x1234");

        await harness.Main.SaveCommand.ExecuteAsync(null);

        (await LinesAsync(target)).Should().Contain(["BaudRate_800=1", "VendorNumber=0x1234"]);
    }

    private static FileRowViewModel Holder(Harness harness)
    {
        IReadOnlyList<FileRowViewModel> rows = Rows(harness);
        int number = rows.ToList().FindIndex(r => r.Label == harness.Localizer["Device_VendorNumber"]);
        FileRowViewModel holder = rows[number + 1];
        holder.Label.Should().Be(harness.Localizer["Device_VendorHolder"]);
        return holder;
    }

    [Fact]
    public async Task The_holder_of_the_vendor_number_stands_below_it_and_says_when_the_file_names_another()
    {
        (Harness harness, _) = await OpenCopyAsync();

        FileRowViewModel holder = Holder(harness);

        holder.IsVisible.Should().BeTrue();
        holder.Value.Should().Be(harness.Localizer.Format("Device_VendorHolderDiffers", "CiA, Headquarters"), "the file says 'Example Vendor'");
    }

    [Fact]
    public async Task The_holder_follows_an_edit_of_the_number_and_of_the_name_without_a_new_card()
    {
        (Harness harness, _) = await OpenCopyAsync();
        FileRowViewModel holder = Holder(harness);

        Type(harness, "VendorNumber", "0x2").Commit();

        Holder(harness).Should().BeSameAs(holder, "an edit does not rebuild the card");
        holder.Value.Should().Be(harness.Localizer.Format("Device_VendorHolderDiffers", "Beckhoff Automation GmbH"));

        Type(harness, "VendorName", "Beckhoff").Commit();

        holder.Value.Should().Be("Beckhoff Automation GmbH");

        Type(harness, "VendorNumber", "0xFFFFFFFF").Commit();

        holder.IsVisible.Should().BeFalse("the list does not know the number");

        harness.Document.Undo();

        holder.IsVisible.Should().BeTrue();
        holder.Value.Should().Be("Beckhoff Automation GmbH");
    }

    [Fact]
    public async Task The_note_about_another_name_follows_the_language()
    {
        (Harness harness, _) = await OpenCopyAsync();
        FileRowViewModel holder = Holder(harness);

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");

        holder.Value.Should().StartWith("CiA, Headquarters").And.Contain("Herstellernamen");
    }
}

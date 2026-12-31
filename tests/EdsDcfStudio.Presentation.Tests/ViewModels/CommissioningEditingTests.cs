using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Editing <c>[DeviceComissioning]</c> of a DCF in the device card and the commissioning card.</summary>
public sealed class CommissioningEditingTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    private async Task<(Harness Harness, string Path)> OpenCopyAsync(string testFile = "sample-node.dcf")
    {
        string path = _files.Copy(testFile);
        var harness = new Harness(documents: new DeviceDocumentService(new FrozenTime()));
        await harness.Main.OpenFileAsync(path);
        return (harness, path);
    }

    // A DCF of the CiA 401 template for node 5, whose COB-IDs are $NODEID expressions.
    private static Harness Created()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.SelectedTemplate = harness.Main.NewDevice.Templates.First(t => t.Specification == "CiA 401");
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.ProductName = "I/O block";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        harness.Main.CreateDcfCommand.Execute(null);
        DcfFormViewModel form = harness.Main.DcfForm!;
        form.NodeIdText = "5";
        form.CreateCommand.Execute(null);
        return harness;
    }

    private static IReadOnlyList<FileRowViewModel> Rows(Harness harness)
        => harness.Document.Sections.Single(s => s.Id == "Commissioning").Rows;

    private static CommissioningFieldViewModel Field(Harness harness, string keyword)
        => keyword switch
        {
            "NodeID" => harness.Document.NodeIdField,
            "NodeName" => harness.Document.NodeNameField,
            _ => Rows(harness).Select(r => r.Field).OfType<CommissioningFieldViewModel>().Single(f => f.Keyword == keyword),
        };

    private static ToggleViewModel Manager(Harness harness) => Rows(harness).Select(r => r.Toggle).OfType<ToggleViewModel>().Single();

    private static CommissioningFieldViewModel Type(Harness harness, string keyword, string text)
    {
        CommissioningFieldViewModel field = Field(harness, keyword);
        field.BeginEdit();
        field.IsEditing.Should().BeTrue();
        field.EditText = text;
        return field;
    }

    private static void ChooseRate(Harness harness, string rate)
    {
        harness.Document.BitRateField.BeginEdit();
        harness.Document.BitRateField.Choose(rate);
    }

    private static ObjectEntryViewModel Entry(Harness harness, ushort index, byte? subIndex)
        => harness.Document.Entries.Single(e => e.Index == index && e.SubIndex == subIndex);

    [Theory]
    [InlineData("NodeID", "0x09", "NodeID=9")]
    [InlineData("NodeName", " Pump 9 ", "NodeName=Pump 9")]
    [InlineData("NetworkName", "Line 2", "NetworkName=Line 2")]
    [InlineData("NetNumber", "0x10", "NetNumber=16")]
    [InlineData("LSS_SerialNumber", "0x1234", "LSS_SerialNumber=4660")]
    public async Task Each_entry_is_written_under_its_key_and_can_be_undone(string keyword, string text, string line)
    {
        (Harness harness, string path) = await OpenCopyAsync();
        CommissioningFieldViewModel field = Field(harness, keyword);
        string? before = field.Text;

        Type(harness, keyword, text).Commit().Should().BeTrue();

        harness.Document.IsModified.Should().BeTrue();
        harness.Document.History.UndoDescription!(harness.Localizer).Should().Be($"Change {keyword} of [DeviceComissioning]");
        harness.Document.Undo();
        field.Text.Should().Be(before);
        harness.Document.IsModified.Should().BeFalse();
        harness.Document.Redo();
        await harness.Main.SaveCommand.ExecuteAsync(null);
        (await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken)).Should().Contain(line);
    }

    [Fact]
    public async Task The_bit_rate_offers_the_supported_rates_and_changes_in_one_step()
    {
        (Harness harness, _) = await OpenCopyAsync();
        ChoiceFieldViewModel field = harness.Document.BitRateField;

        field.Text.Should().Be("250 kbit/s");
        field.Choices.Should().Equal("125 kbit/s", "250 kbit/s", "500 kbit/s", "1000 kbit/s");

        ChooseRate(harness, "500 kbit/s");

        harness.Document.Document.Commissioning!.Baudrate.Should().Be(500);
        field.Text.Should().Be("500 kbit/s");
        harness.Document.History.Position.Should().Be(1);
        harness.Document.Undo();
        field.Text.Should().Be("250 kbit/s");
    }

    [Fact]
    public async Task A_missing_bit_rate_is_shown_as_none_and_250_can_be_chosen_and_undone()
    {
        string path = _files.Copy("sample-node.dcf");
        string text = (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Replace("Baudrate=250", "Baudrate=", StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        ChoiceFieldViewModel field = harness.Document.BitRateField;

        field.Text.Should().BeNullOrEmpty();
        field.Choices.Should().Equal("125 kbit/s", "250 kbit/s", "500 kbit/s", "1000 kbit/s");
        field.BeginEdit();
        field.Commit().Should().BeTrue();
        harness.Document.IsModified.Should().BeFalse("opening the list changes nothing");

        ChooseRate(harness, "250 kbit/s");
        field.Text.Should().Be("250 kbit/s");
        harness.Document.IsModified.Should().BeTrue();

        harness.Document.Undo();
        field.Text.Should().BeNullOrEmpty();
        harness.Document.IsModified.Should().BeFalse();

        harness.Document.Redo();
        await harness.Main.SaveCommand.ExecuteAsync(null);
        (await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken)).Should().Contain("Baudrate=250");
    }

    [Fact]
    public async Task A_rate_the_device_does_not_support_stays_offered_while_it_is_the_rate()
    {
        string path = _files.Copy("sample-node.dcf");
        await File.WriteAllTextAsync(
            path,
            (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Replace("Baudrate=250", "Baudrate=33", StringComparison.Ordinal),
            TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        ChoiceFieldViewModel field = harness.Document.BitRateField;

        field.Choices.Should().Equal("33 kbit/s", "125 kbit/s", "250 kbit/s", "500 kbit/s", "1000 kbit/s");
        field.BeginEdit();
        field.Commit().Should().BeTrue();

        harness.Document.IsModified.Should().BeFalse("opening the list changes nothing");
    }

    [Theory]
    [InlineData("NodeID", "128", "Enter a node-ID from 1 to 127.")]
    [InlineData("NodeID", "", "Enter a node-ID from 1 to 127.")]
    [InlineData("NetNumber", "x", "Enter a whole number from 0 to 4294967295.")]
    public async Task What_the_form_refuses_is_refused(string keyword, string text, string message)
    {
        (Harness harness, _) = await OpenCopyAsync();
        CommissioningFieldViewModel field = Type(harness, keyword, text);

        field.Commit().Should().BeFalse();

        field.ErrorText.Should().Be(message);
        harness.Document.IsModified.Should().BeFalse();
    }

    [Theory]
    [InlineData("NodeID", "0x05")]
    [InlineData("NetNumber", "0x1")]
    [InlineData("LSS_SerialNumber", "")]
    public async Task The_same_value_in_another_spelling_is_no_change(string keyword, string text)
    {
        (Harness harness, _) = await OpenCopyAsync();

        Type(harness, keyword, text).Commit().Should().BeTrue();

        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task The_manager_switch_changes_the_document()
    {
        (Harness harness, string path) = await OpenCopyAsync();

        Manager(harness).IsChecked = true;

        harness.Document.Document.Commissioning!.CANopenManager.Should().BeTrue();
        await harness.Main.SaveCommand.ExecuteAsync(null);
        (await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken)).Should().Contain("CANopenManager=1");
    }

    [Fact]
    public async Task References_are_shown_when_the_file_has_them()
    {
        (Harness harness, _) = await OpenCopyAsync();
        Rows(harness).Select(r => r.Label).Should().Equal("Network name", "Network number", "CANopenManager", "LSS_SerialNumber");

        string path = Path.Join(_files.Directory, "refd.dcf");
        await File.WriteAllTextAsync(
            path,
            (await File.ReadAllTextAsync(Harness.TestFile("sample-node.dcf"), TestContext.Current.CancellationToken)).Replace("CANopenManager=0", "CANopenManager=0\nNodeRefd=-A1\nNetRefd==K1", StringComparison.Ordinal),
            TestContext.Current.CancellationToken);
        await harness.Main.OpenFileAsync(path);

        Rows(harness).Where(r => !r.IsEditable).Select(r => (r.Label, r.Value)).Should().Equal(("NodeRefd", "-A1"), ("NetRefd", "=K1"));
    }

    [Theory]
    [InlineData("roundtrip/crlf.xdc")]
    public async Task An_opened_xdc_offers_the_entries_xml_keeps(string file)
    {
        (Harness harness, _) = await OpenCopyAsync(file);

        harness.Document.NodeIdField.CanEdit.Should().BeTrue();
        harness.Document.NodeNameField.CanEdit.Should().BeTrue();
        harness.Document.BitRateField.CanEdit.Should().BeTrue();
        Rows(harness).Select(r => r.Field?.Keyword ?? r.Label).Should().NotContain("LSS_SerialNumber");
    }

    [Fact]
    public async Task A_new_xdc_offers_no_serial_number_which_xml_cannot_hold()
    {
        (Harness harness, _) = await OpenCopyAsync();
        harness.Main.ConvertFormatCommand.Execute(null);

        harness.Document.FormatName.Should().Be("XDC");
        harness.Document.NodeIdField.CanEdit.Should().BeTrue();
        Rows(harness).Select(r => r.Field?.Keyword ?? r.Label).Should().NotContain("LSS_SerialNumber");
    }

    [Fact]
    public async Task An_eds_has_no_commissioning()
    {
        (Harness harness, _) = await OpenCopyAsync("sample-device.eds");

        harness.Document.NodeIdField.IsVisible.Should().BeFalse();
        harness.Document.BitRateField.CanEdit.Should().BeFalse();
        harness.Document.Sections.Should().NotContain(s => s.Id == "Commissioning");
    }

    [Fact]
    public void The_node_id_is_rendered_wherever_it_is_evaluated_and_follows_undo_and_redo()
    {
        Harness harness = Created();
        ObjectEntryViewModel cobId = Entry(harness, 0x1800, 1);
        cobId.DefaultValue.Should().Be("$NODEID+0x180");
        cobId.Value.Should().Be("0x185");
        cobId.DefaultValueOther.Should().Be("0x185 · 389");
        cobId.DefaultValueField.Other.Should().Be("0x185 · 389");

        Type(harness, "NodeID", "9").Commit().Should().BeTrue();

        // The same view model is the row of the table and the details of the tree.
        cobId.DefaultValueOther.Should().Be("0x189 · 393");
        cobId.DefaultValueField.Other.Should().Be("0x189 · 393");
        cobId.Value.Should().Be("0x189");
        cobId.ValueOther.Should().Be("393");
        harness.Document.Rows.Single(r => r.Index == 0x1800 && r.SubIndex == 1).ValueOther.Should().Be("393");
        harness.Document.History.Position.Should().Be(1, "the values that follow are part of the one change");
        harness.Main.StatusText.Should().StartWith("Node-ID changed to 9. Configured values that followed: ").And.NotEndWith(": 0.");

        harness.Document.Undo();
        (cobId.DefaultValueOther, cobId.Value).Should().Be(("0x185 · 389", "0x185"));
        harness.Main.StatusText.Should().StartWith("Node-ID changed to 5.");

        harness.Document.Redo();
        (cobId.DefaultValueOther, cobId.Value).Should().Be(("0x189 · 393", "0x189"));
    }

    [Fact]
    public async Task Undo_restores_every_value_that_followed_and_a_value_of_the_user_stays()
    {
        // Three configured values that were filled in for node 5, one of which the user changes.
        string path = Path.Join(_files.Directory, "expressions.dcf");
        await File.WriteAllTextAsync(
            path,
            (await File.ReadAllTextAsync(Harness.TestFile("sample-node.dcf"), TestContext.Current.CancellationToken))
                .ReplaceLineEndings("\n")
                .Replace("DefaultValue=0\nPDOMapping=0\nParameterValue=500", "DefaultValue=$NODEID+0x10\nPDOMapping=0\nParameterValue=0x15", StringComparison.Ordinal)
                .Replace("DefaultValue=0\nLowLimit", "DefaultValue=$NODEID+10\nParameterValue=15\nLowLimit", StringComparison.Ordinal),
            TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        ObjectEntryViewModel own = Entry(harness, 0x2000, null);
        own.ValueField.BeginEdit();
        own.ValueField.EditText = "16";
        own.ValueField.Commit().Should().BeTrue();

        Type(harness, "NodeID", "9").Commit().Should().BeTrue();

        Entry(harness, 0x1017, null).Value.Should().Be("0x19");
        own.Value.Should().Be("16");
        harness.Main.StatusText.Should().Be("Node-ID changed to 9. Configured values that followed: 1.");
        harness.Document.Undo();
        (Entry(harness, 0x1017, null).Value, own.Value).Should().Be(("0x15", "16"));
        harness.Document.Undo();
        own.Value.Should().Be("15");
    }

    [Fact]
    public void Limits_findings_and_mapping_names_use_the_current_node_id()
    {
        Harness harness = Created();
        ObjectEntryViewModel cobId = Entry(harness, 0x1800, 1);
        foreach ((ObjectFieldViewModel field, string text) in new[] { (cobId.HighLimitField, "$NODEID+0x181"), (cobId.ValueField, "0x186") })
        {
            field.BeginEdit();
            field.EditText = text;
            field.Commit().Should().BeTrue();
        }

        harness.Document.Issues.Should().NotContain(i => i.Code == "VAL004");
        cobId.ConfiguredRangeText.Should().Contain("390");

        Type(harness, "NodeID", "1").Commit().Should().BeTrue("a node-ID is not refused for what it does to the values");

        cobId.ConfiguredRangeText.Should().Contain("386");
        harness.Document.Issues.Should().Contain(i => i.Code == "VAL004" && i.ObjectIndex == 0x1800);
    }

    // The reader takes 1 for a missing node-ID; the file does not say so, and the field does not either.
    [Theory]
    [InlineData("1")]
    [InlineData("7")]
    public async Task A_missing_node_ID_shows_as_missing_and_any_can_be_entered(string typed)
    {
        string path = _files.Copy("sample-node.dcf");
        string[] lines = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);
        await File.WriteAllLinesAsync(path, lines.Where(l => !l.StartsWith("NodeID=", StringComparison.Ordinal)), TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        CommissioningFieldViewModel field = Field(harness, "NodeID");
        field.Text.Should().BeNullOrEmpty();

        Type(harness, "NodeID", typed).Commit().Should().BeTrue();
        field.Text.Should().Be(typed);
        harness.Main.StatusText.Should().StartWith($"Node-ID changed to {typed}.");

        harness.Document.Undo();
        field.Text.Should().BeNullOrEmpty();
        harness.Document.Document.NodeId.Should().BeNull();
        harness.Main.StatusText.Should().StartWith("Node-ID changed to –.");

        harness.Document.Redo();
        await harness.Main.SaveCommand.ExecuteAsync(null);
        (await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken)).Should().Contain($"NodeID={typed}");

        // Also what was saved can be taken back.
        harness.Document.Undo();
        await harness.Main.SaveCommand.ExecuteAsync(null);
        (await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken)).Should().NotContain(l => l.StartsWith("NodeID=1", StringComparison.Ordinal));
        field.Text.Should().BeNullOrEmpty();
    }
}

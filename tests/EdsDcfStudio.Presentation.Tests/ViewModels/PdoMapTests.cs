using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>The PDOs of a document in one view: what each carries and when it is sent.</summary>
public sealed class PdoMapTests
{
    private static async Task<Harness> OpenAsync(string fileName = "pdo-drive.eds")
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile(fileName));
        harness.Document.ShowPdos = true;
        return harness;
    }

    private static PdoViewModel Pdo(Harness harness, string title)
        => harness.Document.Pdos!.Groups.SelectMany(g => g.Pdos).Single(p => p.Title == title);

    [Fact]
    public async Task Invalid_communication_and_truncated_overflow_are_not_reported_as_healthy_or_exact()
    {
        var token = TestContext.Current.CancellationToken;
        string original = await File.ReadAllTextAsync(Harness.TestFile("pdo-drive.eds"), token);
        string changed = original.Replace("$NODEID+0x200", "$NODEID+0x790", StringComparison.Ordinal);
        int start = changed.IndexOf("[1A01sub0]", StringComparison.Ordinal);
        int count = changed.IndexOf("DefaultValue=3", start, StringComparison.Ordinal) + "DefaultValue=".Length;
        string file = Path.Join(Path.GetTempPath(), $"{Guid.NewGuid():N}.eds");
        try
        {
            await File.WriteAllTextAsync(file, changed[..count] + "4" + changed[(count + 1)..], token);
            var harness = new Harness();
            await harness.Main.OpenFileAsync(file);
            harness.Document.ShowPdos = true;
            var rows = harness.Document.Pdos!.Summary;
            var receive = rows.Single(r => r.Card.Title == "RPDO 1");
            receive.Card.Communication!.Findings.Should().Contain(i => i.Code == "COB001" && i.IsError);
            (receive.State, receive.Percent).Should().Be(("Invalid", "75%"));
            var over = rows.Single(r => r.Card.Title == "TPDO 2");
            (over.State, over.Slots, over.Used, over.Free, over.Percent).Should().Be(("Invalid", "4", "—", "—", "—"));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Summary_keeps_overflow_and_unknown_capacity_distinct()
    {
        var map = (await OpenAsync()).Document.Pdos!;
        map.Summary.Select(r => r.Card).Should().Equal(map.Groups.SelectMany(g => g.Pdos));
        map.Totals.Should().Contain("7 PDOs").And.Contain("1 overflows");
        var over = map.Summary.Single(r => r.Card.Title == "TPDO 2");
        (over.Slots, over.Used, over.Free, over.Percent, over.State).Should().Be(("3", "80", "-16", "125%", "Invalid"));
        map.Summary.Single(r => r.Card.Title == "TPDO 5").Free.Should().Be("—");
        map.Summary.First().Percent.Should().Be("75%");
    }

    [Fact]
    public async Task The_PDOs_take_the_place_of_the_overview_and_of_the_source()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;

        (document.ShowOverview, (document.PaneInCentre && document.ShowPdos), document.PaneBesideTable).Should().Be((false, true, false));

        document.ShowSource = true;
        (document.ShowPdos, (document.PaneInCentre && document.ShowSource)).Should().Be((false, true));

        document.ShowPdos = true;
        document.ShowSource.Should().BeFalse();

        document.IsTableView = true;
        ((document.PaneInCentre && document.ShowPdos), document.PaneBesideTable).Should().Be((false, true));

        document.ShowPdos = false;
        document.PaneBesideTable.Should().BeFalse();
        document.IsTableView = false;
        document.ShowOverview.Should().BeTrue();
    }

    [Fact]
    public async Task All_PDOs_are_listed_by_direction()
    {
        Harness harness = await OpenAsync();

        harness.Document.Pdos!.IsEmpty.Should().BeFalse();
        harness.Document.Pdos.Groups.Select(g => g.Title).Should().Equal("Received by the device", "Sent by the device");
        harness.Document.Pdos.Groups.SelectMany(g => g.Pdos).Select(p => p.Title)
            .Should().Equal("RPDO 1", "RPDO 2", "RPDO 3", "TPDO 1", "TPDO 2", "TPDO 5", "TPDO 6");
    }

    [Fact]
    public async Task A_file_without_PDOs_says_so()
        => (await OpenAsync("sample-device.eds")).Document.Pdos!.IsEmpty.Should().BeTrue();

    [Fact]
    public async Task The_frame_shows_the_mapped_objects_and_the_free_bits()
    {
        PdoViewModel pdo = Pdo(await OpenAsync(), "RPDO 1");

        pdo.Usage.Should().Be("48 of 64 bits used, 16 free");
        pdo.TotalBits.Should().Be(64);
        pdo.Bytes.Should().HaveCount(8);
        pdo.Blocks.Select(b => (b.StartBit, b.BitLength, b.Entry?.Address)).Should().Equal((0, 16, "0x6040:00"), (16, 32, "0x607A:00"), (48, 16, null));
        pdo.Entries.Select(e => (e.Number, e.Name, e.Bits, e.AreaName)).Should().Equal(
            ("01", "Controlword", "Bits 0 to 15 (16 bits)", "DeviceProfile"),
            ("02", "Target position", "Bits 16 to 47 (32 bits)", "DeviceProfile"));
    }

    [Fact]
    public async Task Gaps_single_bits_and_missing_objects_are_named()
    {
        Harness harness = await OpenAsync();

        Pdo(harness, "RPDO 3").Entries.Select(e => (e.Address, e.Name, e.Bits, e.IsMissing)).Should().Equal(
            ("0x2000:00", "Lamp 1", "Bit 0", false),
            ("0x2001:00", "Lamp 2", "Bit 1", false),
            ("0x0005:00", "Gap (UNSIGNED8)", "Bits 2 to 9 (8 bits)", false),
            ("0x6071:00", harness.Localizer["Detail_MappingMissing"], "Bits 10 to 25 (16 bits)", true),
            ("0", "no object", string.Empty, false));
        Pdo(harness, "TPDO 1").Entries[^1].Should().Match<PdoEntryViewModel>(e => !e.IsActive && e.Bits == "not counted by sub-index 0");
    }

    [Fact]
    public async Task More_bits_than_a_frame_carries_are_drawn_beyond_it()
    {
        PdoViewModel pdo = Pdo(await OpenAsync(), "TPDO 2");

        pdo.IsTooLong.Should().BeTrue();
        pdo.Usage.Should().Be("80 bits mapped, 16 more than a frame carries");
        pdo.TotalBits.Should().Be(80);
        pdo.Blocks.Select(b => b.IsTooLong).Should().Equal(false, false, true);
    }

    [Theory]
    [InlineData("RPDO 2", "The mapping is switched off: sub-index 0 is 0.")]
    [InlineData("TPDO 5", "The file has no mapping parameter 0x1A04 for this PDO.")]
    [InlineData("TPDO 6", "Multiplexed PDO (MPDO): each frame names the object it carries.")]
    public async Task Without_a_frame_to_draw_it_says_why(string title, string note)
    {
        PdoViewModel pdo = Pdo(await OpenAsync(), title);

        pdo.ShowFrame.Should().BeFalse();
        pdo.Blocks.Should().BeEmpty();
        pdo.Usage.Should().BeEmpty();
        pdo.Note.Should().Be(note);
    }

    [Fact]
    public async Task The_communication_parameter_is_shown_with_what_it_means()
    {
        Harness harness = await OpenAsync();

        Pdo(harness, "TPDO 1").Facts.Should().Equal(
            new PdoFactViewModel("COB-ID", "$NODEID+0x40000180", string.Empty),
            new PdoFactViewModel("Transmission type", "255", "event-driven"),
            new PdoFactViewModel("Inhibit time", "100", "10 ms"),
            new PdoFactViewModel("Event timer", "500", "500 ms"));
        Pdo(harness, "TPDO 2").Facts.Select(f => f.Meaning).Should().Equal(string.Empty, "with SYNC, cycle: 4", "not used", "not used");
        Pdo(harness, "TPDO 5").Facts.Select(f => f.Meaning).Should().Equal("0x12345", "on request (RTR)");
        Pdo(harness, "RPDO 3").Facts[1].Meaning.Should().Be("with the next SYNC");
        Pdo(harness, "RPDO 2").IsSwitchedOff.Should().BeTrue();
        Pdo(harness, "RPDO 1").IsSwitchedOff.Should().BeFalse();
    }

    [Fact]
    public async Task Choosing_an_entry_selects_it_in_the_document_and_the_other_way_round()
    {
        Harness harness = await OpenAsync();
        PdoViewModel pdo = Pdo(harness, "TPDO 1");

        pdo.Entries[1].GoToCommand.Execute(null);

        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1A00:02");
        pdo.Entries.Select(e => e.IsSelected).Should().Equal(false, true, false, false);

        harness.Document.GoTo(0x1A00, 1);
        pdo.Entries.Select(e => e.IsSelected).Should().Equal(true, false, false, false);

        pdo.GoToCommunicationCommand.Execute(null);
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1800");
        pdo.Entries.Should().OnlyContain(e => !e.IsSelected);
    }

    [Fact]
    public async Task The_view_follows_an_edit_and_its_undo()
    {
        Harness harness = await OpenAsync();
        harness.Document.GoTo(0x1600, 2);
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = "0x60600008";
        field.Commit().Should().BeTrue();

        Pdo(harness, "RPDO 1").Usage.Should().Be("24 of 64 bits used, 40 free");
        Pdo(harness, "RPDO 1").Entries.Select(e => e.IsSelected).Should().Equal([false, true], "the selection stays marked");

        harness.Document.Undo();

        Pdo(harness, "RPDO 1").Usage.Should().Be("48 of 64 bits used, 16 free");
    }

    [Fact]
    public async Task Each_entry_carries_the_findings_of_the_validation()
    {
        Harness harness = await OpenAsync();
        PdoViewModel pdo = Pdo(harness, "RPDO 3");

        pdo.Entries.Select(e => e.Object!.HasErrors).Should().Equal(false, false, false, true, false);
        pdo.Mapping!.HasErrors.Should().BeTrue();
        pdo.Communication!.HasErrors.Should().BeFalse();
        Pdo(harness, "TPDO 2").Mapping!.Findings.Select(f => f.Code).Should().Equal("PDO004");
        Pdo(harness, "TPDO 5").Mapping.Should().BeNull("the file has no such object");
    }

    [Fact]
    public async Task The_findings_follow_an_edit()
    {
        Harness harness = await OpenAsync();
        harness.Document.GoTo(0x1602, 4);
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = "0x60600008";
        field.Commit().Should().BeTrue();

        Pdo(harness, "RPDO 3").Entries.Should().OnlyContain(e => !e.Object!.HasErrors);

        harness.Document.Undo();

        Pdo(harness, "RPDO 3").Entries[3].Object!.HasErrors.Should().BeTrue();
    }

    [Fact]
    public async Task An_object_that_is_mapped_elsewhere_too_says_where()
    {
        Harness harness = await OpenAsync();

        Pdo(harness, "TPDO 1").Entries.Select(e => e.Repeat).Should().Equal("Also in TPDO 2", "Also in TPDO 2", string.Empty, string.Empty);

        harness.Document.GoTo(0x1A01, 2);
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = "0x60640020";
        field.Commit().Should().BeTrue();

        Pdo(harness, "TPDO 2").Entries.Select(e => (e.Repeat, e.IsTwice)).Should().Equal(
            ("Mapped twice in this PDO", true), ("Mapped twice in this PDO", true), ("Also in TPDO 1", false));
        ValidationIssueViewModel warning = Pdo(harness, "TPDO 2").Entries[1].Object!.Findings.Should().ContainSingle(f => f.Code == "PDO005").Which;
        warning.IsError.Should().BeFalse();
        Pdo(harness, "TPDO 2").Entries[0].Object!.Findings.Should().NotContain(f => f.Code == "PDO005", "the first one is not the extra one");
        Pdo(harness, "TPDO 1").Entries.Should().OnlyContain(e => e.Object!.Findings.All(f => f.Code != "PDO005"), "another PDO may map it too");
    }

    [Fact]
    public async Task The_selected_object_is_offered_where_it_fits()
    {
        Harness harness = await OpenAsync();
        harness.Document.GoTo(0x6060, null);

        harness.Document.Pdos!.Groups.SelectMany(g => g.Pdos).Select(p => (p.Title, p.OfferText, p.OfferNote)).Should().Equal(
            ("RPDO 1", "Map 0x6060:00 (adds entry 0x1600:03)", string.Empty),
            ("RPDO 2", "Map 0x6060:00", string.Empty),
            ("RPDO 3", "Map 0x6060:00 (adds entry 0x1602:06)", string.Empty),
            ("TPDO 1", string.Empty, string.Empty),
            ("TPDO 2", string.Empty, string.Empty),
            ("TPDO 5", string.Empty, string.Empty),
            ("TPDO 6", string.Empty, string.Empty));

        harness.Document.GoTo(0x6041, null);
        Pdo(harness, "TPDO 1").OfferNote.Should().Be("0x6041:00 needs more bits than are free");
        Pdo(harness, "RPDO 2").HasOffer.Should().BeFalse("it goes the other way");

        harness.Document.GoTo(0x1000, null);
        harness.Document.Pdos.Groups.SelectMany(g => g.Pdos).Should().OnlyContain(p => !p.HasOffer && !p.HasOfferNote, "it is not mappable");
    }

    [Fact]
    public async Task A_mapping_that_is_fixed_says_so_for_objects_of_its_direction()
    {
        Harness harness = await OpenAsync();
        harness.Main.CreateDcfCommand.Execute(null);
        harness.Main.DcfForm!.NodeIdText = "5";
        harness.Main.DcfForm.CreateCommand.Execute(null);
        harness.Document.Document.ObjectDictionary.Objects[0x1601].SubObjects[0].AccessType = EdsDcfNet.Models.AccessType.Constant;
        harness.Document.ShowPdos = true;

        harness.Document.GoTo(0x6060, null);
        Pdo(harness, "RPDO 2").OfferNote.Should().Be("The device does not let this mapping be changed");

        harness.Document.GoTo(0x6041, null);
        Pdo(harness, "RPDO 2").HasOfferNote.Should().BeFalse("it goes the other way");
    }

    [Fact]
    public async Task Mapping_an_object_is_one_step_of_the_history()
    {
        Harness harness = await OpenAsync();
        harness.Document.GoTo(0x6060, null);

        Pdo(harness, "RPDO 2").MapOfferedCommand.Execute(null);

        Pdo(harness, "RPDO 2").Usage.Should().Be("8 of 64 bits used, 56 free");
        harness.Document.IsModified.Should().BeTrue();
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x6060", "the next PDO may want the same object");
        harness.Document.History.UndoDescription!(harness.Localizer).Should().Be("Map 0x6060:00 into RPDO 2");

        harness.Document.Undo();
        Pdo(harness, "RPDO 2").Note.Should().Be("The mapping is switched off: sub-index 0 is 0.");
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task A_new_entry_of_the_mapping_shows_in_the_tree_and_goes_with_undo()
    {
        Harness harness = await OpenAsync();
        harness.Document.GoTo(0x6060, null);
        int before = Pdo(harness, "RPDO 1").Entries.Count;

        Pdo(harness, "RPDO 1").MapOfferedCommand.Execute(null);

        Pdo(harness, "RPDO 1").Entries.Should().HaveCount(before + 1);
        Pdo(harness, "RPDO 1").Entries[^1].Object!.FullAddress.Should().Be("0x1600:03");
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x6060");
        harness.Document.Pdos!.Accepts(harness.Document.SelectedEntry).Should().BeTrue();

        harness.Document.Undo();
        Pdo(harness, "RPDO 1").Entries.Should().HaveCount(before);
        harness.Document.GoTo(0x1600, 3).Should().BeFalse();
        harness.Document.IsModified.Should().BeFalse();

        harness.Document.Redo();
        Pdo(harness, "RPDO 1").Entries.Should().HaveCount(before + 1);
    }

    [Fact]
    public async Task An_entry_that_is_taken_out_leaves_the_tree_and_undo_brings_it_back()
    {
        Harness harness = await OpenAsync();
        harness.Document.GoTo(0x1600, 2);

        Pdo(harness, "RPDO 1").Entries[1].RemoveCommand.Execute(null);

        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1600:01");
        harness.Document.GoTo(0x1600, 2).Should().BeFalse();

        Pdo(harness, "RPDO 1").Entries[0].RemoveCommand.Execute(null);
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1600");
        Pdo(harness, "RPDO 1").Entries.Should().BeEmpty();

        harness.Document.Undo();
        harness.Document.Undo();
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1600:02");
        harness.Document.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task A_dropped_object_goes_before_the_entry_it_is_dropped_on()
    {
        Harness harness = await OpenAsync();
        harness.Document.GoTo(0x1A00, 1);
        Pdo(harness, "TPDO 1").Entries[0].RemoveCommand.Execute(null);
        PdoViewModel pdo = Pdo(harness, "TPDO 1");
        pdo.Entries.Where(e => e.IsActive).Select(e => e.Address).Should().Equal("0x6064:00", "0x2100:00");

        harness.Document.GoTo(0x6041, null);
        ObjectEntryViewModel status = harness.Document.SelectedEntry!;
        harness.Document.Pdos!.Accepts(status).Should().BeTrue();
        pdo.Map(status, pdo.Entries[1]);

        Pdo(harness, "TPDO 1").Entries.Where(e => e.IsActive).Select(e => e.Address).Should().Equal("0x6064:00", "0x6041:00", "0x2100:00");
        Pdo(harness, "TPDO 1").Accepts(status).Should().BeFalse("the frame is full again");
    }

    [Fact]
    public async Task An_entry_moves_and_stays_selected()
    {
        Harness harness = await OpenAsync();
        harness.Document.GoTo(0x1A00, 1);
        PdoEntryViewModel first = Pdo(harness, "TPDO 1").Entries[0];
        (first.ShowActions, first.MoveUpCommand.CanExecute(null), first.MoveDownCommand.CanExecute(null)).Should().Be((true, false, true));

        first.MoveDownCommand.Execute(null);

        PdoViewModel pdo = Pdo(harness, "TPDO 1");
        pdo.Entries.Select(e => (e.Address, e.IsSelected)).Should().Equal(
            ("0x6064:00", false), ("0x6041:00", true), ("0x2100:00", false), ("0x6061:00", false));
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1A00:02");
        pdo.Entries[3].CanChange.Should().BeFalse("sub-index 0 does not count it");
        pdo.Entries[2].MoveDownCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task An_object_with_sub_objects_does_not_stand_for_its_first_one()
    {
        Harness harness = await OpenAsync();
        harness.Document.Document.ObjectDictionary.Objects[0x1018].SubObjects[0].PdoMapping = true;
        harness.Document.GoTo(0x1018, null);

        Pdo(harness, "TPDO 2").HasOfferNote.Should().BeFalse();
        harness.Document.GoTo(0x1018, 0);
        Pdo(harness, "TPDO 2").HasOfferNote.Should().BeTrue();
    }

    [Theory]
    [InlineData("mapping.html", "<!DOCTYPE html>")]
    [InlineData("mapping.md", "# PDO mapping: pdo-drive.eds")]
    [InlineData("mapping.json", null)]
    public async Task The_mapping_is_exported_as_tables(string fileName, string? expected)
    {
        string directory = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;
        try
        {
            string target = Path.Join(directory, fileName);
            Harness harness = new(reportTo: target);
            harness.Main.ExportPdoTableCommand.CanExecute(null).Should().BeFalse("no document is open");
            await harness.Main.OpenFileAsync(Harness.TestFile("pdo-drive.eds"));

            await harness.Main.ExportPdoTableCommand.ExecuteAsync(null);

            harness.FilePicker.SuggestedReportName.Should().Be("pdo-drive-pdo-mapping");
            harness.FilePicker.OfferedReportFormats.Should().Equal(PdoReportFormats.All);
            if (expected is null)
            {
                File.Exists(target).Should().BeFalse();
                harness.Main.StatusText.Should().Be($"Report not written: {fileName} must end in .html, .md or .pdf");
            }
            else
            {
                File.ReadAllText(target).Should().StartWith(expected).And.Contain("Controlword");
                harness.Main.StatusText.Should().Be($"Report written to {fileName}");
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("drive.dbc", (byte)5, "DBC file written to drive.dbc. PDOs in it: 2, left out: 5.")]
    [InlineData("drive.txt", (byte)5, "DBC file not written: drive.txt must end in .dbc")]
    [InlineData("drive.dbc", null, null)]
    public async Task The_PDOs_are_exported_as_a_CAN_database(string fileName, byte? nodeId, string? status)
    {
        string directory = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;
        try
        {
            string target = Path.Join(directory, fileName);
            Harness harness = new(reportTo: target);
            harness.Confirmation.NodeId = nodeId;
            harness.Main.ExportDbcCommand.CanExecute(null).Should().BeFalse("no document is open");
            await harness.Main.OpenFileAsync(Harness.TestFile("pdo-drive.eds"));

            await harness.Main.ExportDbcCommand.ExecuteAsync(null);

            harness.Confirmation.NodeIdQuestions.Should().Equal("pdo-drive.eds");
            if (status is null)
            {
                harness.FilePicker.SuggestedReportName.Should().BeNull("without a node-ID there is nothing to write");
                return;
            }

            harness.FilePicker.SuggestedReportName.Should().Be("pdo-drive");
            harness.FilePicker.OfferedReportFormats.Should().Equal(ReportFormat.Dbc);
            harness.Main.StatusText.Should().Be(status);
            if (File.Exists(target))
            {
                File.ReadAllText(target).Should().Contain("BU_: Sample_Drive_5");
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // TPDO1 (0x185) without the last object, with a shifted one and a scaling; nothing for RPDO1.
    private const string Bus = """
        BO_ 389 Drive: 7 Plc
         SG_ Status0 : 0|1@1+ (1,0) [0|0] "" Plc
         SG_ Status1 : 1|15@1+ (1,0) [0|0] "" Plc
         SG_ Position : 16|32@1- (0.01,-5) [0|0] "mm" Plc
         SG_ Broken : x
        BO_ 100 Other: 8 Plc
        """;

    private static async Task<(Harness, List<DbcComparisonViewModel>)> CompareAsync(string text, string file = "pdo-drive.eds", byte? nodeId = 5, int? choose = null, string? path = null)
    {
        Harness harness = new();
        harness.Confirmation.NodeId = nodeId;
        List<DbcComparisonViewModel> shown = [];
        harness.Main.ShowDbcComparison = result =>
        {
            shown.Add(result);
            return Task.FromResult(choose is { } row ? result.Rows[row] : null);
        };
        harness.Main.CompareDbcCommand.CanExecute(null).Should().BeFalse("no document is open");
        await harness.Main.OpenFileAsync(Harness.TestFile(file));
        string bus = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(bus, text, TestContext.Current.CancellationToken);
            harness.FilePicker.DbcPath = path ?? bus;
            await harness.Main.CompareDbcCommand.ExecuteAsync(null);
        }
        finally
        {
            File.Delete(bus);
        }

        return (harness, shown);
    }

    [Fact]
    public async Task The_PDOs_are_compared_with_a_DBC_file()
    {
        (Harness harness, List<DbcComparisonViewModel> shown) = await CompareAsync(Bus, choose: 4);

        DbcComparisonViewModel result = shown.Should().ContainSingle().Subject;
        result.Title.Should().StartWith("pdo-drive.eds compared with ");
        result.Summary.Should().Be("PDOs compared: 1. Differences: 3, notes: 2. Other messages in the DBC file: 1.");
        result.Unreadable.Should().Contain(": 1.");
        result.HasRows.Should().BeTrue();
        result.Rows.Select(r => r.ToString()).Should().Equal(
            "Difference, RPDO 1, 0x205, The DBC file has no message with this CAN identifier.",
            "Difference, TPDO 1, 0x185, Length: 8 bytes here, 7 in the DBC file.",
            "Note, TPDO 1, 0x185, 0x6041:00 Statusword, Status0, Status1, The DBC file divides the object into signals: 2.",
            "Note, TPDO 1, 0x185, 0x6064:00 Position actual value, Position, Only the DBC file states a scaling: x × 0.01 − 5 mm.",
            "Difference, TPDO 1, 0x185, 0x2100:00 Temperature, The DBC file has no signal at bits 48–63.");
        result.Rows.Select(r => r.IsDifference).Should().Equal(true, true, false, false, true);
        harness.Document.SelectedEntry!.Address.Should().Contain("0x2100");
    }

    [Fact]
    public async Task A_row_about_a_whole_message_leads_to_the_PDO()
    {
        (Harness harness, _) = await CompareAsync(Bus, choose: 0);

        harness.Document.SelectedEntry!.Address.Should().Contain("0x1400");
    }

    [Fact]
    public async Task An_exported_file_reads_the_PDOs_alike()
    {
        string exported = EdsDcfStudio.Core.Mapping.DbcFile.Of(await new DeviceDocumentService().OpenAsync(Harness.TestFile("pdo-drive.eds"), TestContext.Current.CancellationToken), 5, "Tool").Text;

        (_, List<DbcComparisonViewModel> shown) = await CompareAsync(exported);

        shown.Should().ContainSingle().Which.HasRows.Should().BeFalse();
        shown[0].Unreadable.Should().BeEmpty();
    }

    [Theory]
    [InlineData("no database", null, "was not compared: it has no CAN messages. Is it a DBC file?")]
    [InlineData(Bus, "/no/such/file.dbc", "file.dbc")]
    public async Task What_cannot_be_compared_is_said(string text, string? path, string status)
    {
        (Harness harness, List<DbcComparisonViewModel> shown) = await CompareAsync(text, path: path);

        shown.Should().BeEmpty();
        harness.Main.StatusText.Should().Contain(status);
    }

    [Fact]
    public async Task A_configuration_is_compared_with_its_own_node_ID()
    {
        (Harness harness, List<DbcComparisonViewModel> shown) = await CompareAsync(Bus, "machine-4711.dcf");

        harness.Confirmation.NodeIdQuestions.Should().BeEmpty();
        shown.Should().ContainSingle().Which.Rows[0].CanId.Should().Be("0x185");
        harness.Main.ShowDbcComparison = null;
        harness.FilePicker.DbcPath = Harness.TestFile("machine-4711.dcf");
        await harness.Main.CompareDbcCommand.ExecuteAsync(null);
        harness.Main.StatusText.Should().Contain("has no CAN messages");
    }

    [Fact]
    public async Task Without_a_file_a_node_ID_or_a_PDO_nothing_is_compared()
    {
        (_, List<DbcComparisonViewModel> shown) = await CompareAsync(Bus, nodeId: null);
        shown.Should().BeEmpty();

        Harness harness = await OpenAsync();
        await harness.Main.CompareDbcCommand.ExecuteAsync(null);
        harness.Confirmation.NodeIdQuestions.Should().BeEmpty("no file was chosen");

        harness.Document.Document.ObjectDictionary.Objects.Clear();
        await harness.Main.CompareDbcCommand.ExecuteAsync(null);
        harness.Main.StatusText.Should().StartWith("Nothing to compare: ");
    }

    [Fact]
    public async Task A_value_that_cannot_be_taken_comes_first()
    {
        Harness harness = new();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        harness.Document.IsTableView = true;
        harness.Document.SelectRows([.. harness.Document.Rows.Where(r => r.FullAddress is "0x1017" or "0x2000")]);
        harness.Document.MultiSelection.Value.BeginEdit();
        harness.Document.MultiSelection.Value.EditText = "x";
        harness.FilePicker.DbcPath = "/no/such/file.dbc";

        await harness.Main.CompareDbcCommand.ExecuteAsync(null);

        harness.Main.StatusText.Should().NotContain("file.dbc");
    }

    [Fact]
    public async Task A_configuration_is_exported_with_its_own_node_ID_and_nothing_without_a_PDO_in_use()
    {
        Harness harness = new();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        harness.Document.Document.ObjectDictionary.Objects.Clear();

        await harness.Main.ExportDbcCommand.ExecuteAsync(null);

        harness.Confirmation.NodeIdQuestions.Should().BeEmpty();
        harness.FilePicker.SuggestedReportName.Should().BeNull();
        harness.Main.StatusText.Should().Be("DBC file not written: no PDO of sample-node.dcf is in use with a CAN identifier and a complete mapping.");
    }

    [Fact]
    public async Task The_texts_follow_the_language()
    {
        Harness harness = await OpenAsync();

        harness.Main.Settings.SelectedLanguage = harness.Main.Settings.Languages.Single(l => l.Tag == "de");

        harness.Document.Pdos!.Groups[0].Title.Should().Be("Vom Gerät empfangen");
        Pdo(harness, "RPDO 1").Usage.Should().Be("48 von 64 Bit belegt, 16 frei");
    }
}

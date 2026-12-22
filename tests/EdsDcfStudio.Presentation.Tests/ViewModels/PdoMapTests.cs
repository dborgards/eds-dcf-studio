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
    public async Task The_PDOs_take_the_place_of_the_overview_and_of_the_source()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;

        (document.ShowOverview, document.PdosReplaceOverview, document.PaneBesideTable).Should().Be((false, true, false));

        document.ShowSource = true;
        (document.ShowPdos, document.SourceReplacesOverview).Should().Be((false, true));

        document.ShowPdos = true;
        (document.ShowSource, document.SourceReplacesOverview).Should().Be((false, false));

        document.IsTableView = true;
        (document.PdosReplaceOverview, document.PaneBesideTable).Should().Be((false, true));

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

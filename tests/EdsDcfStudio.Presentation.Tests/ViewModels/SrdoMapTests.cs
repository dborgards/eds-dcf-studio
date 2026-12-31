using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>The SRDOs of a document in their own view, their documentation and their comparison.</summary>
public sealed class SrdoMapTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    // The sample encoder; each change must meet something in the file.
    private Task<Harness> OpenAsync(params (string Old, string New)[] changes) => OpenAsync("safety-encoder.dcf", changes);

    // The data sheet as manufacturers write it: the COB-IDs of SRDO 1 are formulas.
    private Task<Harness> OpenSheetAsync(string signature) => OpenAsync(
        "safety-encoder.eds",
        [
            ("DefaultValue=0x00000101", "DefaultValue=0xFF+2*$NODEID"),
            ("DefaultValue=0x00000102", "DefaultValue=0x100+2*$NODEID"),
            ("DefaultValue=0x5609", $"DefaultValue={signature}"),
        ]);

    private async Task<Harness> OpenAsync(string name, (string Old, string New)[] changes)
    {
        string text = (await File.ReadAllTextAsync(Harness.TestFile(name), TestContext.Current.CancellationToken)).ReplaceLineEndings("\n");
        foreach ((string old, string @new) in changes)
        {
            text.Should().Contain(old);
            text = text.Replace(old, @new, StringComparison.Ordinal);
        }

        string path = Path.Join(_files.Directory, "encoder" + Path.GetExtension(name));
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        return harness;
    }

    private static SrdoMapViewModel Show(Harness harness)
    {
        harness.Document.ShowSrdos = true;
        return harness.Document.Srdos!;
    }

    private static void Set(Harness harness, ushort index, byte? subIndex, string value)
    {
        harness.Document.GoTo(index, subIndex);
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = value;
        field.Commit().Should().BeTrue();
    }

    [Fact]
    public async Task Both_frames_are_drawn_with_the_plain_and_the_inverted_data()
    {
        Harness harness = await OpenAsync();
        SrdoMapViewModel map = Show(harness);

        map.IsEmpty.Should().BeFalse();
        map.Srdos.Select(s => (s.Title, s.CommunicationAddress, s.MappingAddress, s.Direction)).Should().Equal(
            ("SRDO 1", "0x1301", "0x1381", "transmitted"),
            ("SRDO 2", "0x1302", "0x1382", "transmitted"),
            ("SRDO 3", "0x1303", "0x1383", "received"));

        SrdoViewModel first = map.Srdos[0];
        first.Usage.Should().Be(harness.Localizer.Format("Pdo_Usage", 24, 40));
        first.Bytes.Should().HaveCount(8);
        first.HasNote.Should().BeFalse();
        first.Note.Should().BeEmpty();
        first.Problems.Should().BeEmpty();
        first.Frames.Select(f => f.Label).Should().Equal("Plain data", "Inverted data");
        first.Frames[0].Blocks.Select(b => (b.StartBit, b.BitLength, b.Entry?.Address)).Should().Equal((0, 16, "0x6120:00"), (16, 8, "0x6130:00"), (24, 40, null));
        first.Frames[1].Blocks.Select(b => (b.StartBit, b.BitLength, b.Entry?.Address)).Should().Equal((0, 16, "0x6121:00"), (16, 8, "0x6131:00"), (24, 40, null));
        first.Frames[0].Blocks.Select(b => b.IsFree).Should().Equal(false, false, true);
        first.Frames[0].Blocks.Should().NotContain(b => b.IsTooLong);
        first.Frames[0].Blocks[0].Tooltip.Should().Contain("Safety position");

        SrdoEntryViewModel inverted = first.Pairs[0].Entries[1];
        (inverted.Number, inverted.IsInverted, inverted.Name, inverted.IsMissing).Should().Be(("02", true, "Safety position, inverted", false));
        inverted.AccessibleName.Should().Contain("Inverted data").And.Contain("0x6121:00");
        inverted.Object!.FullAddress.Should().Be("0x1381:02");
        inverted.Link(null);
        inverted.AccessibleName.Should().EndWith(inverted.Bits);
        first.Communication!.Index.Should().Be(0x1301);
        first.Mapping!.Index.Should().Be(0x1381);
    }

    [Fact]
    public async Task The_facts_show_what_the_file_states_with_its_meaning()
    {
        Harness harness = await OpenAsync(("DefaultValue=0x00000101", "DefaultValue=$NODEID+0xFC"), ("DefaultValue=25\n", "DefaultValue=0x19\n"));

        Show(harness).Srdos[0].Facts.Select(f => (f.Label, f.Value, f.Meaning)).Should().Equal(
            ("COB-ID, plain data", "$NODEID+0xFC", "0x101"),
            ("COB-ID, inverted data", "0x00000102", ""),
            ("Refresh time or SCT", "0x19", "25 ms"),
            ("SRVT", "20 ms", ""));
    }

    [Fact]
    public async Task A_fact_that_is_no_number_or_hexadecimal_already_has_no_meaning_beside_it()
    {
        Harness harness = await OpenAsync(
            ("DefaultValue=0x00000101", "DefaultValue=0x101"),
            ("DefaultValue=0x00000102", "DefaultValue=next"),
            ("[1301sub2]\nParameterName=Refresh time / SCT\nObjectType=0x7\nDataType=0x0006\nAccessType=rw\nDefaultValue=25", "[1301sub2]\nParameterName=Refresh time / SCT\nObjectType=0x7\nDataType=0x0006\nAccessType=rw\nDefaultValue=soon"));

        SrdoViewModel first = Show(harness).Srdos[0];

        first.Facts.Take(3).Select(f => (f.Value, f.HasMeaning)).Should().Equal(("0x101", false), ("next", false), ("soon", false));
        first.SignatureText.Should().StartWith("The signature cannot be calculated").And.Contain("0x1301:02").And.Contain("0x1301:06");
        first.IsSignatureRight.Should().BeFalse();
    }

    [Theory]
    [InlineData("0x5609", "right", "The signature 0x5609 matches the parameters with node-ID 1. They depend on the node-ID, which this file does not set.")]
    [InlineData("garbage", "doubtful", "The stored signature garbage is no number.")]
    [InlineData("0x1234", "doubtful", "The stored signature 0x1234 does not match the parameters with any node-ID. With node-ID 1 they give 0x5609.")]
    [InlineData("0x0000", "open", "The signature depends on the node-ID, which this file does not set, and none is stored. With node-ID 1 the parameters give 0x5609.")]
    [InlineData("", "open", "The signature depends on the node-ID, which this file does not set, and none is stored. With node-ID 1 the parameters give 0x5609.")]
    public async Task A_signature_that_depends_on_the_node_id_is_no_error_of_the_file(string stored, string expected, string text)
    {
        Harness harness = await OpenSheetAsync(stored);

        SrdoViewModel first = Show(harness).Srdos[0];

        first.SignatureText.Should().Be(text);
        (first.IsSignatureRight, first.IsSignatureDoubtful, first.IsSignatureOpen).Should().Be((expected == "right", expected == "doubtful", expected == "open"));
        first.CanStoreSignature.Should().BeFalse();
    }

    [Fact]
    public async Task A_node_id_can_be_tried_without_a_change_of_the_file()
    {
        Harness harness = await OpenSheetAsync("0x5609");
        SrdoMapViewModel map = Show(harness);
        map.OffersPreview.Should().BeTrue();
        map.PreviewNodeId.Should().Be(0, "none is assumed");
        map.Srdos[0].HasPreviewText.Should().BeFalse();
        map.Srdos[0].Facts[0].HasMeaning.Should().BeFalse();
        string checkedWithAny = map.Srdos[0].SignatureText;

        map.PreviewNodeId = SrdoMapViewModel.PreviewNodeIds.ToList().IndexOf("1");
        map.Srdos[0].PreviewText.Should().Be("Preview: the parameters give 0x5609.");
        map.Srdos[1].HasPreviewText.Should().BeFalse("its COB-IDs are numbers");

        map.PreviewNodeId = 28;
        map.Srdos[0].Facts.Take(2).Select(f => f.Meaning).Should().Equal("0x137", "0x138");
        map.Srdos[0].PreviewText.Should().NotContain("0x5609");
        map.Srdos[0].SignatureText.Should().Be(checkedWithAny);
        map.Srdos[0].CanStoreSignature.Should().BeFalse();
        map.PreviewNodeId = 65;
        map.Srdos[0].Problems.Should().ContainSingle().Which.Should().Contain("0x17F");

        harness.Document.History.CanUndo.Should().BeFalse();
    }

    [Fact]
    public async Task The_preview_shows_both_signatures_where_the_stored_one_is_a_formula()
    {
        Harness harness = await OpenAsync("safety-encoder.eds", [("DefaultValue=0x5609", "DefaultValue=$NODEID+0x5608")]);
        SrdoMapViewModel map = Show(harness);
        map.Srdos[0].HasPreviewText.Should().BeFalse();

        map.PreviewNodeId = 2;

        map.Srdos[0].PreviewText.Should().Be("Preview: the stored signature gives 0x560A, the parameters give 0x5609.");
        map.Srdos[0].SignatureText.Should().StartWith("The signature $NODEID+0x5608 matches the parameters with node-ID 1.");
    }

    [Fact]
    public async Task An_unreadable_signature_is_named_beside_the_missing_values()
    {
        Harness harness = await OpenAsync("safety-encoder.eds", [("DefaultValue=0x5609", "DefaultValue=garbage"), ("DefaultValue=0x00000102", "DefaultValue=next")]);

        Show(harness).Srdos[0].SignatureText.Should().Be(
            "The stored signature garbage is no number. The signature cannot be calculated, because these entries have no usable value: 0x1301:06.");
    }

    [Fact]
    public async Task The_preview_says_which_values_a_node_id_does_not_give()
    {
        Harness harness = await OpenAsync("safety-encoder.eds", []);
        SrdoMapViewModel map = Show(harness);
        Set(harness, 0x1301, 2, "$NODEID-10");

        map.PreviewNodeId = 5;

        map.Srdos[0].PreviewText.Should().Be("Preview: the signature cannot be calculated for this node-ID, because these entries give no usable value: 0x1301:02.");
        map.Srdos[0].IsSignatureRight.Should().BeTrue("the signature is that of node-ID 35");
    }

    [Fact]
    public async Task Formulas_that_have_no_node_id_in_common_need_a_look()
    {
        Harness harness = await OpenAsync("safety-encoder.eds", [("DefaultValue=0x5609", "DefaultValue=$NODEID-10")]);
        SrdoMapViewModel map = Show(harness);
        Set(harness, 0x1301, 3, "$NODEID+250");

        map.Srdos[0].SignatureText.Should().Be("The stored signature $NODEID-10 cannot be compared: no node-ID gives a number for both it and the parameters.");
        map.Srdos[0].IsSignatureDoubtful.Should().BeTrue();
    }

    [Fact]
    public async Task The_preview_shows_the_direction_it_checks()
    {
        Harness harness = await OpenAsync("safety-encoder.eds", []);
        SrdoMapViewModel map = Show(harness);
        Set(harness, 0x1301, 1, "$NODEID");
        string unknown = map.Srdos[0].Direction;

        map.PreviewNodeId = 1;
        map.Srdos[0].Direction.Should().Be(map.Srdos[1].Direction).And.NotBe(unknown);
        map.PreviewNodeId = 2;
        map.Srdos[0].Direction.Should().Be(map.Srdos[2].Direction);
    }

    [Fact]
    public async Task The_preview_draws_the_mapping_it_checks()
    {
        Harness harness = await OpenAsync("safety-encoder.eds", [("DefaultValue=0x61200010", "DefaultValue=$NODEID+0x6120000F")]);
        SrdoMapViewModel map = Show(harness);
        map.Srdos[0].Usage.Should().StartWith("8 of 64");

        map.PreviewNodeId = 1;

        map.Srdos[0].Usage.Should().StartWith("24 of 64");
        map.Srdos[0].Pairs[0].Entries[0].Address.Should().Be("0x6120:00");
        map.Srdos[0].Frames[0].Blocks[0].BitLength.Should().Be(16);
        map.Srdos[0].Problems.Should().BeEmpty();
    }

    [Fact]
    public async Task A_preview_with_more_pairs_than_the_file_counts_changes_only_those_of_the_file()
    {
        Harness harness = await OpenAsync("safety-encoder.eds", []);
        SrdoMapViewModel map = Show(harness);
        Set(harness, 0x1381, 0, "$NODEID+3");
        map.PreviewNodeId = 1;

        map.Srdos[0].Pairs.Should().HaveCount(2);
        map.Srdos[0].Pairs.Should().OnlyContain(p => !p.CanRemove && !p.CanMoveUp && !p.CanMoveDown);
    }

    [Fact]
    public async Task A_file_with_fixed_COB_IDs_offers_no_preview()
        => Show(await OpenAsync()).OffersPreview.Should().BeFalse();

    [Fact]
    public async Task The_signature_says_whether_it_fits_and_leads_to_its_entry()
    {
        Harness harness = await OpenAsync();
        SrdoMapViewModel map = Show(harness);

        map.Srdos.Select(s => s.IsSignatureRight).Should().Equal(true, true, false);
        map.Srdos[1].SignatureText.Should().Be("The signature 0xB5BA matches the parameters.");
        map.Srdos[2].SignatureText.Should().Be("The stored signature 0x0000 does not match the parameters, which give 0x06C3.");
        map.Srdos[2].HasSignature.Should().BeTrue();
        map.Srdos[2].SignatureAddress.Should().Be("0x13FF:03");

        map.Srdos[2].GoToSignatureCommand.Execute(null);
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x13FF:03");
        map.Srdos[2].GoToCommunicationCommand.Execute(null);
        harness.Document.SelectedEntry!.Index.Should().Be(0x1303);
        map.Srdos[2].GoToMappingCommand.Execute(null);
        harness.Document.SelectedEntry!.Index.Should().Be(0x1383);
    }

    [Fact]
    public async Task Signatures_of_SRDOs_the_file_does_not_describe_are_named()
    {
        SrdoMapViewModel all = Show(await OpenAsync());
        (all.HasLeftSignatures, all.LeftSignatures).Should().Be((false, string.Empty));

        SrdoMapViewModel map = Show(await OpenAsync(("=0x1302", "=0x2302"), ("[1302", "[2302"), ("=0x1382", "=0x2382"), ("[1382", "[2382")));

        map.Srdos.Should().HaveCount(2);
        (map.HasLeftSignatures, map.LeftSignatures).Should().Be((true, "0x13FF also has signatures for SRDOs that the file does not describe: 2"));
    }

    [Fact]
    public async Task A_device_without_signatures_is_told_the_calculated_one()
    {
        Harness harness = await OpenAsync(("[13FF", "[2FFF"), ("=0x13FF", "=0x2FFF"));

        SrdoViewModel second = Show(harness).Srdos[1];

        second.HasSignature.Should().BeFalse();
        second.SignatureText.Should().Be("0x13FF has no signature for this SRDO. The parameters give 0xB5BA.");
    }

    [Fact]
    public async Task Selecting_an_entry_marks_its_counterpart()
    {
        Harness harness = await OpenAsync();
        harness.Document.GoTo(0x1381, 2);
        SrdoMapViewModel map = Show(harness);

        SrdoEntryViewModel[] pair = [.. map.Srdos[0].Pairs[0].Entries];
        pair.Select(e => (e.IsSelected, e.IsCounterpart)).Should().Equal((false, true), (true, false));

        map.Srdos[0].Pairs[1].Entries[0].GoToCommand.Execute(null);
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x1381:03");
        pair.Should().NotContain(e => e.IsSelected || e.IsCounterpart);
        map.Srdos[0].Pairs[1].Entries.Select(e => (e.IsSelected, e.IsCounterpart)).Should().Equal((true, false), (false, true));

        harness.Document.SelectedNode = null;
        map.Srdos.SelectMany(s => s.Entries).Should().NotContain(e => e.IsSelected || e.IsCounterpart);
    }

    [Fact]
    public async Task The_view_follows_a_change_and_the_language()
    {
        Harness harness = await OpenAsync();
        SrdoMapViewModel map = Show(harness);

        Set(harness, 0x1382, 0, "1");

        SrdoViewModel second = map.Srdos[1];
        second.Problems.Should().Equal("Pair 1: The plain or the inverted entry is missing.");
        second.Pairs.Single().Entries.Should().ContainSingle();
        second.IsSignatureRight.Should().BeTrue("it was right before and follows the change");

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");
        map.Srdos[1].Problems[0].Should().Be("Paar 1: Der normale oder der invertierte Eintrag fehlt.");
        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "en");

        Set(harness, 0x1382, 0, "0");
        map.Srdos[1].ShowFrames.Should().BeFalse();
        map.Srdos[1].Note.Should().Be("Nothing is mapped.");
        map.Srdos[1].Usage.Should().BeEmpty();
    }

    [Fact]
    public async Task What_the_check_finds_names_the_pair()
    {
        // Nothing, a gap, one bit, a missing object, and more than a frame carries.
        Harness harness = await OpenAsync(
            ("DefaultValue=0x61200010", "DefaultValue=0"),
            ("DefaultValue=0x61210010", "DefaultValue=0x00050008"),
            ("DefaultValue=0x61300008", "DefaultValue=0x61300001"),
            ("DefaultValue=0x61310008", "DefaultValue=0x4FFF0048"));

        SrdoViewModel first = Show(harness).Srdos[0];

        first.Problems.Should().Contain("Pair 2: A mapped object is not in the object dictionary.")
            .And.Contain("More is mapped than the 64 bits of a frame.");
        SrdoEntryViewModel[] entries = [.. first.Entries];
        (entries[0].Address, entries[0].Bits, entries[0].Name, entries[0].AreaName).Should().Be(("0", "", harness.Localizer["Pdo_EmptyEntry"], ""));
        entries[1].Name.Should().Be(harness.Localizer.Format("Pdo_Gap", "UNSIGNED8"));
        entries[2].Bits.Should().Be(harness.Localizer.Format("Pdo_Bit", 0));
        (entries[3].IsMissing, entries[3].Name).Should().Be((true, harness.Localizer["Detail_MappingMissing"]));
        first.TotalBits.Should().Be(80);
        first.Frames[1].Blocks.Select(b => (b.IsFree, b.IsTooLong)).Should().Equal((false, false), (false, true));
    }

    [Fact]
    public async Task Half_an_srdo_says_which_half_is_missing()
    {
        Harness harness = await OpenAsync(("[1381", "[2381"), ("=0x1381", "=0x2381"));

        SrdoViewModel first = Show(harness).Srdos[0];

        (first.HasCommunication, first.HasMapping).Should().Be((true, false));
        first.Mapping.Should().BeNull();
        first.Note.Should().Be("The file has no mapping parameter 0x1381 for this SRDO.");
    }

    [Fact]
    public async Task An_inverted_entry_without_its_plain_one_is_drawn_alone()
    {
        Harness harness = await OpenAsync();
        harness.Document.GoTo(0x1383, 1);
        harness.Document.Run(StructureAction.Remove);

        SrdoViewModel third = Show(harness).Srdos[2];

        third.ShowFrames.Should().BeTrue();
        third.Problems.Should().Contain("Pair 1: The plain or the inverted entry is missing.");
        third.Frames.Select(f => f.Blocks.Count(b => !b.IsFree)).Should().Equal(0, 1);
    }

    [Fact]
    public async Task Only_one_pane_shows_and_only_devices_with_SRDOs_offer_it()
    {
        Harness harness = await OpenAsync();
        DocumentViewModel document = harness.Document;
        Action<DocumentViewModel>[] others = [d => d.ShowSource = true, d => d.ShowPdos = true, d => d.ShowProfile = true, d => d.ShowNodeIds = true];
        foreach (Action<DocumentViewModel> show in others)
        {
            document.ShowSrdos = true;
            (document.ShowSource, document.ShowPdos, document.ShowProfile, document.ShowNodeIds).Should().Be((false, false, false, false));
            document.PaneInCentre.Should().BeTrue();
            document.ShowOverview.Should().BeFalse();
            show(document);
            document.ShowSrdos.Should().BeFalse();
        }

        document.ShowSrdos = true;
        document.IsTableView = true;
        document.PaneInCentre.Should().BeFalse();
        document.PaneBesideTable.Should().BeTrue();

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        (harness.Document.HasSrdos, harness.Document.OffersSrdos).Should().Be((false, false));
        harness.Main.ExportSafetyReportCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task The_view_stays_and_says_so_when_the_last_SRDO_is_removed()
    {
        Harness harness = await OpenAsync();
        SrdoMapViewModel map = Show(harness);
        foreach (ushort index in new ushort[] { 0x1301, 0x1302, 0x1303, 0x1381, 0x1382, 0x1383 })
        {
            harness.Document.GoTo(index, null);
            harness.Document.Run(StructureAction.Remove);
        }

        map.IsEmpty.Should().BeTrue();
        (harness.Document.HasSrdos, harness.Document.OffersSrdos).Should().Be((false, true));

        harness.Document.ShowSrdos = false;
        harness.Document.OffersSrdos.Should().BeFalse();
    }

    [Fact]
    public async Task The_details_of_a_mapping_entry_name_the_mapped_object()
    {
        Harness harness = await OpenAsync();
        harness.Document.GoTo(0x1381, 1);

        harness.Document.SelectedEntry!.DefaultMappingText.Should().Contain("0x6120").And.Contain("Safety position");
    }

    [Theory]
    [InlineData("encoder.html", "<!DOCTYPE html>")]
    [InlineData("encoder.md", "# ")]
    [InlineData("encoder.txt", null)]
    public async Task The_safety_parameters_are_written_as_the_extension_says(string fileName, string? expected)
    {
        string target = Path.Join(_files.Directory, fileName);
        var harness = new Harness(reportTo: target);
        harness.Main.ExportSafetyReportCommand.CanExecute(null).Should().BeFalse("no document is open");
        await harness.Main.OpenFileAsync(Harness.TestFile("safety-encoder.dcf"));

        await harness.Main.ExportSafetyReportCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedReportName.Should().Be("safety-encoder-safety");
        harness.FilePicker.OfferedReportFormats.Should().Equal(SrdoReportFormats.All);
        if (expected is null)
        {
            File.Exists(target).Should().BeFalse();
            harness.Main.StatusText.Should().Be($"Report not written: {fileName} must end in .html, .md or .pdf");
        }
        else
        {
            File.ReadAllText(target).Should().StartWith(expected).And.Contain("0xB5BA").And.Contain("no assessment of functional safety");
        }
    }

    [Fact]
    public async Task The_export_is_dropped_with_a_cancelled_dialog_and_with_a_value_that_is_refused()
    {
        Harness harness = await OpenAsync();
        await harness.Main.ExportSafetyReportCommand.ExecuteAsync(null);
        harness.FilePicker.SuggestedReportName.Should().Be("encoder-safety");
        harness = await OpenAsync();

        harness.Document.GoTo(0x1301, 2);
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = "far too much";
        await harness.Main.ExportSafetyReportCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedReportName.Should().BeNull();
    }

    [Fact]
    public async Task Two_safety_configurations_are_compared_without_the_rest()
    {
        Harness harness = await OpenAsync(("ParameterValue=100", "ParameterValue=75"), ("ParameterName=Filter time", "ParameterName=Filter"));
        await harness.Main.OpenFileAsync(Harness.TestFile("safety-encoder.dcf"));

        harness.Main.CompareSafetyCommand.Execute(null);
        CompareViewModel compare = harness.Main.Compare;
        await compare.Running;

        harness.Main.IsShowingCompare.Should().BeTrue();
        (compare.ShowSafetyOnly, compare.HasSafetyObjects).Should().Be((true, true));
        compare.Rows.Select(r => r.Address).Should().Contain("0x1303:02").And.NotContain("0x2100");

        compare.ShowSafetyOnly = false;
        compare.Rows.Select(r => r.Address).Should().Contain("0x2100");

        // A document that is on a side stays there; another one takes the right side.
        harness.Main.CompareSafetyCommand.Execute(null);
        await compare.Running;
        (compare.Left!.Title, compare.Right!.Title, compare.ShowSafetyOnly).Should().Be(("encoder.dcf", "safety-encoder.dcf", true));
        harness.Main.ActiveDocument = harness.Main.Documents[0];
        harness.Main.CompareSafetyCommand.Execute(null);
        await compare.Running;
        (compare.Left!.Title, compare.Right!.Title).Should().Be(("encoder.dcf", "safety-encoder.dcf"));

        await harness.Main.OpenFileAsync(Harness.TestFile("safety-encoder.eds"));
        harness.Main.CompareSafetyCommand.Execute(null);
        await compare.Running;
        compare.Right!.Title.Should().Be("safety-encoder.eds");

        // One side alone.
        harness.Main.ActiveDocument = harness.Main.Documents[1];
        compare.Left = null;
        harness.Main.CompareSafetyCommand.Execute(null);
        compare.Right!.Title.Should().Be("safety-encoder.dcf");
        (compare.Left, compare.Right) = (compare.Sources[0], null);
        harness.Main.CompareSafetyCommand.Execute(null);
        await compare.Running;
        (compare.Left!.Title, compare.Right!.Title).Should().Be(("encoder.dcf", "safety-encoder.dcf"));
    }

    [Fact]
    public async Task Files_without_safety_objects_are_compared_in_full()
    {
        var harness = new Harness();
        harness.Main.CompareSafetyCommand.Execute(null);
        harness.Main.IsShowingCompare.Should().BeFalse("no document is open");
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        harness.Main.CompareSafetyCommand.Execute(null);
        await harness.Main.Compare.Running;

        harness.Main.Compare.HasSafetyObjects.Should().BeFalse();
        harness.Main.Compare.Rows.Should().NotBeEmpty();
    }

    [Fact]
    public async Task The_palette_shows_compares_and_exports()
    {
        Harness harness = await OpenAsync();
        CommandPaletteViewModel palette = harness.Main.Palette;

        void Run(string text)
        {
            harness.Main.OpenPaletteCommand.Execute(null);
            palette.Query = text;
            palette.RunSelected();
        }

        Run("Show SRDOs");
        harness.Document.ShowSrdos.Should().BeTrue();
        Run("Show overview");
        harness.Document.ShowSrdos.Should().BeFalse();
        Run("Export safety parameters");
        harness.FilePicker.SuggestedReportName.Should().Be("encoder-safety");
        Run("Compare safety configurations");
        harness.Main.IsShowingCompare.Should().BeTrue();
    }
}

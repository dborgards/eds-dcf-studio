using System.Collections.ObjectModel;
using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>The PDO simulator: a frame and its values, another version beside them, and test cases.</summary>
public sealed class PdoSimulatorTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // The drive, in a folder of its own, with changes to its text.
    private string Drive(string name, params (string Old, string New)[] changes)
    {
        string path = Path.Join(_folder, name);
        string text = File.ReadAllText(Harness.TestFile("pdo-drive.eds")).ReplaceLineEndings("\n");
        foreach ((string old, string @new) in changes)
        {
            text.Should().Contain(old);
            text = text.Replace(old, @new, StringComparison.Ordinal);
        }

        File.WriteAllText(path, text);
        return path;
    }

    private static async Task<(Harness Harness, PdoSimulatorViewModel Simulator)> OpenAsync(string path, string pdo = "RPDO 1")
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(path);
        return (harness, Simulate(harness, pdo));
    }

    private static PdoSimulatorViewModel Simulate(Harness harness, string pdo = "RPDO 1")
    {
        harness.Document.ShowPdos = true;
        harness.Document.Pdos!.Groups.SelectMany(g => g.Pdos).Single(p => p.Title == pdo).SimulateCommand.Execute(null);
        return harness.Document.Pdos.Simulator!;
    }

    [Fact]
    public async Task Only_a_PDO_with_a_frame_can_be_simulated()
    {
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds"));

        PdoMapViewModel map = harness.Document.Pdos!;
        map.Groups.SelectMany(g => g.Pdos).Where(p => p.CanSimulate).Select(p => p.Title).Should().Equal(simulator.Pdos.Select(p => p.Title))
            .And.Contain("RPDO 1").And.NotContain(["RPDO 2", "TPDO 2", "TPDO 5", "TPDO 6"]);
        map.IsSimulating.Should().BeTrue();

        simulator.CloseCommand.Execute(null);

        map.IsSimulating.Should().BeFalse();
    }

    [Fact]
    public async Task The_palette_opens_it_with_the_selected_PDO()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Drive("drive.eds"));
        harness.Document.HasPdos.Should().BeTrue();
        harness.Document.GoTo(0x1A00, 1);

        harness.Document.SimulatePdo();

        harness.Document.Pdos!.Simulator!.SelectedPdo!.Title.Should().Be("TPDO 1");

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        harness.Document.HasPdos.Should().BeFalse();
        harness.Document.SimulatePdo();
        harness.Document.Pdos!.Simulator.Should().BeNull();
    }

    [Theory]
    [InlineData("RPDO 1", "", "Decode and encode a CAN frame of this PDO")]
    [InlineData("RPDO 2", "The mapping is switched off: sub-index 0 is 0.", null)]
    [InlineData("TPDO 6", "Multiplexed PDO (MPDO): each frame names the object it carries.", null)]
    public async Task A_PDO_says_why_it_cannot_be_simulated(string pdo, string note, string? hint)
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Drive("drive.eds"));
        harness.Document.ShowPdos = true;

        PdoViewModel shown = harness.Document.Pdos!.Groups.SelectMany(g => g.Pdos).Single(p => p.Title == pdo);

        shown.Note.Should().Be(note);
        shown.SimulateHint.Should().Be(hint ?? note);
        shown.SimulateCommand.CanExecute(null).Should().Be(note.Length == 0);
    }

    [Theory]
    [InlineData("DefaultValue=0x607A0020", "DefaultValue=0", "Cannot be simulated: entry 0x1600:02 is missing, empty or has no length.")]
    [InlineData("DefaultValue=0x607A0020", "DefaultValue=0x607A0040", "Cannot be simulated: more is mapped than a frame carries.")]
    public async Task A_mapping_that_is_not_complete_or_too_long_says_so(string old, string @new, string note)
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Drive("drive.eds", (old, @new)));
        harness.Document.ShowPdos = true;

        PdoViewModel shown = harness.Document.Pdos!.Groups.SelectMany(g => g.Pdos).Single(p => p.Title == "RPDO 1");

        shown.CanSimulate.Should().BeFalse();
        shown.Note.Should().Be(note);
        shown.HasNote.Should().BeTrue();
    }

    [Fact]
    public async Task A_frame_gives_the_values_and_a_value_gives_the_frame()
    {
        (_, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds"));
        simulator.FrameText.Should().Be("00 00 00 00 00 00");

        simulator.FrameText = "0F 00 FE FF FF FF";

        simulator.Values.Select(v => (v.Address, v.Name, v.Text, v.Hex)).Should().Equal(
            ("0x6040:00", "Controlword", "15", "0x000F"), ("0x607A:00", "Target position", "-2", "0xFFFFFFFE"));

        simulator.Values[1].Text = "0x10";

        simulator.FrameText.Should().Be("0F 00 10 00 00 00");
        simulator.Values[1].Text.Should().Be("0x10", "what is being typed stays as it is");
        simulator.Values[1].Hex.Should().Be("0x00000010");
    }

    [Fact]
    public async Task What_is_no_value_or_no_frame_is_refused_and_changes_nothing()
    {
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds"));
        simulator.FrameText = "0F 00 01 00 00 00";

        simulator.Values[0].Text = "70000";
        simulator.Values[0].Error.Should().Be("The number does not fit into 16 bits of type UNSIGNED16.");
        simulator.Values[0].Text = "x";
        simulator.Values[0].Error.Should().Be(harness.Localizer["Sim_NotANumber"]);
        simulator.FrameText.Should().Be("0F 00 01 00 00 00");

        simulator.FrameText = "0F 0";
        simulator.HasFrameError.Should().BeFalse("a single digit is a byte");
        simulator.FrameText = "0F 0G";
        simulator.FrameError.Should().Be(harness.Localizer["Sim_FrameUnreadable"]);
        simulator.AddTestCommand.CanExecute(null).Should().BeFalse();
        simulator.Values[0].Error.Should().BeEmpty();
        simulator.Values[0].Text.Should().Be("15");
    }

    [Fact]
    public void Every_reason_to_refuse_a_frame_has_a_text()
    {
        foreach (CanFrameError error in Enum.GetValues<CanFrameError>().Where(e => e != CanFrameError.None))
        {
            Localizer.Keys.Should().Contain($"Sim_Frame{error}");
        }
    }

    [Fact]
    public async Task A_frame_of_another_length_says_so()
    {
        (_, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds"));

        simulator.FrameText = "0F 00 01";

        simulator.FrameNote.Should().Be("The PDO has 6 bytes, the frame 3.");
        simulator.Values[1].Text.Should().BeEmpty();
        simulator.Values[1].Text = "1";
        simulator.FrameText.Should().Be("0F 00 01 00 00 00");
        simulator.HasFrameNote.Should().BeFalse();
    }

    [Fact]
    public async Task The_CAN_ID_of_a_trace_chooses_the_PDO()
    {
        (_, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds"));

        simulator.FrameText = "can0  185   [8]  37 02 01 00 00 00 00 00";

        simulator.SelectedPdo!.Title.Should().Be("TPDO 1");
        simulator.FrameNote.Should().StartWith("CAN-ID 0x185 belongs to TPDO 1 of node 5.");
        simulator.Values[0].Text.Should().Be("567");

        simulator.Values[0].Text = "568";
        simulator.HasFrameNote.Should().BeFalse("the text is bytes now, without a CAN-ID");

        simulator.FrameText = "7FF#3702";
        simulator.SelectedPdo.Title.Should().Be("TPDO 1");
        simulator.FrameNote.Should().StartWith("No PDO of this file has CAN-ID 0x7FF. The frame is read as TPDO 1.");

        simulator.SelectedPdo = simulator.Pdos.Single(p => p.Title == "RPDO 1");
        simulator.FrameText.Should().Be("00 00 00 00 00 00");
        simulator.HasFrameNote.Should().BeFalse();
    }

    [Fact]
    public async Task A_change_of_the_mapping_shows_at_once_and_keeps_the_frame()
    {
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds"));
        simulator.FrameText = "0F 00 01 00 00 00";

        harness.Document.Pdos!.Groups[0].Pdos[0].Entries[1].MoveUpCommand.Execute(null);

        simulator.FrameText.Should().Be("0F 00 01 00 00 00");
        simulator.Values.Select(v => (v.Address, v.Text)).Should().Equal(("0x607A:00", "65551"), ("0x6040:00", "0"));

        harness.Document.Undo();
        simulator.Values.Select(v => v.Text).Should().Equal("15", "1");
    }

    [Fact]
    public async Task Another_version_is_compared_and_a_counterexample_found()
    {
        string first = Drive("v1.eds");
        string second = Drive("v2.eds", ("DefaultValue=0x60400010", "DefaultValue=0x60610008"));
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(second);
        harness.FilePicker.OpenPath = first;

        await simulator.ChooseFileCommand.ExecuteAsync(null);

        simulator.IsComparing.Should().BeTrue();
        simulator.CompareNote.Should().Be("The PDO is not the same length: 5 bytes here, 6 there.");
        simulator.FindCounterexampleCommand.CanExecute(null).Should().BeTrue();

        simulator.FindCounterexampleCommand.Execute(null);

        simulator.FrameDiffers.Should().BeTrue();
        simulator.Verdict.Should().Be("v1.eds reads this frame differently. Values that differ: 3.");
        simulator.Values.Select(v => (v.Address, v.CanEdit, v.Differs)).Should().Equal(
            ("0x6061:00", true, true), ("0x607A:00", true, true), ("0x6040:00", false, true));
        simulator.Values[0].Other.Should().Be("not mapped");
        simulator.Values[2].Instead.Should().Be("not mapped");

        simulator.StopComparingCommand.Execute(null);
        simulator.HasVerdict.Should().BeFalse();
        simulator.Values.Should().HaveCount(2).And.OnlyContain(v => !v.HasOther && !v.Differs);
    }

    [Fact]
    public async Task An_open_version_is_followed_while_it_is_edited()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Drive("v1.eds"));
        DocumentViewModel other = harness.Document;
        other.ShowPdos = true;
        await harness.Main.OpenFileAsync(Drive("v2.eds"));
        PdoSimulatorViewModel simulator = Simulate(harness);

        simulator.SelectedSource = simulator.Sources.Should().ContainSingle().Subject;
        await simulator.Comparing;

        simulator.Verdict.Should().Be("v1.eds reads every frame of this PDO the same way.");
        simulator.FindCounterexampleCommand.CanExecute(null).Should().BeFalse();

        other.Pdos!.Groups[0].Pdos[0].Entries[1].MoveUpCommand.Execute(null);

        simulator.Verdict.Should().Be("v1.eds reads this frame the same way, but not every frame.");
        simulator.FindCounterexampleCommand.CanExecute(null).Should().BeTrue();

        harness.Confirmation.Answer = true;
        other.Undo();
        harness.Main.CloseDocumentCommand.Execute(other);

        simulator.IsComparing.Should().BeFalse();
        simulator.Sources.Should().BeEmpty();
    }

    [Fact]
    public async Task A_version_without_the_PDO_or_that_cannot_be_read_says_so()
    {
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds"));
        harness.FilePicker.OpenPath = Harness.TestFile("sample-device.eds");
        await simulator.ChooseFileCommand.ExecuteAsync(null);
        simulator.CompareError.Should().Be("sample-device.eds has no RPDO 1 with a mapping that can be read.");

        harness.FilePicker.OpenPath = Path.Join(_folder, "gone.eds");
        await simulator.ChooseFileCommand.ExecuteAsync(null);
        simulator.HasCompareError.Should().BeTrue();
        simulator.HasVerdict.Should().BeFalse();
    }

    [Fact]
    public async Task Test_cases_are_kept_in_a_file_and_run_against_the_next_version()
    {
        string first = Drive("v1.eds");
        string tests = Path.Join(_folder, "v1" + PdoTestFile.Extension);
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(first);
        harness.FilePicker.PdoTestsPath = tests;
        simulator.FrameText = "0F 00 01 00 00 00";
        simulator.TestName = "Enabled";

        await simulator.AddTestCommand.ExecuteAsync(null);
        await simulator.AddTestCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedPdoTestsPath.Should().Be(tests);
        simulator.TestName.Should().BeEmpty();
        simulator.TestSummary.Should().Be("2 of 2 passed · v1.pdotests.json");
        simulator.Tests.Select(t => (t.Name, t.Passed)).Should().Equal(("Enabled", true), ("RPDO 1: 0F 00 01 00 00 00", true));

        // An edit that breaks them shows at once.
        harness.Document.Pdos!.Groups[0].Pdos[0].Entries[1].MoveUpCommand.Execute(null);
        simulator.HasFailedTest.Should().BeTrue();
        simulator.Tests[0].Details.Should().Be("0x6040:00: 15 expected, 0 read\n0x607A:00: 1 expected, 65551 read");
        harness.Document.Undo();

        // The next version opens them, and shows the one that fails.
        (Harness later, PdoSimulatorViewModel next) = await OpenAsync(Drive("v2.eds", ("DefaultValue=0x607A0020", "DefaultValue=0x60610008")), "TPDO 1");
        next.HasTests.Should().BeFalse();
        later.FilePicker.PdoTestsPath = tests;
        await next.OpenTestsCommand.ExecuteAsync(null);
        next.TestSummary.Should().Be("0 of 2 passed · v1.pdotests.json");
        next.Tests[0].Details.Should().Be("0x607A:00: 1 expected, but the object is not in the frame");
        next.Tests[0].ShowCommand.Execute(null);
        (next.SelectedPdo!.Title, next.FrameText).Should().Be(("RPDO 1", "0F 00 01 00 00 00"));

        // Taking one out changes the file; the simulator of the first version finds it beside the file.
        await next.Tests[0].RemoveCommand.ExecuteAsync(null);
        PdoTestFile.Read(tests).Should().ContainSingle();
        (_, PdoSimulatorViewModel again) = await OpenAsync(first);
        again.TestSummary.Should().Be("1 of 1 passed · v1.pdotests.json");
    }

    [Fact]
    public async Task After_saving_under_another_name_the_test_cases_are_those_beside_the_new_file()
    {
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("v1.eds"));
        harness.FilePicker.PdoTestsPath = Path.Join(_folder, "v1" + PdoTestFile.Extension);
        await simulator.AddTestCommand.ExecuteAsync(null);
        string second = Path.Join(_folder, "v2" + PdoTestFile.Extension);
        await PdoTestFile.ChangeAsync(second, _ => [PdoTestFile.Read(harness.FilePicker.PdoTestsPath)[0] with { Name = "Of v2" }]);

        harness.FilePicker.SavePath = Path.Join(_folder, "v2.eds");
        await harness.Main.SaveAsCommand.ExecuteAsync(null);
        simulator.TestSummary.Should().Be("1 of 1 passed · v2.pdotests.json");
        simulator.Tests.Should().ContainSingle().Which.Name.Should().Be("Of v2");

        harness.FilePicker.SavePath = Path.Join(_folder, "v3.eds");
        await harness.Main.SaveAsCommand.ExecuteAsync(null);
        simulator.HasTests.Should().BeFalse("nothing lies beside v3.eds");

        // A file that was chosen stays.
        harness.FilePicker.PdoTestsPath = second;
        await simulator.OpenTestsCommand.ExecuteAsync(null);
        harness.FilePicker.SavePath = Path.Join(_folder, "v4.eds");
        await harness.Main.SaveAsCommand.ExecuteAsync(null);
        simulator.TestSummary.Should().Be("1 of 1 passed · v2.pdotests.json");
    }

    [Fact]
    public async Task A_file_that_holds_no_test_cases_is_not_touched()
    {
        string path = Path.Join(_folder, "settings.json");
        await File.WriteAllTextAsync(path, "{ \"mine\": 1 }", TestContext.Current.CancellationToken);
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds"));
        harness.FilePicker.PdoTestsPath = path;
        simulator.TestName = "Mine";

        await simulator.AddTestCommand.ExecuteAsync(null);

        simulator.TestError.Should().StartWith("settings.json cannot be used for test cases:");
        simulator.TestName.Should().Be("Mine");
        simulator.HasTests.Should().BeFalse();
        (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Should().Be("{ \"mine\": 1 }");
    }

    [Fact]
    public async Task The_texts_follow_the_language()
    {
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds"));
        simulator.FrameText = "0F 00 01";

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");

        simulator.FrameNote.Should().Be("Das PDO hat 6 Byte, das Telegramm 3.");
    }

    // Types into a field of the document, as its details show it.
    private static void Type(DocumentViewModel document, ushort index, byte subIndex, string text)
    {
        document.GoTo(index, subIndex).Should().BeTrue();
        ObjectFieldViewModel field = document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = text;
        field.Commit().Should().BeTrue();
    }

    [Fact]
    public async Task When_the_PDO_goes_another_takes_its_place_and_without_any_the_simulator_closes()
    {
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds"));
        simulator.FrameText = "205#0F00";

        Type(harness.Document, 0x1600, 0, "0");

        simulator.SelectedPdo!.Title.Should().Be("TPDO 1");
        simulator.FrameText.Should().Be("00 00 00 00 00 00 00 00");
        simulator.HasFrameNote.Should().BeFalse();

        while (harness.Document.Pdos!.Simulator is { SelectedPdo: { } pdo })
        {
            Type(harness.Document, (ushort)((pdo.Title.StartsWith('R') ? 0x1600 : 0x1A00) + pdo.Number - 1), 0, "0");
        }

        harness.Document.Pdos.IsSimulating.Should().BeFalse();

        // Still offered: it shows the PDOs, and each says why it cannot be simulated.
        harness.Document.HasPdos.Should().BeTrue();
        harness.Document.ShowPdos = false;
        harness.Document.SimulatePdo();
        harness.Document.ShowPdos.Should().BeTrue();
        harness.Document.Pdos!.IsSimulating.Should().BeFalse();
        harness.Document.Pdos.Groups.SelectMany(g => g.Pdos).Should().OnlyContain(p => p.HasNote);
    }

    [Fact]
    public async Task The_palette_changes_the_PDO_while_the_simulator_is_open()
    {
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds"));

        harness.Document.Pdos!.Simulate(0x1800);
        simulator.SelectedPdo!.Title.Should().Be("TPDO 1");

        harness.Document.Pdos.Simulate(null);
        simulator.SelectedPdo.Title.Should().Be("TPDO 1", "no other was asked for");
        harness.Document.Pdos.Simulator.Should().BeSameAs(simulator);

        simulator.FrameText = "01";
        simulator.SelectedPdo = null;
        simulator.FrameText.Should().Be("01", "a list that is filled anew has no selection for a moment");
        simulator.Choose(PdoReader.Read(harness.Document.Document)[0] with { Number = 99 });
        simulator.SelectedPdo.Should().BeNull();
        simulator.SelectedPdo = new PdoChoiceViewModel(PdoDirection.Transmit, 99, "TPDO 99");
        simulator.FrameText.Should().Be("01");
    }

    [Fact]
    public async Task A_COB_ID_without_the_node_ID_names_no_node()
    {
        (_, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds", ("$NODEID+0x40000180", "0x185")));

        simulator.FrameText = "185#0000000000000000";

        simulator.FrameNote.Should().Be("CAN-ID 0x185 belongs to TPDO 1.");
    }

    [Fact]
    public async Task What_a_screen_reader_says_names_the_values_and_the_test_cases()
    {
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds"));
        harness.FilePicker.PdoTestsPath = Path.Join(_folder, "drive" + PdoTestFile.Extension);
        simulator.FrameText = "0F 00";
        simulator.TestName = "Enabled";
        await simulator.AddTestCommand.ExecuteAsync(null);

        simulator.SelectedPdo!.ToString().Should().Be("RPDO 1");
        PdoValueViewModel controlword = simulator.Values[0];
        controlword.ToString().Should().Contain("0x6040:00").And.Contain("Controlword").And.Contain("15");
        controlword.ValueLabel.Should().Contain("0x6040:00 Controlword");
        controlword.AreaName.Should().Be("DeviceProfile");
        controlword.Placeholder.Should().Be(harness.Localizer["Sim_NotInFrame"]);
        controlword.HasError.Should().BeFalse();
        controlword.Text = "x";
        controlword.HasError.Should().BeTrue();

        PdoTestViewModel test = simulator.Tests[0];
        (test.Pdo, test.Frame, test.State, test.HasDetails, test.CanShow).Should().Be(("RPDO 1", "0F 00", harness.Localizer["Sim_TestPassed"], false, true));
        test.ToString().Should().Contain("Enabled").And.Contain("RPDO 1").And.Contain("0F 00").And.Contain(test.State);
        simulator.HasTestError.Should().BeFalse();
    }

    [Fact]
    public async Task Gaps_single_bits_and_objects_that_are_missing_have_rows_as_well()
    {
        string path = Drive("drive.eds", ("DefaultValue=0x60400010", "DefaultValue=0x00050008"), ("DefaultValue=0x607A0020", "DefaultValue=0x30000001"));
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(path);
        simulator.FrameText = "A5 01";

        PdoValueViewModel gap = simulator.Values[0];
        (gap.CanEdit, gap.Instead, gap.DataType, gap.Name).Should().Be((false, "0xA5", string.Empty, harness.Localizer.Format("Pdo_Gap", "UNSIGNED8")));
        PdoValueViewModel bit = simulator.Values[1];
        (bit.Bits, bit.Name, bit.Text).Should().Be((harness.Localizer.Format("Pdo_Bit", 8), harness.Localizer["Detail_MappingMissing"], "0x1"));

        // What the view writes back into a row without a text box is no value.
        gap.Text = "1";
        simulator.FrameText.Should().Be("A5 01");

        simulator.FrameText = string.Empty;
        simulator.HasFrameError.Should().BeTrue();
        simulator.FrameText = "7FF#";
        gap.Instead.Should().Be(harness.Localizer["Sim_NotInFrame"]);
        simulator.AddTestCommand.CanExecute(null).Should().BeFalse("a frame without bytes tests nothing");

        // Compared with itself, the gap has nothing beside it.
        harness.FilePicker.OpenPath = Drive("other.eds", ("DefaultValue=0x60400010", "DefaultValue=0x00050008"), ("DefaultValue=0x607A0020", "DefaultValue=0x30000001"));
        await simulator.ChooseFileCommand.ExecuteAsync(null);
        (simulator.Values[0].HasOther, simulator.Values[0].Differs).Should().Be((false, false));
        simulator.Values[1].Other.Should().Be(harness.Localizer["Sim_NotInFrame"]);
    }

    [Theory]
    [InlineData("0x21000010", "Temperature")]
    [InlineData("0x20180120", "Identity object: Vendor ID")]
    [InlineData("0x20180520", "Identity object")]
    [InlineData("0x30000010", null)]
    public async Task An_object_only_the_other_version_has_is_named_as_there(string mapped, string? name)
    {
        // The identity object is at an index of its own in the other version, and here neither it nor the temperature is there.
        string other = Drive("v1.eds", ("0x60400010", mapped), ("1018", "2018"));
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("v2.eds", ("2100", "2101")));
        harness.FilePicker.OpenPath = other;

        await simulator.ChooseFileCommand.ExecuteAsync(null);

        simulator.Values.Should().ContainSingle(v => !v.CanEdit).Which.Name.Should().Be(name ?? harness.Localizer["Detail_MappingMissing"]);
        // Read again without another set of rows, the names stay.
        simulator.FrameText = "01";
        simulator.Values.Should().ContainSingle(v => !v.CanEdit).Which.Name.Should().Be(name ?? harness.Localizer["Detail_MappingMissing"]);
    }

    [Fact]
    public async Task Another_COB_ID_is_told_and_so_is_one_that_is_missing()
    {
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("v2.eds"));
        harness.FilePicker.OpenPath = Drive("v1.eds", ("$NODEID+0x200", "$NODEID+0x500"));
        await simulator.ChooseFileCommand.ExecuteAsync(null);
        simulator.HasCompareNote.Should().BeTrue();
        simulator.CompareNote.Should().Be(harness.Localizer.Format("Sim_CobIdDiffers", "$NODEID+0x200", "$NODEID+0x500"));
        harness.Document.Pdos!.Simulate(0x1A00);
        simulator.HasCompareNote.Should().BeFalse("the PDOs that are sent are alike");

        harness.Document.Pdos.Simulate(0x1600);
        harness.FilePicker.OpenPath = Drive("v0.eds", ("DefaultValue=$NODEID+0x200", "DefaultValue="));
        await simulator.ChooseFileCommand.ExecuteAsync(null);
        simulator.CompareNote.Should().Be(harness.Localizer.Format("Sim_CobIdDiffers", "$NODEID+0x200", "–"));

        (Harness reversed, PdoSimulatorViewModel without) = await OpenAsync(Path.Join(_folder, "v0.eds"));
        reversed.FilePicker.OpenPath = Path.Join(_folder, "v2.eds");
        await without.ChooseFileCommand.ExecuteAsync(null);
        without.CompareNote.Should().Be(harness.Localizer.Format("Sim_CobIdDiffers", "–", "$NODEID+0x200"));
    }

    [Fact]
    public async Task A_file_chosen_again_is_read_again_and_an_open_one_is_taken_from_its_tab()
    {
        string first = Drive("v1.eds");
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("v2.eds"));
        harness.FilePicker.OpenPath = null;
        await simulator.ChooseFileCommand.ExecuteAsync(null);
        simulator.IsComparing.Should().BeFalse("the dialog was cancelled");

        harness.FilePicker.OpenPath = first;
        await simulator.ChooseFileCommand.ExecuteAsync(null);
        simulator.FindCounterexampleCommand.CanExecute(null).Should().BeFalse();
        Drive("v1.eds", ("DefaultValue=0x60400010", "DefaultValue=0x60410010"));
        await simulator.ChooseFileCommand.ExecuteAsync(null);
        simulator.FindCounterexampleCommand.CanExecute(null).Should().BeTrue();
        simulator.Sources.Should().ContainSingle();

        // Another file is open in a tab, and is closed while it is not the one compared with.
        string third = Drive("v3.eds");
        DocumentViewModel tab = harness.Document;
        await harness.Main.OpenFileAsync(third);
        DocumentViewModel opened = harness.Document;
        harness.FilePicker.OpenPath = third;
        await simulator.ChooseFileCommand.ExecuteAsync(null);
        simulator.SelectedSource!.Document.Should().BeSameAs(opened);
        simulator.SelectedSource = simulator.Sources[0];
        await simulator.Comparing;
        harness.Main.CloseDocumentCommand.Execute(opened);

        simulator.Sources.Should().ContainSingle();
        simulator.IsComparing.Should().BeTrue();
        harness.Main.Documents.Should().Equal(tab);
    }

    [Fact]
    public async Task A_test_case_of_a_PDO_that_is_missing_or_already_removed_changes_nothing()
    {
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds"));
        string tests = Path.Join(_folder, "mine.json");
        await PdoTestFile.ChangeAsync(tests, _ => [new PdoTestCase("Gone", PdoDirection.Transmit, 99, [1], [new PdoExpectation(0x2000, 0, "1")])]);
        harness.FilePicker.PdoTestsPath = tests;
        await simulator.OpenTestsCommand.ExecuteAsync(null);

        PdoTestViewModel test = simulator.Tests.Should().ContainSingle().Subject;
        test.Details.Should().Be("drive.eds has no TPDO 99 with a mapping that can be read.");
        (test.CanShow, test.HasDetails, test.ShowCommand.CanExecute(null)).Should().Be((false, true, false));
        simulator.ShowTest(new PdoTestCase("Gone", PdoDirection.Transmit, 99, [1], [new PdoExpectation(0x2000, 0, "1")]));
        simulator.FrameText.Should().Be("00 00 00 00 00 00");

        PdoTestCase other = new("Added elsewhere", PdoDirection.Receive, 1, [1, 0], [new PdoExpectation(0x6040, 0, "1")]);
        await PdoTestFile.ChangeAsync(tests, _ => [other]);
        await test.RemoveCommand.ExecuteAsync(null);
        simulator.Tests.Should().ContainSingle().Which.Name.Should().Be("Added elsewhere");

        harness.FilePicker.PdoTestsPath = null;
        await simulator.OpenTestsCommand.ExecuteAsync(null);
        simulator.Tests.Should().ContainSingle("the dialog was cancelled");

        await File.WriteAllTextAsync(tests, "[]", TestContext.Current.CancellationToken);
        harness.FilePicker.PdoTestsPath = tests;
        await simulator.OpenTestsCommand.ExecuteAsync(null);
        simulator.HasTestError.Should().BeTrue();
        simulator.Tests.Should().ContainSingle("those that were read stay");
    }

    [Fact]
    public async Task A_new_document_suggests_its_name_and_one_that_stands_alone_keeps_no_test_cases()
    {
        var harness = new Harness();
        var service = new DeviceDocumentService();
        DeviceDocument device = service.CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == "cia402"), new NewDeviceOptions("Vendor", "Product"));
        ObservableCollection<DocumentViewModel> open = [];
        var created = new DocumentViewModel(device, service, harness.Localizer, harness.Clipboard)
        {
            SimulatorTools = new PdoSimulatorTools(open, service, harness.FilePicker),
        };
        created.SimulatePdo();
        await created.Pdos!.Simulator!.AddTestCommand.ExecuteAsync(null);
        harness.FilePicker.SuggestedPdoTestsPath.Should().Be(PdoTestFile.PathFor(device.FileName));
        created.Pdos.Simulator.HasTests.Should().BeFalse("the dialog was cancelled");

        // Test cases that were put somewhere before the first save stay there.
        harness.FilePicker.PdoTestsPath = Path.Join(_folder, "mine.json");
        await created.Pdos.Simulator.AddTestCommand.ExecuteAsync(null);
        created.Saved(DeviceDocument.ForDataSheet(Path.Join(_folder, "saved.eds"), DeviceDescriptionFormat.Eds, device.DataSheet!));
        created.Pdos.Simulator.TestSummary.Should().Be("1 of 1 passed · mine.json");

        var alone = new DocumentViewModel(device, service, harness.Localizer, harness.Clipboard);

        // An open document without a path is no file that can be chosen.
        open.Add(alone);
        harness.FilePicker.OpenPath = Drive("drive.eds");
        await created.Pdos.Simulator.ChooseFileCommand.ExecuteAsync(null);
        created.Pdos.Simulator.SelectedSource!.Document.Should().BeNull();
        created.Pdos.Simulator.Sources.Should().HaveCount(2);

        alone.SimulatePdo();
        PdoSimulatorViewModel simulator = alone.Pdos!.Simulator!;
        simulator.AddTestCommand.CanExecute(null).Should().BeFalse();
        await simulator.ChooseFileCommand.ExecuteAsync(null);
        await simulator.OpenTestsCommand.ExecuteAsync(null);
        simulator.Sources.Should().BeEmpty();
        simulator.CloseCommand.Execute(null);
        alone.Pdos.IsSimulating.Should().BeFalse();
    }

    [Fact]
    public async Task A_frame_too_short_for_any_object_is_no_test_case()
    {
        (_, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds"));

        simulator.FrameText = "AA";
        simulator.AddTestCommand.CanExecute(null).Should().BeFalse("the first object has two bytes");

        simulator.FrameText = "AA 00";
        simulator.AddTestCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task A_typed_value_with_a_leading_zero_is_decimal()
    {
        (_, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds"));

        simulator.Values[0].Text = "010";
        simulator.FrameText.Should().Be("0A 00 00 00 00 00");
        simulator.Values[0].Text = "08";
        simulator.FrameText.Should().Be("08 00 00 00 00 00");
        simulator.Values[0].HasError.Should().BeFalse();
    }

    [Fact]
    public async Task The_CAN_ID_is_looked_up_again_when_a_COB_ID_changes()
    {
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Drive("drive.eds"));
        simulator.FrameText = "205#010000000000";
        simulator.FrameNote.Should().Be("CAN-ID 0x205 belongs to RPDO 1 of node 5.");

        Type(harness.Document, 0x1400, 1, "0x350");
        simulator.FrameNote.Should().Be("No PDO of this file has CAN-ID 0x205. The frame is read as RPDO 1.");
        (simulator.FrameText, simulator.Values[0].Text).Should().Be(("205#010000000000", "1"));

        // Now it is that of another PDO.
        Type(harness.Document, 0x1800, 1, "0x205");
        simulator.SelectedPdo!.Title.Should().Be("TPDO 1");
        simulator.FrameNote.Should().StartWith("CAN-ID 0x205 belongs to TPDO 1.");
        simulator.FrameText.Should().Be("205#010000000000");

        harness.Document.Undo();
        harness.Document.Undo();
        simulator.SelectedPdo.Title.Should().Be("RPDO 1");
        simulator.FrameNote.Should().Be("CAN-ID 0x205 belongs to RPDO 1 of node 5.");
    }

    // The valve with scaled values, in a folder of its own.
    private string Valve(string name, params (string Old, string New)[] changes)
    {
        string text = File.ReadAllText(Harness.TestFile("pressure-valve.xdd"));
        foreach ((string old, string @new) in changes)
        {
            text.Should().Contain(old);
            text = text.Replace(old, @new, StringComparison.Ordinal);
        }

        string path = Path.Join(_folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public async Task An_XDD_gives_scaled_values_with_their_unit()
    {
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Valve("valve.xdd"), "TPDO 1");

        simulator.FrameText = "FA 00 62 02 C4 09 01 00";

        simulator.Values.Select(v => (v.Text, v.HasScaled, v.Scaled, v.Unit, v.HasPlainUnit)).Should().Equal(
            ("250", true, "25", "bar", false), ("610", true, "21", "°C", false), ("2500", false, "", "milliseconds", true), ("1", false, "", "", false));
        simulator.Values[1].ScalingHint.Should().Be("Scaling in the file: (raw value + -400) × 0.1");
        simulator.Values[2].ScalingHint.Should().Contain("0.001", "it is not calculated with");
        simulator.Values[0].ScaledLabel.Should().Contain("Pressure").And.Contain("bar");
        simulator.Values[0].ToString().Should().Contain("25 bar");
        simulator.Values[2].ToString().Should().Contain("2500 milliseconds");

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");
        simulator.Values[2].Unit.Should().Be("Millisekunden");
    }

    [Fact]
    public async Task A_scaled_value_that_is_typed_gives_the_frame()
    {
        (Harness harness, PdoSimulatorViewModel simulator) = await OpenAsync(Valve("valve.xdd"), "TPDO 1");
        PdoValueViewModel pressure = simulator.Values[0];

        pressure.Scaled = "25,04";

        simulator.FrameText.Should().StartWith("FA 00");
        (pressure.Text, pressure.Scaled).Should().Be(("250", "25,04"), "what is being typed stays as it is");
        pressure.ScalingNote.Should().EndWith(": 25 bar");
        pressure.HasScalingNote.Should().BeTrue();

        pressure.Scaled = "9000";
        pressure.Error.Should().Be("The number does not fit into 16 bits of type UNSIGNED16.");
        pressure.ScaledHelp.Should().Be(pressure.Error);
        pressure.HasScalingNote.Should().BeFalse();
        pressure.Text.Should().Be("250");
        pressure.Scaled = "x";
        pressure.Error.Should().Be(harness.Localizer["Sim_NotANumber"]);

        pressure.Text = "300";
        (pressure.Scaled, pressure.Error, pressure.ScaledHelp).Should().Be(("30", "", pressure.ScalingHint));

        // A frame that ends before the object has no value of either kind.
        simulator.FrameText = "01";
        (pressure.Text, pressure.Scaled).Should().Be(("", ""));
        pressure.Scaled = "1";
        simulator.FrameText.Should().Be("0A 00");
    }

    [Fact]
    public async Task A_scaling_that_cannot_be_read_is_said_so()
    {
        (_, PdoSimulatorViewModel simulator) = await OpenAsync(
            Valve("valve.xdd", ("offset=\"-400\" multiplier=\"0.1\"", "offset=\"few\""), ("access=\"read\" multiplier=\"0.1\"", "access=\"read\" multiplier=\"tenth\"")), "TPDO 1");

        simulator.Values[0].HasScaled.Should().BeFalse();
        simulator.Values[0].ScalingNote.Should().Contain("“–”").And.Contain("“tenth”");
        simulator.Values[1].ScalingNote.Should().Contain("“few”").And.Contain("“–”");
        simulator.Values[0].Scaled = "1";
        simulator.FrameText.Should().Be("00 00 00 00 00 00 00 00");
    }

    [Fact]
    public async Task An_EDS_gives_scaled_values_where_its_profile_has_unit_and_prefix()
    {
        (_, PdoSimulatorViewModel simulator) = await OpenAsync(Harness.TestFile("flow-valve.eds"), "TPDO 1");

        simulator.FrameText = "10 27 C4 09 00 40";

        simulator.Values.Select(v => (v.Text, v.HasScaled, v.Scaled, v.Unit)).Should().Equal(
            ("10000", true, "10", "bar"), ("2500", true, "2.5", "l/min"), ("16384", false, "", ""));
        simulator.Values[0].ScalingHint.Should().EndWith("Unit and prefix come from 0x6381:02, 0x6381:03");

        simulator.Values[1].Scaled = "3,2";
        simulator.FrameText.Should().Be("10 27 80 0C 00 40");
    }

    [Fact]
    public async Task A_scaling_without_a_unit_and_a_unit_with_a_multiplier_that_is_no_number()
    {
        (_, PdoSimulatorViewModel simulator) = await OpenAsync(
            Valve("valve.xdd", ("\n      <unit multiplier=\"1\"><label lang=\"en\">bar</label></unit>", ""), ("<unit multiplier=\"0.001\">", "<unit multiplier=\"milli\">"), ("<unit multiplier=\"1\"><label lang=\"en\">°C", "<unit multiplier=\"\"><label lang=\"en\">°C")), "TPDO 1");

        simulator.Values[0].Scaled = "2.55";

        simulator.Values[0].ScalingNote.Should().EndWith(": 2.6");
        simulator.Values[0].ScalingHint.Should().NotContain("\n");
        simulator.Values[2].ScalingHint.Should().Contain("milli");
    }

    [Fact]
    public async Task Another_multiplier_in_the_other_version_is_found()
    {
        (_, PdoSimulatorViewModel simulator) = await OpenAsync(Valve("valve.xdd"), "TPDO 1");
        simulator.Sources.Add(new CompareSourceViewModel(Valve("next.xdd", ("access=\"read\" multiplier=\"0.1\"", "access=\"read\" multiplier=\"0.01\"")), new DeviceDocumentService()));
        simulator.SelectedSource = simulator.Sources[^1];
        await simulator.Comparing;
        simulator.FindCounterexampleCommand.CanExecute(null).Should().BeTrue();

        simulator.FrameText = "FA 00 62 02 C4 09 01 00";

        simulator.FrameDiffers.Should().BeTrue();
        simulator.Values.Select(v => (v.Other, v.Differs)).Should().Equal(
            ("250 (2.5 bar)", true), ("610 (21 °C)", false), ("2500 milliseconds", false), ("1", false));
    }

    [Fact]
    public async Task A_REAL_too_large_to_be_scaled_shows_its_raw_value_only()
    {
        // The pressure becomes a REAL32, and the last two objects leave the PDO to make room.
        string path = Valve(
            "valve.xdd", ("<UINT/>\n      <unit multiplier=\"1\">", "<REAL/>\n      <unit multiplier=\"1\">"), ("0x20000010", "0x20000020"),
            ("defaultValue=\"4\"", "defaultValue=\"2\""));
        (_, PdoSimulatorViewModel simulator) = await OpenAsync(path, "TPDO 1");
        simulator.Sources.Add(new CompareSourceViewModel(path, new DeviceDocumentService()));
        simulator.SelectedSource = simulator.Sources[^1];
        await simulator.Comparing;

        simulator.Values[0].Text = "1E+30";

        (simulator.Values[0].Scaled, simulator.Values[0].Other).Should().Be(("", "1E+30"));
        simulator.Values[0].ScaledPlaceholder.Should().Be("not scalable");
        simulator.FrameText = "01";
        simulator.Values[0].ScaledPlaceholder.Should().Be("not in the frame");
    }
}

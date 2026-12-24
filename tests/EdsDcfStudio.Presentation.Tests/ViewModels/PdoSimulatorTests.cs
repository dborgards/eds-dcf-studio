using EdsDcfStudio.Core.Mapping;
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
        harness.Document.CanSimulatePdo.Should().BeTrue();
        harness.Document.GoTo(0x1A00, 1);

        harness.Document.SimulatePdo();

        harness.Document.Pdos!.Simulator!.SelectedPdo!.Title.Should().Be("TPDO 1");

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        harness.Document.CanSimulatePdo.Should().BeFalse();
        harness.Document.SimulatePdo();
        harness.Document.Pdos!.Simulator.Should().BeNull();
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
    public async Task Every_reason_to_refuse_a_frame_has_a_text()
    {
        (Harness harness, _) = await OpenAsync(Drive("drive.eds"));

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
}

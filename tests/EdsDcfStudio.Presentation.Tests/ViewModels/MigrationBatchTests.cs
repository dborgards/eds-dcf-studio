using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>Several configurations at once, and configurations in XML.</summary>
public sealed class MigrationBatchTests : IDisposable
{
    private const string Old = "valve-1.0.eds", New = "valve-2.0.eds", Dcf = "machine-4711.dcf";

    private readonly TempFiles _files = new();
    private readonly ScriptedDocuments _documents = new();
    private readonly Harness _harness;

    public MigrationBatchTests() => _harness = new Harness(documents: _documents, reportTo: Overview);

    private string Overview => Path.Join(_files.Directory, "overview.md");

    public void Dispose() => _files.Dispose();

    private MigrationViewModel Migration => _harness.Main.Migration;

    private string Take(string name, string? from = null, Func<string, string>? change = null)
    {
        string path = Path.Join(_files.Directory, name), text = File.ReadAllText(Harness.TestFile(from ?? name));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, change?.Invoke(text) ?? text);
        return path;
    }

    private string Machine(string name, Func<string, string>? change = null) => Take(name, Dcf, change);

    private async Task ChooseAsync(MigrationSideViewModel side, string path)
    {
        _harness.FilePicker.OpenPath = path;
        await side.ChooseFileCommand.ExecuteAsync(null);
        await Migration.Running;
    }

    private async Task AddAsync(params string[] paths)
    {
        _harness.FilePicker.ConfigurationPaths = paths;
        await Migration.AddConfigurationsCommand.ExecuteAsync(null);
    }

    private async Task EnterAsync()
    {
        _harness.Main.SwitchViewCommand.Execute(ShellView.Migration);
        await Migration.Running;
    }

    private async Task StartAsync(params string[] names)
    {
        Take(Old);
        await EnterAsync();
        await ChooseAsync(Migration.NewSheet, Take(New));
        await AddAsync([.. names.Select(n => Machine(n))]);
    }

    private async Task DecideAllAsync()
    {
        Migration.SelectedRows = [.. Migration.Rows];
        Migration.TakeDefaultCommand.Execute(null);
        await Migration.Running;
    }

    private string[] States => [.. Migration.BatchRows.Select(r => r.StateText)];

    [Fact]
    public async Task The_configurations_wait_for_the_new_version()
    {
        await EnterAsync();
        Migration.HasBatch.Should().BeFalse();
        Migration.BatchText.Should().BeEmpty();
        await AddAsync();
        Migration.HasBatch.Should().BeFalse("the dialog was cancelled");
        Migration.CloseBatchCommand.CanExecute(null).Should().BeFalse();
        Migration.CreateBatchReport("1", DateTimeOffset.UnixEpoch).Should().BeNull();

        await AddAsync(Machine("a.dcf"), Take(New));

        _harness.Main.StatusText.Should().Be("valve-2.0.eds was not taken: the format needed here is DCF/XDC.");
        Migration.Configuration.Selected!.Title.Should().Be("a.dcf");
        MigrationBatchRowViewModel row = Migration.BatchRows.Should().ContainSingle().Subject;
        (row.Title, row.NodeId, row.StateText, row.IsOpen, row.IsReady, row.HasProblem).Should().Be(("a.dcf", "–", "Waiting for the new version", false, false, false));
        Migration.SelectedBatchRow.Should().BeSameAs(row);
        _harness.Main.ExportMigrationOverviewCommand.CanExecute(null).Should().BeFalse();
        await _harness.Main.ExportMigrationOverviewCommand.ExecuteAsync(null);
        _harness.FilePicker.SuggestedReportName.Should().BeNull();
        _harness.Main.CloseDocumentCommand.CanExecute(null).Should().BeTrue();

        await ChooseAsync(Migration.NewSheet, Take(New));
        States.Should().Equal("Open decisions: 4");
        row.NodeId.Should().NotBe("–");
        row.ToString().Should().StartWith("a.dcf").And.EndWith("Open decisions: 4");
        Migration.ShareDecisionsCommand.CanExecute(null).Should().BeFalse("there is no other");
        _harness.Main.ExportMigrationOverviewCommand.CanExecute(null).Should().BeTrue();

        _harness.Main.CloseDocumentCommand.Execute(null);
        (Migration.HasBatch, Migration.HasAnySide).Should().Be((false, false));
        Migration.SelectedBatchRow.Should().BeNull();
    }

    [Fact]
    public async Task The_one_that_shows_is_the_first_and_keeps_its_decisions()
    {
        Take(Old);
        await EnterAsync();
        await ChooseAsync(Migration.Configuration, Machine("a.dcf"));
        await ChooseAsync(Migration.NewSheet, Take(New));
        await DecideAllAsync();

        await AddAsync(Machine("b.dcf"), Machine("a.dcf"));

        Migration.BatchRows.Select(r => r.Title).Should().Equal("a.dcf", "b.dcf");
        Migration.SelectedBatchRow!.Title.Should().Be("a.dcf");
        States.Should().Equal("Ready", "Open decisions: 4");
        Migration.BatchText.Should().Be("Files: 2 · ready: 1 · to decide: 1 · not possible: 0");

        Migration.SelectedBatchRow = Migration.BatchRows[1];
        await Migration.Running;
        Migration.Configuration.Selected!.Title.Should().Be("b.dcf");
        Migration.SummaryText.Should().Be("Open decisions: 4");
        Migration.ShareDecisionsCommand.CanExecute(null).Should().BeFalse("nothing is decided here");

        Migration.SelectedBatchRow = Migration.BatchRows[0];
        await Migration.Running;
        Migration.CreateCommand.CanExecute(null).Should().BeTrue();

        // Another configuration that is not in the list shows without a row.
        await ChooseAsync(Migration.Configuration, Machine("c.dcf"));
        Migration.SelectedBatchRow.Should().BeNull();
        Migration.CloseBatchCommand.Execute(null);
        Migration.HasBatch.Should().BeFalse();
        Migration.Configuration.Selected!.Title.Should().Be("c.dcf");
        Migration.HasResult.Should().BeTrue();
    }

    [Fact]
    public async Task Decisions_answer_the_same_questions_in_the_others()
    {
        await StartAsync("a.dcf", "b.dcf");
        await AddAsync(Machine("c.dcf", t => t.Replace("NodeID=5", "NodeID=0", StringComparison.Ordinal)));
        await DecideAllAsync();
        Migration.ShareDecisionsCommand.CanExecute(null).Should().BeTrue();

        Migration.ShareDecisionsCommand.Execute(null);

        _harness.Main.StatusText.Should().Be("Decisions taken over: 4 (files: 1)");
        States.Take(2).Should().Equal("Ready", "Ready");
        Migration.BatchRows[2].HasProblem.Should().BeTrue();

        Migration.ShareDecisionsCommand.Execute(null);
        _harness.Main.StatusText.Should().Be("Decisions taken over: 0 (files: 0)");
    }

    [Fact]
    public async Task A_mapping_that_is_decided_in_part_is_not_split()
    {
        Take(Old);
        await EnterAsync();
        await ChooseAsync(Migration.NewSheet, Take(New, change: t => t.Replace("DefaultValue=0x20060010", "DefaultValue=0x20000010", StringComparison.Ordinal)));
        await AddAsync(Machine("a.dcf"), Machine("b.dcf"));
        await DecideAllAsync();
        MigrationBatchRowViewModel other = Migration.BatchRows[1];
        MigrationItem[] mapping = [.. other.Migration!.Items.Where(i => i.NeedsDecision && i.Mapping == 0x1A00)];
        mapping.Should().HaveCount(2);
        other.Decisions.Add(mapping[0].Source!.Value, (mapping[0], new MigrationDecision(MigrationChoice.Keep)));

        Migration.ShareDecisionsCommand.Execute(null);

        other.StateText.Should().Be("Open decisions: 1");
        other.Decisions[mapping[0].Source!.Value].Decision.Choice.Should().Be(MigrationChoice.Keep);
        other.Decisions.Should().NotContainKey(mapping[1].Source!.Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_rules_hold_for_all_even_when_the_one_that_shows_cannot_be_migrated(bool isShown)
    {
        Take(Old);
        File.WriteAllText(Path.Join(_files.Directory, "valve-2.0.migration.json"), """{ "dcfMigration": 1, "rules": [ { "object": "0x2000:00", "factor": 10 } ] }""");
        await EnterAsync();
        await AddAsync(Machine("a.dcf", t => t.Replace("NodeID=5", "NodeID=0", StringComparison.Ordinal)), Machine("b.dcf"));
        if (!isShown)
        {
            Migration.Configuration.Selected = null;
        }

        await ChooseAsync(Migration.NewSheet, Take(New));

        Migration.HasResult.Should().BeFalse();
        Migration.BatchRows[1].Migration!.Items.Should().Contain(i => i.Rule != null);
        Migration.RulesText.Should().Be("Rules: valve-2.0.migration.json (1)");

        // Without a choice the rows, and the rules they were analyzed with, stay.
        Migration.Configuration.Selected = isShown ? null : Migration.Configuration.Sources[0];
        await Migration.Running;
        Migration.CreateBatchReport("1", DateTimeOffset.UnixEpoch)!.RulesPath.Should().EndWith("valve-2.0.migration.json");
    }

    [Fact]
    public async Task Every_ready_one_is_written_beside_the_old_file()
    {
        await StartAsync("a.dcf", "b.dcf", "c.dcf");
        Migration.CreateBatchCommand.CanExecute(null).Should().BeFalse();
        await DecideAllAsync();
        Migration.CreateBatchCommand.CanExecute(null).Should().BeTrue();
        await Migration.CreateBatchCommand.ExecuteAsync(null);

        _harness.Main.StatusText.Should().Be("New files written: 1 of 3");
        States.Should().Equal("Created as a-migrated.dcf", "Open decisions: 4", "Open decisions: 4");
        Migration.BatchRows[0].IsCreated.Should().BeTrue();
        Migration.CreateBatchCommand.CanExecute(null).Should().BeFalse();
        DeviceDocument made = await new DeviceDocumentService().OpenAsync(Path.Join(_files.Directory, "a-migrated.dcf"), TestContext.Current.CancellationToken);
        made.FileInfo.LastEds.Should().Be(New);
        File.Exists(Path.Join(_files.Directory, "b-migrated.dcf")).Should().BeFalse();

        // One that is there is not replaced; one that cannot be written is named.
        byte[] before = await File.ReadAllBytesAsync(Path.Join(_files.Directory, "a-migrated.dcf"), TestContext.Current.CancellationToken);
        Migration.ShareDecisionsCommand.Execute(null);
        Migration.SelectedRow = Migration.Rows.First(r => r.IsDecided);
        Migration.KeepCommand.Execute(null);
        States[0].Should().Be("Ready");
        _documents.BeforeSave = (_, path) => Path.GetFileName(path) == "a-migrated.dcf"
            ? Task.CompletedTask : throw new DeviceDocumentException(DeviceDocumentError.Unwritable, "The disk is full.");
        await Migration.CreateBatchCommand.ExecuteAsync(null);
        States[0].Should().Be("a-migrated.dcf is there already and was not replaced");
        States[1].Should().Contain("b-migrated.dcf").And.Contain("The disk is full.");
        Migration.BatchText.Should().Be("Files: 3 · ready: 0 · to decide: 0 · not possible: 3");
        (await File.ReadAllBytesAsync(Path.Join(_files.Directory, "a-migrated.dcf"), TestContext.Current.CancellationToken)).Should().Equal(before);

        // Another try reads the files again.
        _documents.BeforeSave = null;
        await EnterAsync();
        _harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        await EnterAsync();
        States.Should().AllBe("Ready");
        Migration.CreateBatchCommand.CanExecute(null).Should().BeTrue();
        await Migration.CreateBatchCommand.ExecuteAsync(null);
        States.Skip(1).Should().Equal("Created as b-migrated.dcf", "Created as c-migrated.dcf");
    }

    [Fact]
    public async Task A_file_that_another_program_makes_meanwhile_is_not_replaced()
    {
        await StartAsync("a.dcf", "b.dcf");
        await DecideAllAsync();
        Migration.ShareDecisionsCommand.Execute(null);
        string taken = Path.Join(_files.Directory, "a-migrated.dcf");
        _documents.BeforeSave = (_, path) => path == taken ? File.WriteAllTextAsync(path, "another program") : Task.CompletedTask;

        await Migration.CreateBatchCommand.ExecuteAsync(null);

        States.Should().Equal("a-migrated.dcf is there already and was not replaced", "Created as b-migrated.dcf");
        (await File.ReadAllTextAsync(taken, TestContext.Current.CancellationToken)).Should().Be("another program");
        File.Exists(taken + ".bak").Should().BeFalse();
    }

    [Fact]
    public async Task What_is_chosen_while_the_files_are_read_is_waited_for()
    {
        await StartAsync("a.dcf", "b.dcf");
        await DecideAllAsync();
        Migration.ShareDecisionsCommand.Execute(null);

        // The first file waits until another one was chosen.
        var chosen = new TaskCompletionSource();
        _documents.AfterRead = _ => chosen.Task;
        Task creating = Migration.CreateBatchCommand.ExecuteAsync(null);
        Migration.IsCreatingBatch.Should().BeTrue();
        Migration.CloseBatchCommand.CanExecute(null).Should().BeFalse();
        Migration.CreateBatchCommand.CanExecute(null).Should().BeFalse();
        Migration.SelectedBatchRow = Migration.BatchRows[1];
        chosen.SetResult();
        await creating;

        States.Should().Equal("Created as a-migrated.dcf", "Created as b-migrated.dcf");
        Migration.IsCreatingBatch.Should().BeFalse();
    }

    [Fact]
    public async Task A_newer_run_takes_over_from_one_that_is_at_the_list()
    {
        await StartAsync("a.dcf", "b.dcf");
        var reached = new TaskCompletionSource();
        var chosen = new TaskCompletionSource();
        _documents.AfterRead = path =>
        {
            if (path.EndsWith("b.dcf", StringComparison.Ordinal))
            {
                reached.TrySetResult();
                return chosen.Task;
            }

            return Task.CompletedTask;
        };
        _harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        _harness.Main.SwitchViewCommand.Execute(ShellView.Migration);
        Task first = Migration.Running;
        await reached.Task;

        Migration.SelectedBatchRow = Migration.BatchRows[1];
        chosen.SetResult();
        await first;
        await Migration.Running;

        Migration.SelectedBatchRow!.Title.Should().Be("b.dcf");
        States.Should().Equal("Open decisions: 4", "Open decisions: 4");
    }

    [Fact]
    public async Task A_run_that_was_overtaken_leaves_the_rules_alone()
    {
        Take(Old);
        File.WriteAllText(Path.Join(_files.Directory, "valve-2.0.migration.json"), """{ "dcfMigration": 1, "rules": [ { "object": "0x2000:00", "factor": 10 } ] }""");
        await EnterAsync();
        await AddAsync(Machine("a.dcf"), Machine("b.dcf"));

        // The first read is for the configuration that shows, the second for the list.
        int reads = 0;
        var reached = new TaskCompletionSource();
        var chosen = new TaskCompletionSource();
        _documents.AfterRead = path =>
        {
            if (path.EndsWith(New, StringComparison.Ordinal) && ++reads == 2)
            {
                reached.SetResult();
                return chosen.Task;
            }

            return Task.CompletedTask;
        };
        _harness.FilePicker.OpenPath = Take(New);
        await Migration.NewSheet.ChooseFileCommand.ExecuteAsync(null);
        Task first = Migration.Running;
        await reached.Task;

        await ChooseAsync(Migration.NewSheet, Take("valve-2.1.eds", New));
        string rules = Migration.RulesText;
        chosen.SetResult();
        await first;

        rules.Should().NotContain("valve-2.0");
        Migration.RulesText.Should().Be(rules);
        Migration.RulesPath.Should().BeNull();
        Migration.BatchRows.Should().OnlyContain(r => r.Migration!.Items.All(i => i.Rule == null));
    }

    [Fact]
    public async Task Without_the_old_version_the_list_works_too()
    {
        await EnterAsync();
        await ChooseAsync(Migration.NewSheet, Take(New));
        await AddAsync(Machine("a.dcf"), Machine("b.dcf"));

        Migration.OldSheet.Selected.Should().BeNull();
        States.Should().OnlyContain(s => s.StartsWith("Open decisions", StringComparison.Ordinal));

        // A list that loses its row hands an empty choice back; that chooses nothing.
        Migration.SelectedBatchRow = null;
        Migration.Configuration.Selected!.Title.Should().Be("a.dcf");
        Migration.Configuration.Selected = null;
        await Migration.Running;
        Migration.SelectedBatchRow.Should().BeNull();
        Migration.HasResult.Should().BeFalse();
        Migration.ShareDecisionsCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task A_configuration_that_was_never_saved_is_not_in_the_list()
    {
        await StartAsync("a.dcf");
        await DecideAllAsync();
        Migration.CreateCommand.Execute(null);
        DocumentViewModel made = _harness.Document;
        await EnterAsync();

        Migration.Configuration.Selected = Migration.Configuration.Sources.Single(s => ReferenceEquals(s.Document, made));
        await Migration.Running;

        Migration.SelectedBatchRow.Should().BeNull();
        States.Should().Equal("Ready");
    }

    [Fact]
    public async Task Files_that_cannot_be_migrated_say_why()
    {
        await StartAsync("a.dcf");
        string xdc = Path.Join(_files.Directory, "b.xdc");
        var service = new DeviceDocumentService();
        DeviceDocument xdd = await service.OpenAsync(Take("convert-device.xdd"), TestContext.Current.CancellationToken);
        await service.SaveAsync(service.CreateConfiguration(xdd, new DcfOptions(5, 250)), xdc, TestContext.Current.CancellationToken);
        string gone = Machine("gone.dcf");
        await AddAsync(xdc, gone, Machine("broken/d.dcf"));
        File.Delete(gone);
        File.WriteAllText(Path.Join(_files.Directory, "broken", Old), "nothing");
        await DecideAllAsync();
        await Migration.CreateBatchCommand.ExecuteAsync(null);

        States[0].Should().Be("Created as a-migrated.dcf");
        States[1].Should().Be("b.xdc cannot be migrated with these files: a DCF goes with EDS files, an XDC with XDD files.");
        States[2].Should().Contain("gone.dcf");
        States[3].Should().Contain(Old);

        await _harness.Main.ExportMigrationOverviewCommand.ExecuteAsync(null);
        _harness.FilePicker.SuggestedReportName.Should().Be("valve-2.0-migrations");
        string report = File.ReadAllText(Overview);
        report.Should().Contain("# Migration of 4 configurations to valve-2.0.eds").And.Contain("Created as a-migrated.dcf")
            .And.Contain("The format does not go with that of the old or new version").And.Contain("gone.dcf cannot be read").And.Contain($"{Old} cannot be read");

        // The new version itself, and then the rules, cannot be read.
        File.WriteAllText(Path.Join(_files.Directory, "valve-2.0.migration.json"), "{");
        _harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        await EnterAsync();
        States.Should().OnlyContain(s => s.StartsWith("The rules in valve-2.0.migration.json cannot be used", StringComparison.Ordinal));
        File.Delete(Path.Join(_files.Directory, New));
        _harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        await EnterAsync();
        States.Should().OnlyContain(s => s.Contains(New));
        _harness.Settings.SelectedLanguage = _harness.Settings.Languages.Single(l => l.Tag == "de");
        States.Should().OnlyContain(s => s.Contains(New));
        Migration.BatchText.Should().Be("Dateien: 4 · bereit: 0 · zu entscheiden: 0 · nicht möglich: 4");
    }

    [Fact]
    public async Task An_overview_without_a_place_is_not_written()
    {
        var harness = new Harness();
        harness.Main.SwitchViewCommand.Execute(ShellView.Migration);
        harness.FilePicker.ConfigurationPaths = [Machine("a.dcf")];
        await harness.Main.Migration.AddConfigurationsCommand.ExecuteAsync(null);
        harness.FilePicker.OpenPath = Take(New);
        await harness.Main.Migration.NewSheet.ChooseFileCommand.ExecuteAsync(null);
        await harness.Main.Migration.Running;

        await harness.Main.ExportMigrationOverviewCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedReportName.Should().Be("valve-2.0-migrations");
        harness.Main.StatusText.Should().NotContain("Report written");
    }

    [Fact]
    public async Task One_without_a_node_ID_is_named_in_the_overview()
    {
        await StartAsync("a.dcf");
        await ChooseAsync(Migration.OldSheet, Take("chosen.eds", Old));
        await AddAsync(Machine("b.dcf", t => t.Replace("NodeID=5", "NodeID=0", StringComparison.Ordinal)), Machine("c.dcf"));

        States[1].Should().Be("b.dcf cannot be migrated: it has no node-ID from 1 to 127.");
        States[2].Should().Be("Open decisions: 4");
        Migration.CreateBatchReport("1", DateTimeOffset.UnixEpoch)!.Files[1].Problem.Should().Be("No node-ID from 1 to 127");
    }

    [Fact]
    public async Task An_XDC_goes_with_XDD_files_only()
    {
        var service = new DeviceDocumentService();
        DeviceDocument xdd = await service.OpenAsync(Take("device.xdd", "convert-device.xdd"), TestContext.Current.CancellationToken);
        string xdc = Path.Join(_files.Directory, "device.xdc");
        await service.SaveAsync(service.CreateConfiguration(xdd, new DcfOptions(5, 250)), xdc, TestContext.Current.CancellationToken);
        await _harness.Main.OpenFileAsync(xdc);
        _harness.Main.MigrateDcfCommand.CanExecute(null).Should().BeTrue();
        _harness.Main.MigrateDcfCommand.Execute(null);

        await ChooseAsync(Migration.NewSheet, Take(New));
        Migration.ErrorText.Should().Be("device.xdc cannot be migrated with these files: a DCF goes with EDS files, an XDC with XDD files.");

        await ChooseAsync(Migration.NewSheet, Take("device-2.xdd", "convert-device.xdd"));
        Migration.ErrorText.Should().BeEmpty();
        Migration.OldSheet.Selected!.Title.Should().Be("device.xdd");
        Migration.CreateCommand.Execute(null);
        _harness.Main.ActiveDocument!.Document.FileName.Should().Be("device-migrated.xdc");

        // The new version took the place of the old one: that file says nothing about the old one.
        Migration.Clear();
        await ChooseAsync(Migration.Configuration, xdc);
        await ChooseAsync(Migration.NewSheet, Path.Join(_files.Directory, "device.xdd"));
        Migration.OldSheet.Selected.Should().BeNull();
        Migration.NoteText.Should().StartWith("Without the old EDS or XDD");

        await ChooseAsync(Migration.OldSheet, Take(Old));
        Migration.HasError.Should().BeTrue("the old version is an EDS");
    }

    [Fact]
    public async Task Nothing_is_decided_while_the_next_configuration_is_read()
    {
        await StartAsync("a.dcf", "b.dcf");
        MigrationRowViewModel shown = Migration.Rows.First(r => r.Item.NeedsDecision && r.Item.CanKeep);
        Migration.SelectedRow = shown;
        Migration.KeepCommand.CanExecute(null).Should().BeTrue();

        // The rows of a.dcf show until b.dcf is read.
        var read = new TaskCompletionSource();
        _documents.AfterRead = _ => read.Task;
        Migration.SelectedBatchRow = Migration.BatchRows[1];

        Migration.IsRunning.Should().BeTrue();
        (Migration.KeepCommand.CanExecute(null), Migration.TakeDefaultCommand.CanExecute(null), Migration.TakeOtherCommand.CanExecute(null))
            .Should().Be((false, false, false));
        read.SetResult();
        await Migration.Running;

        Migration.BatchRows[1].Decisions.Should().BeEmpty();
        Migration.SelectedRow = Migration.Rows.First(r => r.Item.NeedsDecision && r.Item.CanKeep);
        Migration.KeepCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task A_row_tells_a_signature_that_cannot_be_calculated()
    {
        Take("safety-encoder.eds");
        await EnterAsync();
        await ChooseAsync(Migration.NewSheet, Take("new.eds", "safety-encoder.eds", MigrationTests.WithoutCycleTime));
        await AddAsync(Take("safety-encoder.dcf"));
        await DecideAllAsync();

        States.Should().Equal("Ready These signatures cannot be calculated: 0x13FF:01 (0x1301:02).");
    }
}

using System.Text;
using System.Text.Json;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class FolderSummaryTests : IDisposable
{
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }


    private static readonly DateTimeOffset Now = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);

    private readonly string _root = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    // A folder with the sample files: two with findings (one is the sample node without its names), clean ones, and a malformed XDD.
    private string MakeFolder(string name, params string[] testFiles)
    {
        string folder = Path.Join(_root, name);
        Directory.CreateDirectory(folder);
        foreach (string testFile in testFiles)
        {
            Copy(folder, testFile, testFile);
        }

        return folder;
    }

    private static void Copy(string folder, string testFile, string relativePath)
    {
        string target = Path.Join(folder, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(Harness.TestFile(testFile), target);
    }

    private static void WriteBrokenNode(string folder, string relativePath)
    {
        string target = Path.Join(folder, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllLines(
            target,
            File.ReadLines(Harness.TestFile("sample-node.dcf"))
                .Where(l => !l.StartsWith("VendorName=", StringComparison.Ordinal) && !l.StartsWith("ProductName=", StringComparison.Ordinal)));
    }

    private string MixedFolder()
    {
        string folder = MakeFolder("mixed", "sample-device.eds", "sample-nodeid.dcf", "malformed.xdd");
        WriteBrokenNode(folder, "sub/broken-node.dcf");
        return folder;
    }

    private static async Task<Harness> ValidatedAsync(string folder, IDeviceDocumentService? documents = null, string? reportTo = null, string? language = null)
    {
        var harness = new Harness(folder: folder, documents: documents, reportTo: reportTo, time: new FixedClock(Now));
        if (language is not null)
        {
            harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == language);
        }

        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);
        return harness;
    }

    [Fact]
    public async Task Validating_a_folder_shows_the_page_with_one_row_for_each_file_and_opens_no_tab()
    {
        string folder = MixedFolder();

        Harness harness = await ValidatedAsync(folder);

        harness.FilePicker.FolderPicks.Should().Be(1);
        harness.Main.IsShowingFolder.Should().BeTrue();
        harness.Main.ShowDocument.Should().BeFalse();
        harness.Main.ShowWelcome.Should().BeFalse();
        harness.Main.SelectedTab.Should().BeNull();
        harness.Main.Documents.Should().BeEmpty("a folder scan never opens the files as tabs");
        FolderSummaryViewModel summary = harness.Main.FolderSummary!;
        summary.State.Should().Be(FolderRunState.Completed);
        summary.FolderPath.Should().Be(folder);
        summary.FolderName.Should().Be("mixed");
        summary.Rows.Select(r => r.RelativePath).Should().Equal("malformed.xdd", "sample-device.eds", "sample-nodeid.dcf", "sub/broken-node.dcf");
        summary.Done.Should().Be(4);
        summary.Total.Should().Be(4);
        summary.ProgressText.Should().Be("Done. Files checked: 4");
        harness.Main.StatusText.Should().StartWith("mixed – files: 4, errors: ");
    }

    [Fact]
    public async Task A_cancelled_folder_dialog_changes_nothing()
    {
        var harness = new Harness(folder: null);

        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);

        harness.FilePicker.FolderPicks.Should().Be(1);
        harness.Main.FolderSummary.Should().BeNull();
        harness.Main.IsShowingFolder.Should().BeFalse();
        harness.Main.ShowWelcome.Should().BeTrue();
    }

    [Fact]
    public async Task The_totals_count_the_files_by_state_and_add_up_the_findings()
    {
        Harness harness = await ValidatedAsync(MixedFolder());
        FolderSummaryViewModel summary = harness.Main.FolderSummary!;

        FolderTotals totals = summary.Totals;
        totals.Files.Should().Be(4);
        totals.UnreadableFiles.Should().Be(1);
        totals.FilesWithErrors.Should().Be(summary.Rows.Count(r => r.Status == FolderFileStatus.Errors)).And.BeGreaterThanOrEqualTo(1);
        totals.FilesWithWarningsOnly.Should().Be(summary.Rows.Count(r => r.Status == FolderFileStatus.WarningsOnly));
        totals.CleanFiles.Should().Be(summary.Rows.Count(r => r.Status == FolderFileStatus.Clean));
        (totals.FilesWithErrors + totals.FilesWithWarningsOnly + totals.CleanFiles + totals.UnreadableFiles).Should().Be(4);
        totals.Errors.Should().Be(summary.Rows.Sum(r => r.ErrorCount));
        totals.Warnings.Should().Be(summary.Rows.Sum(r => r.WarningCount));
        harness.Main.StatusText.Should().Be($"mixed – files: 4, errors: {totals.Errors}, warnings: {totals.Warnings}, network conflicts: {summary.Conflicts.Count}");
        summary.Conflicts.Should().NotBeEmpty();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task A_row_has_the_findings_a_document_tab_shows_for_the_same_file_and_options(bool checkProfile, bool readerDiagnostics)
    {
        string folder = MixedFolder();
        Copy(folder, "sample-node.dcf", "sample-node.dcf");
        Copy(folder, "sample-sections.eds", "sample-sections.eds");
        var harness = new Harness(folder: folder);
        harness.Settings.CheckDeviceProfile = checkProfile;
        harness.Settings.ShowReaderDiagnostics = readerDiagnostics;
        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);
        var documents = new DeviceDocumentService();

        FolderRowViewModel[] rows = [.. harness.Main.FolderSummary!.Rows.Where(r => r.Result.Report is not null)];

        rows.Should().HaveCountGreaterThanOrEqualTo(5);
        foreach (FolderRowViewModel row in rows)
        {
            DeviceDocument document = await documents.OpenAsync(row.FullPath, TestContext.Current.CancellationToken);
            var tab = new DocumentViewModel(document, documents, harness.Localizer, harness.Clipboard, harness.Settings.ValidationOptions);

            row.Result.Report!.Findings.Should().Equal([.. tab.Issues.Select(i => i.ToReportFinding())], row.RelativePath);
            row.ErrorCount.Should().Be(tab.Issues.Count(i => i.IsError));
            row.WarningCount.Should().Be(tab.Issues.Count(i => i.IsWarning));
            row.Result.Report.ProfileCheckRan.Should().Be(checkProfile);
            row.Result.Report.ReaderDiagnosticsRan.Should().Be(document.Format.IsIni() && readerDiagnostics);
        }
    }

    [Fact]
    public async Task The_report_of_a_row_equals_the_report_the_tab_of_that_file_exports()
    {
        string folder = MakeFolder("one", "sample-node.dcf");
        Harness harness = await ValidatedAsync(folder);
        FolderRowViewModel row = harness.Main.FolderSummary!.Rows.Single();

        await harness.Main.FolderSummary.OpenRowCommand.ExecuteAsync(row);

        ValidationReport fromTab = harness.Document.CreateReport(Harness.Info.Version, Now);
        row.Result.Report!.Should().BeEquivalentTo(fromTab, o => o.Excluding(r => r.GeneratedAt));
        row.Result.Report.Findings.Should().Equal(fromTab.Findings);
    }

    [Fact]
    public async Task A_file_with_only_warnings_counts_as_warnings_only()
    {
        string folder = MakeFolder("warnings");
        File.WriteAllText(Path.Join(folder, "template.eds"), ReadTemplate("cia301"));

        Harness harness = await ValidatedAsync(folder);

        FolderRowViewModel row = harness.Main.FolderSummary!.Rows.Single();
        row.Status.Should().Be(FolderFileStatus.WarningsOnly);
        row.StateText.Should().Be("Warnings");
        row.IsWarningState.Should().BeTrue();
        row.IsErrorState.Should().BeFalse();
        harness.Main.FolderSummary.Totals.Should().Be(new FolderTotals(1, 0, 1, 0, 0, 0, row.WarningCount));
    }

    [Fact]
    public async Task A_malformed_file_is_a_row_with_its_reason_and_the_others_still_run()
    {
        Harness harness = await ValidatedAsync(MixedFolder());

        FolderRowViewModel row = harness.Main.FolderSummary!.Rows.Single(r => r.RelativePath == "malformed.xdd");

        row.Status.Should().Be(FolderFileStatus.Unreadable);
        row.StateText.Should().Be("Unreadable");
        row.IsErrorState.Should().BeTrue();
        row.HasReason.Should().BeTrue();
        row.Reason.Should().NotBeNullOrWhiteSpace();
        row.FormatName.Should().Be("XDD");
        row.ProfileText.Should().BeEmpty();
        harness.Main.FolderSummary.Rows.Should().Contain(r => r.RelativePath == "sample-device.eds" && r.Status != FolderFileStatus.Unreadable);
    }

    [Fact]
    public async Task A_row_names_the_declared_profile_and_whether_it_was_checked()
    {
        string folder = MakeFolder("profiles", "sample-device.eds");
        Directory.CreateDirectory(Path.Join(folder, "cia"));
        File.WriteAllText(Path.Join(folder, "cia", "device.eds"), ReadTemplate("cia401"));
        File.WriteAllText(Path.Join(folder, "cia", "generic.eds"), ReadTemplate("cia301"));
        DeviceDocument unknown = DeviceTemplates.All.Single(t => t.Id == "cia301").ReadDocument();
        unknown.ObjectDictionary.Objects[0x1000].DefaultValue = "0x0000019A";
        File.WriteAllText(Path.Join(folder, "cia", "inclinometer.eds"), EdsDcfNet.CanOpenFile.Eds.WriteToString(unknown.DataSheet!));
        File.WriteAllText(Path.Join(folder, "cia", "device.xdd"), EdsDcfNet.CanOpenFile.Xdd.WriteToString(
            new DeviceDocumentService().CreateFromTemplate(DeviceTemplates.All.Single(t => t.Id == "cia401"), new NewDeviceOptions("V", "P")).DataSheet!));
        Harness harness = await ValidatedAsync(folder);

        FolderRowViewModel eds = harness.Main.FolderSummary!.Rows.Single(r => r.RelativePath == "cia/device.eds");

        eds.ProfileText.Should().Be("CiA 401");
        eds.ProfileCheckText.Should().Be("checked");
        FolderRowViewModel xdd = harness.Main.FolderSummary.Rows.Single(r => r.RelativePath == "cia/device.xdd");
        (xdd.ProfileText, xdd.ProfileCheckText).Should().Be(("CiA 401", "checked"));
        harness.Main.FolderSummary.Rows.Single(r => r.RelativePath == "cia/generic.eds").ProfileCheckText.Should().BeEmpty("it declares no profile");
        FolderRowViewModel withoutRules = harness.Main.FolderSummary.Rows.Single(r => r.RelativePath == "cia/inclinometer.eds");
        (withoutRules.ProfileText, withoutRules.ProfileCheckText).Should().Be(("CiA 410", "not checked"));

        harness.Settings.CheckDeviceProfile = false;
        await harness.Main.FolderSummary.ValidateAgainCommand.ExecuteAsync(null);

        harness.Main.FolderSummary.Rows.Single(r => r.RelativePath == "cia/device.eds").ProfileCheckText.Should().Be("not checked");
    }

    private static string ReadTemplate(string id)
        => DeviceTemplates.All.Single(t => t.Id == id).ReadContent();

    [Fact]
    public async Task Cancelling_stops_the_run_and_keeps_the_rows_found_so_far()
    {
        string folder = MakeFolder("cancel", "sample-device.eds", "sample-nodeid.dcf", "sample-nodeid.eds");
        Harness? harness = null;
        var documents = new HookedDocuments((number, _, _) =>
        {
            if (number == 2)
            {
                harness!.Main.FolderSummary!.CancelCommand.CanExecute(null).Should().BeTrue();
                harness.Main.FolderSummary.CancelCommand.Execute(null);
            }

            return Task.CompletedTask;
        });
        harness = new Harness(folder: folder, documents: documents);

        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);

        FolderSummaryViewModel summary = harness.Main.FolderSummary!;
        summary.State.Should().Be(FolderRunState.Cancelled);
        summary.Rows.Select(r => r.RelativePath).Should().Equal("sample-device.eds");
        summary.Done.Should().Be(1);
        summary.Total.Should().Be(3);
        summary.ProgressText.Should().Be("Cancelled: 1 of 3 files checked");
        summary.IsRunning.Should().BeFalse();
        summary.CancelCommand.CanExecute(null).Should().BeFalse();
        summary.ValidateAgainCommand.CanExecute(null).Should().BeTrue();
        harness.Main.StatusText.Should().Be("Validation of cancel cancelled – 1 of 3 files checked");
        documents.Opens.Should().Be(2, "the third file is never touched");
    }

    [Fact]
    public async Task Progress_is_reported_while_the_files_are_validated()
    {
        string folder = MakeFolder("progress", "sample-device.eds", "sample-nodeid.dcf", "sample-nodeid.eds");
        Harness? harness = null;
        var seen = new List<(int Number, FolderRunState State, int Done, int Total, bool Indeterminate, string Text)>();
        var documents = new HookedDocuments((number, _, _) =>
        {
            FolderSummaryViewModel summary = harness!.Main.FolderSummary!;
            seen.Add((number, summary.State, summary.Done, summary.Total, summary.IsIndeterminate, summary.ProgressText));
            return Task.CompletedTask;
        });
        harness = new Harness(folder: folder, documents: documents);

        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);

        seen.Should().Equal(
            (1, FolderRunState.Validating, 0, 3, false, "Validating: 0 of 3"),
            (2, FolderRunState.Validating, 1, 3, false, "Validating: 1 of 3"),
            (3, FolderRunState.Validating, 2, 3, false, "Validating: 2 of 3"));
        harness.Main.FolderSummary!.Done.Should().Be(3);
        harness.Main.FolderSummary.ProgressMaximum.Should().Be(3);
    }

    [Fact]
    public async Task A_second_run_replaces_the_first_and_validating_again_scans_the_folder_again()
    {
        string first = MakeFolder("first", "sample-device.eds", "sample-nodeid.dcf");
        string second = MakeFolder("second", "sample-nodeid.eds");
        Harness harness = await ValidatedAsync(first);
        FolderSummaryViewModel firstSummary = harness.Main.FolderSummary!;

        await harness.Main.ValidateFolderAsync(second);

        harness.Main.FolderSummary.Should().NotBeSameAs(firstSummary);
        harness.Main.FolderSummary!.FolderName.Should().Be("second");
        harness.Main.FolderSummary.Rows.Select(r => r.RelativePath).Should().Equal("sample-nodeid.eds");

        Copy(second, "sample-device.eds", "added.eds");
        await harness.Main.FolderSummary.ValidateAgainCommand.ExecuteAsync(null);

        harness.Main.FolderSummary.Rows.Select(r => r.RelativePath).Should().Equal("added.eds", "sample-nodeid.eds");
        harness.Main.FolderSummary.Done.Should().Be(2);
    }

    [Fact]
    public async Task Validating_another_folder_while_one_runs_cancels_it_and_only_the_new_one_speaks()
    {
        string slow = MakeFolder("slow", "sample-device.eds", "sample-nodeid.dcf");
        string fast = MakeFolder("fast", "sample-nodeid.eds");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var documents = new HookedDocuments(async (_, path, _) =>
        {
            if (path.StartsWith(slow, StringComparison.Ordinal))
            {
                entered.TrySetResult();
                await release.Task;
            }
        });
        var harness = new Harness(documents: documents);

        Task slowRun = harness.Main.ValidateFolderAsync(slow);
        await entered.Task.WaitAsync(TestContext.Current.CancellationToken);
        FolderSummaryViewModel replaced = harness.Main.FolderSummary!;
        replaced.IsRunning.Should().BeTrue();
        harness.Main.Palette.Open();
        harness.Main.Palette.Query = "validate folder";
        harness.Main.Palette.Results.Select(r => r.Title).Should().NotContain("Validate folder again", "there is a folder, it is being validated");
        harness.Main.Palette.Close();

        await harness.Main.ValidateFolderAsync(fast);
        release.SetResult();
        await slowRun;

        replaced.State.Should().Be(FolderRunState.Cancelled);
        harness.Main.FolderSummary.Should().NotBeSameAs(replaced);
        harness.Main.FolderSummary!.FolderName.Should().Be("fast");
        harness.Main.FolderSummary.State.Should().Be(FolderRunState.Completed);
        harness.Main.StatusText.Should().StartWith("fast – files: 1");
    }

    [Fact]
    public async Task Activating_a_row_opens_the_file_as_a_normal_tab_in_front_and_the_summary_stays_as_it_is()
    {
        Harness harness = await ValidatedAsync(MixedFolder());
        FolderSummaryViewModel summary = harness.Main.FolderSummary!;
        FolderRowViewModel row = summary.Rows.Single(r => r.RelativePath == "sample-device.eds");

        await summary.OpenRowCommand.ExecuteAsync(row);

        harness.Main.Documents.Should().ContainSingle().Which.Title.Should().Be("sample-device.eds");
        harness.Main.ActiveDocument!.Document.FilePath.Should().Be(row.FullPath);
        harness.Main.ActiveView.Should().Be(ShellView.Documents, "opening a file from a row switches to the documents");
        harness.Main.IsShowingFolder.Should().BeFalse();
        harness.Main.ShowDocument.Should().BeTrue();
        harness.Main.FolderSummary.Should().BeSameAs(summary);

        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);

        harness.Main.IsShowingFolder.Should().BeTrue();
        harness.Main.ShowDocument.Should().BeFalse();
        harness.Main.SelectedTab.Should().BeSameAs(harness.Main.Documents[0], "the tab in front is kept while the folder view shows");
        harness.Main.FolderSummary.Should().BeSameAs(summary);

        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);

        harness.Main.IsShowingFolder.Should().BeFalse();
        harness.Main.ShowDocument.Should().BeTrue();
    }

    [Fact]
    public async Task The_open_command_works_on_the_chosen_row_and_a_file_that_is_open_already_just_comes_to_the_front()
    {
        Harness harness = await ValidatedAsync(MakeFolder("two", "sample-device.eds", "sample-nodeid.dcf"));
        FolderSummaryViewModel summary = harness.Main.FolderSummary!;

        summary.SelectedRow = summary.Rows[1];
        await summary.OpenRowCommand.ExecuteAsync(null);
        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);
        await summary.OpenRowCommand.ExecuteAsync(summary.Rows[1]);

        harness.Main.Documents.Should().ContainSingle().Which.Title.Should().Be("sample-nodeid.dcf");
    }

    [Fact]
    public async Task The_filter_shows_only_files_with_findings_and_back()
    {
        Harness harness = await ValidatedAsync(MixedFolder());
        FolderSummaryViewModel summary = harness.Main.FolderSummary!;
        string[] all = [.. summary.Rows.Select(r => r.RelativePath)];
        string[] withFindings = [.. summary.Rows.Where(r => r.HasFindings).Select(r => r.RelativePath)];
        withFindings.Should().Contain("malformed.xdd").And.Contain("sub/broken-node.dcf");

        summary.OnlyWithFindings = true;

        summary.Rows.Select(r => r.RelativePath).Should().Equal(withFindings);
        summary.Totals.Files.Should().Be(all.Length, "the totals are those of the run, not of the filter");

        summary.OnlyWithFindings = false;

        summary.Rows.Select(r => r.RelativePath).Should().Equal(all);
    }

    [Fact]
    public async Task The_filter_also_applies_to_rows_that_arrive_while_it_is_on()
    {
        string folder = MakeFolder("late", "sample-device.eds", "malformed.xdd", "sample-nodeid.dcf");
        Harness? harness = null;
        var documents = new HookedDocuments((number, _, _) =>
        {
            if (number == 1)
            {
                harness!.Main.FolderSummary!.OnlyWithFindings = true;
            }

            return Task.CompletedTask;
        });
        harness = new Harness(folder: folder, documents: documents);

        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);

        FolderSummaryViewModel summary = harness.Main.FolderSummary!;
        summary.Rows.Should().OnlyContain(r => r.HasFindings);
        summary.Totals.Files.Should().Be(3);
    }

    [Fact]
    public async Task A_filter_that_leaves_nothing_says_so_and_an_empty_folder_says_that()
    {
        string clean = MakeFolder("clean", "sample-device.eds");
        Harness harness = await ValidatedAsync(clean);
        FolderSummaryViewModel summary = harness.Main.FolderSummary!;
        summary.Rows.Single().Status.Should().Be(FolderFileStatus.Clean);

        summary.OnlyWithFindings = true;

        summary.Rows.Should().BeEmpty();
        summary.ShowNoMatches.Should().BeTrue();
        summary.ShowEmpty.Should().BeFalse();

        string empty = MakeFolder("empty");
        await harness.Main.ValidateFolderAsync(empty);

        harness.Main.FolderSummary!.ShowEmpty.Should().BeTrue();
        harness.Main.FolderSummary.State.Should().Be(FolderRunState.Completed);
    }

    [Fact]
    public async Task A_folder_that_cannot_be_read_is_reported_and_cannot_be_exported()
    {
        var harness = new Harness();

        await harness.Main.ValidateFolderAsync(Path.Join(_root, "missing"));

        FolderSummaryViewModel summary = harness.Main.FolderSummary!;
        summary.State.Should().Be(FolderRunState.Failed);
        summary.ProgressText.Should().StartWith("The folder cannot be read: ");
        harness.Main.StatusText.Should().StartWith("Folder missing cannot be read: ");
        harness.Main.ExportFolderReportCommand.CanExecute(null).Should().BeFalse();
        summary.ValidateAgainCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task Closing_the_page_ends_the_summary_and_the_folder_view_stays_in_front_with_its_empty_state()
    {
        Harness harness = await ValidatedAsync(MixedFolder());

        harness.Main.CloseDocumentCommand.CanExecute(null).Should().BeTrue();
        harness.Main.CloseDocumentCommand.Execute(null);

        harness.Main.FolderSummary.Should().BeNull();
        harness.Main.IsShowingFolder.Should().BeTrue("the user is in that view");
        harness.Main.ShowFolderEmpty.Should().BeTrue();
        harness.Main.ShowFolderPage.Should().BeFalse();
        harness.Main.ShowWelcome.Should().BeFalse();
        harness.Main.CloseDocumentCommand.CanExecute(null).Should().BeFalse("there is nothing to close on the empty state");
        harness.Main.ExportFolderReportCommand.CanExecute(null).Should().BeFalse();

        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);

        harness.Main.ShowWelcome.Should().BeTrue();
    }

    [Fact]
    public async Task Closing_the_page_during_a_run_says_that_the_validation_was_cancelled()
    {
        string folder = MakeFolder("closing", "sample-device.eds", "sample-nodeid.dcf", "sample-nodeid.eds");
        Harness? harness = null;
        var documents = new HookedDocuments((number, _, _) =>
        {
            if (number == 2)
            {
                harness!.Main.CloseDocumentCommand.Execute(null);
            }

            return Task.CompletedTask;
        });
        harness = new Harness(folder: folder, documents: documents);

        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);

        harness.Main.FolderSummary.Should().BeNull();
        harness.Main.StatusText.Should().Be("Validation of closing cancelled – 1 of 3 files checked");
        documents.Opens.Should().Be(2, "the third file is never touched");
    }

    [Fact]
    public async Task The_New_page_in_progress_survives_a_visit_to_the_folder_view()
    {
        Harness harness = await ValidatedAsync(MixedFolder());
        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        harness.Main.NewCommand.Execute(null);
        harness.Main.ShowNewPage.Should().BeTrue();

        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);

        harness.Main.IsCreating.Should().BeTrue("the New page belongs to the documents view and stays as it is");
        harness.Main.ShowNewPage.Should().BeFalse();
        harness.Main.ShowFolderPage.Should().BeTrue();

        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);

        harness.Main.ShowNewPage.Should().BeTrue();
        harness.Main.ShowFolderPage.Should().BeFalse();
    }

    [Fact]
    public async Task The_texts_follow_the_language()
    {
        Harness harness = await ValidatedAsync(MixedFolder());
        FolderSummaryViewModel summary = harness.Main.FolderSummary!;
        summary.Rows.Single(r => r.RelativePath == "malformed.xdd").StateText.Should().Be("Unreadable");

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");

        summary.ProgressText.Should().Be("Fertig. Geprüfte Dateien: 4");
        summary.Rows.Single(r => r.RelativePath == "malformed.xdd").StateText.Should().Be("Nicht lesbar");
        harness.Main.StatusText.Should().Contain("Dateien: 4");
    }

    [Fact]
    public async Task The_palette_offers_the_folder_commands_when_they_can_run()
    {
        var harness = new Harness(folder: MixedFolder());
        harness.Main.Palette.Open();
        harness.Main.Palette.Results.Select(r => r.Title).Should().Contain("Validate folder…")
            .And.NotContain("Export folder report…").And.NotContain("Validate folder again");

        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);
        harness.Main.Palette.Close();
        harness.Main.Palette.Open();

        harness.Main.Palette.Results.Select(r => r.Title).Should().Contain(["Validate folder…", "Export folder report…", "Validate folder again", "Go to documents"])
            .And.NotContain("Go to folder validation", "the folder view is in front");
        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        harness.Main.Palette.Query = "folder report";
        harness.Main.Palette.Results.Should().ContainSingle().Which.IsAvailable.Should().BeTrue("the folder report does not need its view");
    }

    [Theory]
    [InlineData("folder.html", "<!DOCTYPE html>")]
    [InlineData("folder.md", "# Validation report: folder mixed")]
    [InlineData("folder.sarif", "\"originalUriBaseIds\"")]
    [InlineData("folder.json", "\"kind\": \"folder\"")]
    public async Task The_summary_is_exported_as_one_file_in_the_format_of_the_extension(string fileName, string expected)
    {
        string folder = MixedFolder();
        string target = Path.Join(_root, fileName);
        Harness harness = await ValidatedAsync(folder, reportTo: target);

        await harness.Main.ExportFolderReportCommand.ExecuteAsync(null);

        string text = File.ReadAllText(target);
        text.Should().Contain(expected);
        text.Should().Contain(fileName.EndsWith(".sarif", StringComparison.Ordinal) ? "sample-device.eds" : "sub/broken-node.dcf");
        text.Should().NotContain("\r");
        File.ReadAllBytes(target).Take(3).Should().NotEqual(Encoding.UTF8.GetPreamble());
        harness.FilePicker.SuggestedReportName.Should().Be("mixed-report");
        harness.Main.StatusText.Should().Be($"Report written to {fileName}");
    }

    [Fact]
    public async Task A_link_to_a_file_of_the_folder_is_not_a_target()
    {
        string folder = MixedFolder();
        string device = Path.Join(folder, "sample-device.eds");
        byte[] before = File.ReadAllBytes(device);
        string report = Path.Join(_root, "report.json");
        try
        {
            File.CreateSymbolicLink(report, device);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("This account cannot create symbolic links: " + ex.Message);
        }

        Harness harness = await ValidatedAsync(folder, reportTo: report);

        await harness.Main.ExportFolderReportCommand.ExecuteAsync(null);

        File.ReadAllBytes(device).Should().Equal(before);
        harness.Main.StatusText.Should().Be("Report not written: report.json is one of the validated device descriptions. Choose another file.");
    }

    [Fact]
    public async Task The_exported_json_holds_the_totals_and_every_file_whatever_the_filter_shows()
    {
        string target = Path.Join(_root, "all.json");
        Harness harness = await ValidatedAsync(MixedFolder(), reportTo: target);
        harness.Main.FolderSummary!.OnlyWithFindings = true;

        await harness.Main.ExportFolderReportCommand.ExecuteAsync(null);

        JsonElement root = JsonDocument.Parse(File.ReadAllText(target)).RootElement;
        root.GetProperty("generatedAt").GetString().Should().Be("2026-12-21T08:00:00Z");
        root.GetProperty("tool").GetProperty("version").GetString().Should().Be(Harness.Info.Version);
        root.GetProperty("folder").GetProperty("complete").GetBoolean().Should().BeTrue();
        root.GetProperty("summary").GetProperty("files").GetInt32().Should().Be(4);
        root.GetProperty("files").GetArrayLength().Should().Be(4);
        root.GetProperty("summary").GetProperty("errors").GetInt32().Should().Be(harness.Main.FolderSummary.Totals.Errors);
    }

    [Fact]
    public async Task A_cancelled_run_exports_the_files_reached_and_says_it_is_incomplete()
    {
        string folder = MakeFolder("partial", "sample-device.eds", "sample-nodeid.dcf");
        string target = Path.Join(_root, "partial.json");
        Harness? harness = null;
        var documents = new HookedDocuments((number, _, _) =>
        {
            if (number == 2)
            {
                harness!.Main.FolderSummary!.Cancel();
            }

            return Task.CompletedTask;
        });
        harness = new Harness(folder: folder, documents: documents, reportTo: target);
        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);

        harness.Main.ExportFolderReportCommand.CanExecute(null).Should().BeTrue();
        await harness.Main.ExportFolderReportCommand.ExecuteAsync(null);

        JsonElement root = JsonDocument.Parse(File.ReadAllText(target)).RootElement;
        root.GetProperty("folder").GetProperty("complete").GetBoolean().Should().BeFalse();
        root.GetProperty("files").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task The_export_waits_for_the_run_to_end()
    {
        string folder = MakeFolder("wait", "sample-device.eds");
        Harness? harness = null;
        bool? couldExport = null;
        var documents = new HookedDocuments((_, _, _) =>
        {
            couldExport = harness!.Main.ExportFolderReportCommand.CanExecute(null);
            return Task.CompletedTask;
        });
        harness = new Harness(folder: folder, documents: documents);

        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);

        couldExport.Should().BeFalse();
        harness.Main.ExportFolderReportCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task A_report_is_never_written_over_an_open_document()
    {
        string folder = MixedFolder();
        string open = Path.Join(folder, "sample-device.eds");
        Harness harness = await ValidatedAsync(folder, reportTo: open);
        await harness.Main.OpenFileAsync(open);
        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);
        byte[] before = File.ReadAllBytes(open);

        await harness.Main.ExportFolderReportCommand.ExecuteAsync(null);

        File.ReadAllBytes(open).Should().Equal(before);
        harness.Main.StatusText.Should().Be("Report not written: sample-device.eds is an open device description. Choose another file.");
    }

    [Fact]
    public async Task A_report_is_never_written_over_a_device_file_the_run_read()
    {
        string folder = MixedFolder();
        string scanned = Path.Join(folder, "sub", "broken-node.dcf");
        Harness harness = await ValidatedAsync(folder, reportTo: scanned);
        byte[] before = File.ReadAllBytes(scanned);

        await harness.Main.ExportFolderReportCommand.ExecuteAsync(null);

        File.ReadAllBytes(scanned).Should().Equal(before);
        harness.Main.StatusText.Should().Be("Report not written: broken-node.dcf is one of the validated device descriptions. Choose another file.");
    }

    [Fact]
    public async Task A_target_with_an_unknown_extension_or_that_cannot_be_written_is_reported_not_thrown()
    {
        string folder = MixedFolder();
        Harness harness = await ValidatedAsync(folder, reportTo: Path.Join(_root, "folder.txt"));

        await harness.Main.ExportFolderReportCommand.ExecuteAsync(null);

        harness.Main.StatusText.Should().Be("Report not written: folder.txt must end in .html, .md, .pdf, .sarif or .json");
        File.Exists(Path.Join(_root, "folder.txt")).Should().BeFalse();

        var missingTarget = await ValidatedAsync(folder, reportTo: Path.Join(_root, "no such folder", "x.json"));
        await missingTarget.Main.ExportFolderReportCommand.ExecuteAsync(null);

        missingTarget.Main.StatusText.Should().StartWith("Could not write the report x.json: ");
    }

    [Fact]
    public async Task The_export_is_off_without_a_summary_and_the_dialog_can_be_cancelled()
    {
        var none = new Harness();
        none.Main.ExportFolderReportCommand.CanExecute(null).Should().BeFalse();

        Harness harness = await ValidatedAsync(MixedFolder(), reportTo: null);
        string status = harness.Main.StatusText;

        await harness.Main.ExportFolderReportCommand.ExecuteAsync(null);

        harness.Main.StatusText.Should().Be(status);
    }

    // ── Devices of one network ────────────────────────────────────────────────────

    [Fact]
    public async Task Network_allocation_includes_clean_devices_and_locates_the_exact_object()
    {
        var folder = MakeFolder("allocation");
        var text = await File.ReadAllTextAsync(Harness.TestFile("sample-nodeid.dcf"), TestContext.Current.CancellationToken);
        foreach (var id in new[] { "5", "6" })
        {
            await File.WriteAllTextAsync(Path.Join(folder, "drive-" + id + ".dcf"),
                text.Replace("1=0x1017", "1=0x1014", StringComparison.Ordinal).Replace("NodeID=5", "NodeID=" + id, StringComparison.Ordinal) +
                "\n[1014]\nParameterName=EMCY\nObjectType=7\nDataType=7\nAccessType=rw\nDefaultValue=$NODEID+0x80\n",
                TestContext.Current.CancellationToken);
        }

        string output = Path.Join(_root, "network.json");
        var main = (await ValidatedAsync(folder, reportTo: output)).Main;
        var summary = main.FolderSummary!;
        summary.HasAssignments.Should().BeTrue();
        var view = summary.InspectNetwork();
        view.Rows.Should().HaveCount(2).And.OnlyContain(r => !r.Conflict);
        view.Bands.Single().Used.Should().Be(2);
        view.FormatIndex = 2;
        view.Empty.Should().BeTrue();
        view.FormatIndex = 1;
        view.NetworkIndex = 1;
        view.Filter = "0x086";
        var line = view.Rows.Single();
        await main.ExportAllocationAsync(view.Allocation);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken));
        json.RootElement.GetProperty("assignments").GetArrayLength().Should().Be(2);
        await main.LocateAssignmentAsync(line.Row);
        main.ActiveDocument!.Title.Should().Be("drive-6.dcf");
        main.ActiveDocument.SelectedEntry!.Index.Should().Be(0x1014);

        main.ActiveDocument.GoTo(0x1000, null).Should().BeTrue();
        await main.LocateAssignmentAsync(line.Row with { Entry = line.Row.Entry with { SubIndex = 1 } });
        main.ActiveDocument.SelectedEntry!.Index.Should().Be(0x1014);
        main.ActiveDocument.SelectedEntry.SubIndex.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Files_that_contradict_each_other_are_named_above_the_allocation(bool isContradictory)
    {
        FolderFileResult File(string name, DeviceDescriptionFormat format, uint identifier)
        {
            var file = new FolderFile("/plant/" + name, name);
            return new FolderFileResult(file, format, null, null, null)
            {
                Node = new NetworkDevice(file, format, 5, "Drive", 1, []),
                Assignments = [new Assignment(0x1800, 1, "TPDO", "TX", null, identifier, false, Assessment.Active)],
            };
        }

        var view = new NetworkAllocationViewModel(
            new NetworkAllocation([File("a.dcf", DeviceDescriptionFormat.Dcf, 0x181), File("a.xdc", DeviceDescriptionFormat.Xdc, isContradictory ? 0x182u : 0x181u)], incomplete: false),
            new Harness().Localizer);

        view.ContradictionText.Should().Be(isContradictory
            ? "These files describe the same device differently: a.dcf, a.xdc. The CAN-IDs in question are listed for each file and count as unresolved."
            : string.Empty);
    }

    // The machine 4711 twice, as nodes 5 and 6 of a network, or of two networks with two devices each.
    private async Task<string> MakeNetworksAsync(string name, params string[] networks)
    {
        string folder = MakeFolder(name);
        string text = await File.ReadAllTextAsync(Harness.TestFile("machine-4711.dcf"), TestContext.Current.CancellationToken);
        foreach (string network in networks)
        {
            foreach (string id in new[] { "5", "6" })
            {
                string node = text.Replace("NodeID=5", $"NodeID={id}", StringComparison.Ordinal).Replace("NetNumber=1", $"NetNumber={network}", StringComparison.Ordinal);
                await File.WriteAllTextAsync(Path.Join(folder, $"valve-{network}-{id}.dcf"), node, TestContext.Current.CancellationToken);
            }
        }

        return folder;
    }

    [Fact]
    public async Task The_devices_of_a_network_are_exported_as_one_CAN_database()
    {
        string output = Path.Join(_root, "line.dbc");
        string folder = await MakeNetworksAsync("line", "1");
        Harness harness = new(reportTo: output);
        harness.Main.ExportNetworkDbcCommand.CanExecute(null).Should().BeFalse("no folder was validated");
        harness = await ValidatedAsync(folder, reportTo: output);
        harness.Main.ExportNetworkDbcCommand.CanExecute(null).Should().BeTrue();

        await harness.Main.ExportNetworkDbcCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedReportName.Should().Be("line");
        harness.Main.StatusText.Should().StartWith("DBC file written to line.dbc. PDOs in it: 2,");
        (await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken)).Should().Contain("PDOs of the network line,").And.Contain("\"valve-1-6.dcf\";");
    }

    [Fact]
    public async Task Every_network_of_a_folder_has_a_CAN_database_of_its_own()
    {
        Harness harness = await ValidatedAsync(await MakeNetworksAsync("plant", "1", "2"), reportTo: Path.Join(_root, "plant.dbc"));

        await harness.Main.ExportNetworkDbcCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedReportName.Should().Be("plant-network-2");
    }

    [Fact]
    public async Task A_network_is_not_exported_without_one_of_its_devices()
    {
        string folder = await MakeNetworksAsync("gone", "1");
        Harness harness = await ValidatedAsync(folder, reportTo: Path.Join(_root, "gone.dbc"));
        File.Delete(Path.Join(folder, "valve-1-6.dcf"));

        await harness.Main.ExportNetworkDbcCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedReportName.Should().BeNull();
        harness.Main.StatusText.Should().Contain("valve-1-6.dcf");
    }

    [Fact]
    public async Task A_network_with_an_unreadable_device_does_not_stop_the_export_of_the_next_one()
    {
        string output = Path.Join(_root, "second.dbc");
        string folder = await MakeNetworksAsync("two", "1", "2");
        Harness harness = await ValidatedAsync(folder, reportTo: output);
        File.Delete(Path.Join(folder, "valve-1-6.dcf"));

        await harness.Main.ExportNetworkDbcCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedReportName.Should().Be("two-network-2");
        (await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken)).Should().Contain("PDOs of the network two-network-2,");
        harness.Main.StatusText.Should().Contain("valve-1-6.dcf", "the failure is what the user has to know in the end");
    }

    [Fact]
    public async Task The_search_says_why_a_network_cannot_be_exported()
    {
        Harness harness = await ValidatedAsync(MakeFolder("single", "sample-node.dcf"));

        harness.Main.ExportNetworkDbcCommand.CanExecute(null).Should().BeFalse("one device is no network");
    }

    [Fact]
    public async Task Devices_with_the_same_node_id_are_named_and_a_place_opens_its_file()
    {
        string folder = MakeFolder("line", "sample-nodeid.dcf");
        Copy(folder, "sample-nodeid.dcf", "second.dcf");

        Harness harness = await ValidatedAsync(folder);

        FolderSummaryViewModel summary = harness.Main.FolderSummary!;
        summary.HasNetworks.Should().BeTrue();
        summary.NetworkText.Should().Be("Devices compared: 2. Conflicts: 1");
        NetworkConflictViewModel conflict = summary.Conflicts.Should().ContainSingle().Subject;
        conflict.Text.Should().Be("Node-ID 5 is used by several devices");
        conflict.Places.Select(p => p.Text).Should().Equal("sample-nodeid.dcf", "second.dcf");
        conflict.HasMore.Should().BeFalse();

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");
        conflict.Text.Should().Be("Node-ID 5 wird von mehreren Geräten verwendet");
        summary.NetworkText.Should().Be("Verglichene Geräte: 2. Konflikte: 1");

        await summary.OpenPlaceCommand.ExecuteAsync(conflict.Places[1]);
        harness.Main.SelectedTab!.Document.FileName.Should().Be("second.dcf");
        harness.Main.FolderMark.Should().Be(RailMark.Errors, "a conflict is something to look at");
    }

    [Fact]
    public async Task A_can_id_two_devices_send_with_names_the_parameters()
    {
        string folder = MakeFolder("safety", "safety-encoder.dcf");
        string second = await File.ReadAllTextAsync(Harness.TestFile("safety-encoder.dcf"), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Join(folder, "second.dcf"), second.Replace("NodeID=0x05", "NodeID=0x06", StringComparison.Ordinal), TestContext.Current.CancellationToken);

        Harness harness = await ValidatedAsync(folder);

        NetworkConflictViewModel conflict = harness.Main.FolderSummary!.Conflicts[0];
        conflict.Text.Should().Be("CAN-ID 0x101 is sent by several devices");
        conflict.Places.Select(p => p.Text).Should().Equal("safety-encoder.dcf · 0x1301:05", "second.dcf · 0x1301:05");
    }

    [Fact]
    public async Task Devices_without_a_conflict_are_counted_and_one_device_is_no_network()
    {
        string folder = MakeFolder("line", "sample-nodeid.dcf");
        (await ValidatedAsync(folder)).Main.FolderSummary!.HasNetworks.Should().BeFalse();

        string second = await File.ReadAllTextAsync(Harness.TestFile("sample-nodeid.dcf"), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Join(folder, "second.dcf"), second.Replace("NodeID=5", "NodeID=6", StringComparison.Ordinal), TestContext.Current.CancellationToken);

        Harness harness = await ValidatedAsync(folder);

        harness.Main.FolderSummary!.Conflicts.Should().BeEmpty();
        harness.Main.FolderSummary.NetworkText.Should().Be("Devices compared: 2. No node-ID and no sent CAN-ID is used twice.");
    }

    [Fact]
    public async Task A_conflict_of_many_devices_names_the_first_and_counts_the_rest()
    {
        string folder = MakeFolder("line");
        for (int i = 0; i < NetworkConflictViewModel.MaxPlaces + 3; i++)
        {
            Copy(folder, "sample-nodeid.dcf", $"{i:00}/deep/node.dcf");
        }

        NetworkConflictViewModel conflict = (await ValidatedAsync(folder)).Main.FolderSummary!.Conflicts.Should().ContainSingle().Subject;

        conflict.Places.Should().HaveCount(NetworkConflictViewModel.MaxPlaces);
        conflict.HasMore.Should().BeTrue();
        conflict.MoreText.Should().Be("and 3 more");
    }

    [Fact]
    public async Task A_file_without_findings_that_conflicts_with_another_is_not_filtered_out()
    {
        Harness harness = await ValidatedAsync(MixedFolder());
        FolderSummaryViewModel summary = harness.Main.FolderSummary!;
        FolderRowViewModel[] involved = [.. summary.Rows.Where(r => r.IsInConflict)];
        involved.Should().HaveCountGreaterThan(1);

        summary.OnlyWithFindings = true;

        summary.Rows.Should().Contain(involved).And.OnlyContain(r => r.HasFindings || r.IsInConflict);
        foreach (FolderRowViewModel row in involved.Where(r => r.Status == FolderFileStatus.Clean))
        {
            (row.StateText, row.IsWarningState).Should().Be(("Network conflict", true));
        }
    }

    // Which of the two the machine has is for the user to say; the other networks do not depend on it.
    [Fact]
    public async Task A_network_whose_files_contradict_each_other_is_not_exported()
    {
        string output = Path.Join(_root, "line.dbc");
        string folder = await MakeNetworksAsync("variants", "1", "2");
        await ConvertAsync(folder, baudrate: 125);
        Harness harness = await ValidatedAsync(folder, reportTo: output);

        await harness.Main.ExportNetworkDbcCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedReportName.Should().Be("variants-network-2");
        (await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken)).Should().NotContain("valve-1-");
        harness.Main.StatusText.Should().StartWith("DBC file not written: valve-1-5.dcf and valve-1-5.xdc contradict each other.");
    }

    private static async Task ConvertAsync(string folder, ushort? baudrate = null)
    {
        var service = new DeviceDocumentService();
        DeviceDocument xdc = service.Convert(await service.OpenAsync(Path.Join(folder, "valve-1-5.dcf"), TestContext.Current.CancellationToken)).Document;
        xdc.Configuration!.DeviceCommissioning.Baudrate = baudrate ?? xdc.Configuration.DeviceCommissioning.Baudrate;
        await service.SaveAsync(xdc, Path.Join(folder, "valve-1-5.xdc"), TestContext.Current.CancellationToken);
    }

    // Also the file that does not count for the device: the two may contradict each other now.
    [Theory]
    [InlineData("valve-1-5.dcf")]
    [InlineData("valve-1-5.xdc")]
    public async Task A_network_whose_files_changed_since_the_scan_is_validated_again_before_its_export(string changed)
    {
        string output = Path.Join(_root, "line.dbc");
        string folder = await MakeNetworksAsync("changed", "1");
        await ConvertAsync(folder);
        Harness harness = await ValidatedAsync(folder, reportTo: output);
        string path = Path.Join(folder, changed);
        var service = new DeviceDocumentService();
        DeviceDocument file = await service.OpenAsync(path, TestContext.Current.CancellationToken);
        file.Configuration!.DeviceCommissioning.Baudrate = 125;
        await service.SaveAsync(file, path, TestContext.Current.CancellationToken);

        await harness.Main.ExportNetworkDbcCommand.ExecuteAsync(null);

        File.Exists(output).Should().BeFalse();
        harness.Main.StatusText.Should().StartWith($"DBC file not written: {changed} has changed since the folder was validated.");
    }

    [Fact]
    public async Task A_network_with_a_conversion_is_exported_with_each_device_once()
    {
        string output = Path.Join(_root, "line.dbc");
        string folder = await MakeNetworksAsync("converted", "1");
        await ConvertAsync(folder);
        Harness harness = await ValidatedAsync(folder, reportTo: output);

        await harness.Main.ExportNetworkDbcCommand.ExecuteAsync(null);

        harness.Main.StatusText.Should().StartWith("DBC file written to line.dbc. PDOs in it: 2,");
    }

    private static async Task EditAsync(string path, string old, string @new)
    {
        string text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        text.Should().Contain(old);
        await File.WriteAllTextAsync(path, text.Replace(old, @new, StringComparison.Ordinal), TestContext.Current.CancellationToken);
    }

    // It belongs to no network the view shows, so only a look at all files finds it.
    [Fact]
    public async Task A_device_that_moved_into_a_network_since_the_scan_is_not_left_out_of_its_export()
    {
        string output = Path.Join(_root, "line.dbc");
        string folder = await MakeNetworksAsync("moved", "1", "2", "3");
        File.Delete(Path.Join(folder, "valve-3-6.dcf"));
        Harness harness = await ValidatedAsync(folder, reportTo: output);
        await EditAsync(Path.Join(folder, "valve-3-5.dcf"), "NetNumber=3", "NetNumber=1");

        await harness.Main.ExportNetworkDbcCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedReportName.Should().Be("moved-network-2", "it does not depend on the move");
        (await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken)).Should().NotContain("valve-1-");
        harness.Main.StatusText.Should().StartWith("DBC file not written: valve-3-5.dcf has changed");
    }

    [Fact]
    public async Task A_move_between_two_networks_keeps_both_from_being_exported()
    {
        string folder = await MakeNetworksAsync("between", "1", "2");
        Harness harness = await ValidatedAsync(folder, reportTo: Path.Join(_root, "line.dbc"));
        await EditAsync(Path.Join(folder, "valve-2-6.dcf"), "NetNumber=2", "NetNumber=1");

        await harness.Main.ExportNetworkDbcCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedReportName.Should().BeNull();
        harness.Main.StatusText.Should().StartWith("DBC file not written: valve-2-6.dcf has changed");
    }

    [Fact]
    public async Task A_file_that_could_not_be_read_at_the_scan_does_not_stop_the_export()
    {
        string folder = await MakeNetworksAsync("broken", "1");
        await File.WriteAllTextAsync(Path.Join(folder, "broken.xdc"), "<no", TestContext.Current.CancellationToken);
        Harness harness = await ValidatedAsync(folder, reportTo: Path.Join(_root, "line.dbc"));

        await harness.Main.ExportNetworkDbcCommand.ExecuteAsync(null);

        harness.Main.StatusText.Should().StartWith("DBC file written to line.dbc. PDOs in it: 2,");
    }

    // The bits of the PDOs stay where they are, but the signal of the DBC file would have another sign.
    [Theory]
    [InlineData("valve-1-5.dcf")]
    [InlineData("valve-1-5.xdc")]
    public async Task A_network_is_validated_again_after_a_mapped_object_got_another_data_type(string changed)
    {
        string output = Path.Join(_root, "line.dbc");
        string folder = await MakeNetworksAsync("retyped", "1");
        await ConvertAsync(folder);
        Harness harness = await ValidatedAsync(folder, reportTo: output);
        string path = Path.Join(folder, changed);
        var service = new DeviceDocumentService();
        DeviceDocument file = await service.OpenAsync(path, TestContext.Current.CancellationToken);
        CanOpenObject mapped = file.ObjectDictionary.Objects[0x2006];
        mapped.DataType = mapped.DataType == CanOpenDataType.Unsigned16 ? CanOpenDataType.Integer16 : CanOpenDataType.Unsigned16;
        await service.SaveAsync(file, path, TestContext.Current.CancellationToken);

        await harness.Main.ExportNetworkDbcCommand.ExecuteAsync(null);

        File.Exists(output).Should().BeFalse();
        harness.Main.StatusText.Should().StartWith($"DBC file not written: {changed} has changed since the folder was validated.");
    }
}

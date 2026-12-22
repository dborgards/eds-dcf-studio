using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class ActivityRailTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    // A folder with one clean file and one whose vendor and product names are missing (an error); or only the clean one.
    private string MakeFolder(string name, bool withErrors)
    {
        string folder = Path.Join(_root, name);
        Directory.CreateDirectory(folder);
        File.Copy(Harness.TestFile("sample-device.eds"), Path.Join(folder, "sample-device.eds"));
        if (withErrors)
        {
            File.WriteAllLines(
                Path.Join(folder, "broken-node.dcf"),
                File.ReadLines(Harness.TestFile("sample-node.dcf"))
                    .Where(l => !l.StartsWith("VendorName=", StringComparison.Ordinal) && !l.StartsWith("ProductName=", StringComparison.Ordinal)));
        }

        return folder;
    }

    [Fact]
    public void The_documents_are_in_front_at_start_and_every_state_follows_from_the_view()
    {
        var harness = new Harness();

        harness.Main.ActiveView.Should().Be(ShellView.Documents);
        harness.Main.IsShowingDocuments.Should().BeTrue();
        harness.Main.IsShowingFolder.Should().BeFalse();
        harness.Main.ShowWelcome.Should().BeTrue();
        harness.Main.ShowTabs.Should().BeFalse("there is no tab yet");
        harness.Main.ShowFolderPage.Should().BeFalse();
        harness.Main.ShowFolderEmpty.Should().BeFalse();
        harness.Main.FolderMark.Should().Be(RailMark.None);
    }

    [Fact]
    public void The_folder_view_without_a_summary_shows_its_empty_state_and_nothing_of_the_documents()
    {
        var harness = new Harness();

        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);

        harness.Main.IsShowingFolder.Should().BeTrue();
        harness.Main.IsShowingDocuments.Should().BeFalse();
        harness.Main.ShowFolderEmpty.Should().BeTrue();
        harness.Main.ShowFolderPage.Should().BeFalse();
        harness.Main.ShowWelcome.Should().BeFalse();
        harness.Main.ShowDocument.Should().BeFalse();
        harness.Main.ShowNewPage.Should().BeFalse();
    }

    [Fact]
    public async Task Switching_changes_the_view_and_loses_neither_tabs_nor_the_tab_in_front()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        harness.Main.SelectedTab = harness.Main.Documents[0];
        DocumentViewModel front = harness.Main.ActiveDocument!;
        front.IsTableView = true;

        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);

        harness.Main.Documents.Should().HaveCount(2);
        harness.Main.ActiveDocument.Should().BeSameAs(front);
        harness.Main.SelectedTab.Should().BeSameAs(front);
        harness.Main.ShowTabs.Should().BeFalse("the tab strip belongs to the documents view");
        harness.Main.ShowDocument.Should().BeFalse();

        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);

        harness.Main.ShowTabs.Should().BeTrue();
        harness.Main.ShowDocument.Should().BeTrue();
        harness.Main.ActiveDocument.Should().BeSameAs(front);
        front.IsTableView.Should().BeTrue();
        harness.Main.Documents.Should().HaveCount(2);
    }

    [Fact]
    public async Task Validating_a_folder_switches_to_the_folder_view_and_keeps_the_documents()
    {
        var harness = new Harness(folder: MakeFolder("clean", withErrors: false));
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));

        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);

        harness.Main.ActiveView.Should().Be(ShellView.Folder);
        harness.Main.ShowFolderPage.Should().BeTrue();
        harness.Main.ShowFolderEmpty.Should().BeFalse();
        harness.Main.Documents.Should().ContainSingle();
    }

    [Fact]
    public async Task A_cancelled_folder_dialog_leaves_the_view_as_it_is()
    {
        var harness = new Harness(folder: null);
        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);

        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);

        harness.Main.ShowFolderEmpty.Should().BeTrue();
        harness.Main.FolderSummary.Should().BeNull();
    }

    [Fact]
    public async Task A_file_that_opens_while_the_folder_view_is_in_front_brings_the_documents_back()
    {
        var harness = new Harness(folder: MakeFolder("clean", withErrors: false));
        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));

        harness.Main.ActiveView.Should().Be(ShellView.Documents);
        harness.Main.ShowDocument.Should().BeTrue();
        harness.Main.FolderSummary.Should().NotBeNull("the summary stays as it is");
    }

    [Fact]
    public void New_brings_the_documents_back_and_shows_the_page()
    {
        var harness = new Harness();
        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);

        harness.Main.NewCommand.Execute(null);

        harness.Main.ActiveView.Should().Be(ShellView.Documents);
        harness.Main.ShowNewPage.Should().BeTrue();
    }

    [Fact]
    public async Task The_commands_that_need_a_document_do_not_run_in_the_folder_view()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        harness.Main.ValidateCommand.CanExecute(null).Should().BeTrue();
        harness.Main.ExportReportCommand.CanExecute(null).Should().BeTrue();

        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);

        harness.Main.ValidateCommand.CanExecute(null).Should().BeFalse();
        harness.Main.ExportReportCommand.CanExecute(null).Should().BeFalse();
        harness.Main.CanWorkOnDocument.Should().BeFalse();

        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);

        harness.Main.ValidateCommand.CanExecute(null).Should().BeTrue();
        harness.Main.ExportReportCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void A_new_document_cannot_be_saved_while_the_folder_view_is_in_front()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        harness.Main.SaveCommand.CanExecute(null).Should().BeTrue();
        harness.Main.CanSave.Should().BeTrue();

        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);

        harness.Main.SaveCommand.CanExecute(null).Should().BeFalse();
        harness.Main.CanSave.Should().BeFalse();
        harness.Main.IsDocumentNew.Should().BeTrue("the document is still there and still not saved");

        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);

        harness.Main.SaveCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task Closing_in_the_folder_view_closes_the_summary_and_not_the_New_page_behind_the_documents()
    {
        var harness = new Harness(folder: MakeFolder("clean", withErrors: false));
        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);
        harness.Main.NewCommand.Execute(null);
        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);

        harness.Main.CloseDocumentCommand.Execute(null);

        harness.Main.FolderSummary.Should().BeNull();
        harness.Main.IsShowingFolder.Should().BeTrue();
        harness.Main.IsCreating.Should().BeTrue("the New page is not what was in front");
    }

    [Fact]
    public async Task Closing_in_the_documents_view_leaves_the_folder_summary_alone()
    {
        var harness = new Harness(folder: MakeFolder("clean", withErrors: false));
        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));

        harness.Main.CloseDocumentCommand.Execute(null);

        harness.Main.Documents.Should().BeEmpty();
        harness.Main.FolderSummary.Should().NotBeNull();
        harness.Main.ActiveView.Should().Be(ShellView.Documents);
        harness.Main.ShowWelcome.Should().BeTrue();
    }

    [Fact]
    public void Closing_does_nothing_on_the_empty_state()
    {
        var harness = new Harness();
        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);

        harness.Main.CloseDocumentCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task A_run_in_the_background_marks_the_folder_button_and_a_run_with_errors_leaves_a_dot()
    {
        string folder = MakeFolder("mixed", withErrors: true);
        Harness? harness = null;
        RailMark? whileRunningInFront = null;
        RailMark? whileRunningBehind = null;
        bool? activityShown = null;
        var documents = new HookedDocuments((number, _, _) =>
        {
            if (number == 1)
            {
                whileRunningInFront = harness!.Main.FolderMark;
                harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
                whileRunningBehind = harness.Main.FolderMark;
                activityShown = harness.Main.ShowFolderActivityMark;
            }

            return Task.CompletedTask;
        });
        harness = new Harness(folder: folder, documents: documents);

        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);

        whileRunningInFront.Should().Be(RailMark.None, "the user is looking at the run");
        whileRunningBehind.Should().Be(RailMark.Activity);
        activityShown.Should().BeTrue();
        harness.Main.ActiveView.Should().Be(ShellView.Documents);
        harness.Main.FolderMark.Should().Be(RailMark.Errors);
        harness.Main.ShowFolderErrorMark.Should().BeTrue();
        harness.Main.ShowFolderActivityMark.Should().BeFalse();
        harness.Main.FolderRailTooltip.Should().EndWith(Environment.NewLine + "The last folder validation found files with errors.");

        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);

        harness.Main.FolderMark.Should().Be(RailMark.None, "the summary is in front");

        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);
        harness.Main.FolderMark.Should().Be(RailMark.Errors);

        harness.Main.SwitchViewCommand.Execute(ShellView.Folder);
        harness.Main.CloseDocumentCommand.Execute(null);
        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);

        harness.Main.FolderMark.Should().Be(RailMark.None, "the summary is gone");
    }

    [Fact]
    public async Task A_clean_run_leaves_no_mark()
    {
        var harness = new Harness(folder: MakeFolder("clean", withErrors: false));
        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);

        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);

        harness.Main.FolderSummary!.Totals.FilesWithErrors.Should().Be(0);
        harness.Main.FolderMark.Should().Be(RailMark.None);
    }

    [Fact]
    public async Task The_marks_tell_the_view_when_they_change()
    {
        var harness = new Harness(folder: MakeFolder("mixed", withErrors: true));
        var changed = new List<string?>();
        harness.Main.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        await harness.Main.ValidateFolderCommand.ExecuteAsync(null);
        harness.Main.SwitchViewCommand.Execute(ShellView.Documents);

        changed.Should().Contain([
            nameof(MainWindowViewModel.ActiveView),
            nameof(MainWindowViewModel.ShowFolderPage),
            nameof(MainWindowViewModel.FolderMark),
            nameof(MainWindowViewModel.ShowFolderErrorMark),
            nameof(MainWindowViewModel.ShowWelcome),
            nameof(MainWindowViewModel.ShowTabs)]);
    }

    [Fact]
    public void The_palette_offers_the_view_that_is_not_in_front()
    {
        var harness = new Harness();
        harness.Main.Palette.Open();

        string[] atStart = [.. harness.Main.Palette.Results.Select(r => r.Title)];

        atStart.Should().Contain("Go to folder validation").And.NotContain("Go to documents");

        harness.Main.Palette.Query = "go to folder";
        harness.Main.Palette.RunSelected();

        harness.Main.ActiveView.Should().Be(ShellView.Folder);
        harness.Main.Palette.IsOpen.Should().BeFalse();

        harness.Main.Palette.Open();
        string[] inFolder = [.. harness.Main.Palette.Results.Select(r => r.Title)];

        inFolder.Should().Contain("Go to documents").And.NotContain("Go to folder validation");

        harness.Main.Palette.Query = "go to documents";
        harness.Main.Palette.RunSelected();

        harness.Main.ActiveView.Should().Be(ShellView.Documents);
    }

    [Fact]
    public void The_tooltips_name_the_view_and_the_shortcut_and_follow_the_language()
    {
        var harness = new Harness();

        harness.Main.DocumentsRailTooltip.Should().Be($"Documents ({ShortcutText.Command("1")})");
        harness.Main.FolderRailTooltip.Should().Be($"Folder validation ({ShortcutText.Command("2")})");

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");

        harness.Main.DocumentsRailTooltip.Should().Be($"Dokumente ({ShortcutText.Command("1")})");
        harness.Main.FolderRailTooltip.Should().Be($"Ordnerprüfung ({ShortcutText.Command("2")})");
    }
}

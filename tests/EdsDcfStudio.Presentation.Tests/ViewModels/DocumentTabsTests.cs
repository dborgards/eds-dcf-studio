using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class DocumentTabsTests
{
    private static async Task<Harness> WithTwoFilesAsync()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        return harness;
    }

    [Fact]
    public async Task Each_opened_file_gets_a_tab_and_the_last_one_is_in_front()
    {
        Harness harness = await WithTwoFilesAsync();

        harness.Main.Documents.Select(d => (d.Title, d.FormatName)).Should().Equal(
            ("sample-device.eds", "EDS"),
            ("sample-node.dcf", "DCF"));
        harness.Main.ActiveDocument.Should().BeSameAs(harness.Main.Documents[1]);
        harness.Main.WindowTitle.Should().Be("sample-node.dcf – EdsDcf Studio");
        harness.Main.HasDocuments.Should().BeTrue();
    }

    [Fact]
    public async Task Switching_tabs_keeps_each_documents_search_and_selection()
    {
        Harness harness = await WithTwoFilesAsync();
        DocumentViewModel first = harness.Main.Documents[0];
        DocumentViewModel second = harness.Main.Documents[1];
        second.SearchText = "1018";
        second.SelectedNode = second.Areas[0].Children[0];

        harness.Main.ActiveDocument = first;
        first.SearchText.Should().BeEmpty();
        first.SelectedEntry.Should().BeNull();
        harness.Main.StatusText.Should().Be("sample-device.eds · 7 objects");

        harness.Main.ActiveDocument = second;
        second.SearchText.Should().Be("1018");
        second.SelectedEntry!.IndexText.Should().Be("0x1018");
    }

    [Fact]
    public async Task Opening_a_file_that_is_open_already_brings_its_tab_to_the_front()
    {
        Harness harness = await WithTwoFilesAsync();

        (await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"))).Should().BeTrue();

        harness.Main.Documents.Should().HaveCount(2);
        harness.Main.ActiveDocument.Should().BeSameAs(harness.Main.Documents[0]);
    }

    [Fact]
    public async Task Closing_the_tab_in_front_shows_its_neighbour_and_closing_the_last_shows_the_welcome_page()
    {
        Harness harness = await WithTwoFilesAsync();

        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Main.Documents.Select(d => d.Title).Should().Equal("sample-device.eds");
        harness.Main.ActiveDocument!.Title.Should().Be("sample-device.eds");
        harness.Confirmation.Asked.Should().BeEmpty("a file on disk loses nothing by being closed");

        await harness.Main.CloseDocumentCommand.ExecuteAsync(harness.Main.Documents[0]);

        harness.Main.HasDocument.Should().BeFalse();
        harness.Main.ShowWelcome.Should().BeTrue();
        harness.Main.StatusText.Should().Be("Ready");
        harness.Main.WindowTitle.Should().Be("EdsDcf Studio");
        harness.Main.CloseDocumentCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Closing_a_tab_in_the_background_leaves_the_one_in_front_alone()
    {
        Harness harness = await WithTwoFilesAsync();

        await harness.Main.CloseDocumentCommand.ExecuteAsync(harness.Main.Documents[0]);

        harness.Main.Documents.Should().ContainSingle();
        harness.Main.ActiveDocument!.Title.Should().Be("sample-node.dcf");
    }

    [Fact]
    public async Task A_document_that_was_never_saved_is_closed_only_after_the_user_agreed()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.ProductName = "Valve PV-16";
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);

        harness.Confirmation.Answer = false;
        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Confirmation.Asked.Should().Equal("valve-pv-16.eds");
        harness.Main.Documents.Should().ContainSingle("the user chose to keep it");

        harness.Confirmation.Answer = true;
        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Main.Documents.Should().BeEmpty();
    }

    [Fact]
    public async Task Choosing_a_tab_leaves_the_new_page()
    {
        Harness harness = await WithTwoFilesAsync();
        harness.Main.NewCommand.Execute(null);
        harness.Main.ShowDocument.Should().BeFalse();

        harness.Main.ActiveDocument = harness.Main.Documents[0];

        harness.Main.IsCreating.Should().BeFalse();
        harness.Main.ShowDocument.Should().BeTrue();
    }

    [Fact]
    public async Task The_tab_in_front_can_be_chosen_again_to_leave_the_new_page()
    {
        Harness harness = await WithTwoFilesAsync();
        DocumentViewModel front = harness.Main.ActiveDocument!;
        harness.Main.SelectedTab.Should().BeSameAs(front);

        harness.Main.NewCommand.Execute(null);
        harness.Main.SelectedTab.Should().BeNull("the New page covers the document, so no tab is highlighted");

        harness.Main.SelectedTab = front;

        harness.Main.IsCreating.Should().BeFalse();
        harness.Main.ShowDocument.Should().BeTrue();
        harness.Main.SelectedTab.Should().BeSameAs(front);
    }

    [Fact]
    public async Task Closing_without_a_tab_on_the_new_page_closes_the_new_page_and_keeps_the_documents()
    {
        Harness harness = await WithTwoFilesAsync();
        harness.Main.NewCommand.Execute(null);

        harness.Main.CloseDocumentCommand.CanExecute(null).Should().BeTrue();
        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Main.IsCreating.Should().BeFalse();
        harness.Main.Documents.Should().HaveCount(2);
        harness.Main.ShowDocument.Should().BeTrue();
    }

    [Fact]
    public async Task The_new_page_can_be_closed_when_no_document_is_open()
    {
        var harness = new Harness();
        harness.Main.NewCommand.Execute(null);

        harness.Main.CloseDocumentCommand.CanExecute(null).Should().BeTrue();
        await harness.Main.CloseDocumentCommand.ExecuteAsync(null);

        harness.Main.ShowWelcome.Should().BeTrue();
    }

    [Fact]
    public async Task A_file_opened_by_a_relative_path_is_found_again_by_its_full_path()
    {
        var harness = new Harness();
        string full = Harness.TestFile("sample-device.eds");
        await harness.Main.OpenFileAsync(Path.GetRelativePath(Environment.CurrentDirectory, full));

        await harness.Main.OpenFileAsync(full);

        harness.Main.Documents.Should().ContainSingle();
    }

    [Fact]
    public async Task Saving_over_a_file_that_is_open_replaces_its_tab()
    {
        string directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
        string saveTo = Path.Join(directory, "valve.eds");
        Directory.CreateDirectory(directory);
        File.Copy(Harness.TestFile("sample-device.eds"), saveTo);
        var harness = new Harness(saveTo: saveTo);
        await harness.Main.OpenFileAsync(saveTo);
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        DocumentViewModel created = harness.Main.ActiveDocument!;

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Main.Documents.Should().ContainSingle().Which.Should().BeSameAs(created);
        (await harness.Main.OpenFileAsync(saveTo)).Should().BeTrue();
        harness.Main.Documents.Should().ContainSingle();

        Directory.Delete(directory, recursive: true);
    }

    [Fact]
    public async Task Saving_over_a_file_whose_tab_came_to_the_front_meanwhile_shows_the_saved_document()
    {
        string directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
        string saveTo = Path.Join(directory, "valve.eds");
        Directory.CreateDirectory(directory);
        File.Copy(Harness.TestFile("sample-device.eds"), saveTo);
        var harness = new Harness(saveTo: saveTo);
        await harness.Main.OpenFileAsync(saveTo);
        DocumentViewModel overwritten = harness.Main.ActiveDocument!;
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        DocumentViewModel created = harness.Main.ActiveDocument!;
        harness.FilePicker.WhilePickingSaveLocation = () => harness.Main.ActiveDocument = overwritten;

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Main.Documents.Should().ContainSingle().Which.Should().BeSameAs(created);
        harness.Main.ActiveDocument.Should().BeSameAs(created);

        Directory.Delete(directory, recursive: true);
    }

    [Fact]
    public async Task Saving_over_a_file_in_front_keeps_a_new_page_opened_meanwhile()
    {
        string directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
        string saveTo = Path.Join(directory, "valve.eds");
        Directory.CreateDirectory(directory);
        File.Copy(Harness.TestFile("sample-device.eds"), saveTo);
        var harness = new Harness(saveTo: saveTo);
        await harness.Main.OpenFileAsync(saveTo);
        DocumentViewModel overwritten = harness.Main.ActiveDocument!;
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        DocumentViewModel created = harness.Main.ActiveDocument!;
        harness.FilePicker.WhilePickingSaveLocation = () =>
        {
            harness.Main.ActiveDocument = overwritten;
            harness.Main.NewCommand.Execute(null);
        };

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Main.IsCreating.Should().BeTrue("what is being typed on the New page must not be lost");
        harness.Main.Documents.Should().ContainSingle().Which.Should().BeSameAs(created);
        harness.Main.ActiveDocument.Should().BeSameAs(created);

        Directory.Delete(directory, recursive: true);
    }

    [Fact]
    public async Task A_document_closed_while_it_is_saved_over_an_open_file_does_not_come_back()
    {
        string directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
        string saveTo = Path.Join(directory, "valve.eds");
        Directory.CreateDirectory(directory);
        File.Copy(Harness.TestFile("sample-device.eds"), saveTo);
        var harness = new Harness(saveTo: saveTo);
        await harness.Main.OpenFileAsync(saveTo);
        DocumentViewModel overwritten = harness.Main.ActiveDocument!;
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        DocumentViewModel created = harness.Main.ActiveDocument!;
        harness.FilePicker.WhilePickingSaveLocation = () =>
        {
            harness.Main.CloseDocumentCommand.Execute(created);
            harness.Main.ActiveDocument.Should().BeSameAs(overwritten);
        };

        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Main.Documents.Should().BeEmpty();
        harness.Main.ActiveDocument.Should().BeNull();
        harness.Main.ShowWelcome.Should().BeTrue();

        Directory.Delete(directory, recursive: true);
    }

    [Fact]
    public async Task Opened_and_saved_files_are_remembered_most_recent_first()
    {
        string saveTo = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"), "valve.eds");
        var harness = new Harness(saveTo: saveTo);
        harness.Main.HasRecentFiles.Should().BeFalse();

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        Directory.CreateDirectory(Path.GetDirectoryName(saveTo)!);
        await harness.Main.SaveCommand.ExecuteAsync(null);

        harness.Main.RecentFiles.Select(r => (r.FileName, r.FormatName)).Should().Equal(
            ("valve.eds", "EDS"),
            ("sample-node.dcf", "DCF"),
            ("sample-device.eds", "EDS"));
        harness.Main.HasRecentFiles.Should().BeTrue();
        harness.Store.Current.RecentFiles.Should().Equal(
            saveTo, Harness.TestFile("sample-node.dcf"), Harness.TestFile("sample-device.eds"));

        Directory.Delete(Path.GetDirectoryName(saveTo)!, recursive: true);
    }

    [Fact]
    public async Task The_recent_files_are_there_again_after_a_restart_and_open_with_one_command()
    {
        var stored = new AppSettings { RecentFiles = [Harness.TestFile("sample-node.dcf")] };
        var harness = new Harness(stored: stored);

        harness.Main.RecentFiles.Select(r => r.FileName).Should().Equal("sample-node.dcf");
        harness.Main.RecentFiles[0].Directory.Should().Be(Path.GetDirectoryName(Harness.TestFile("sample-node.dcf")));

        await harness.Main.OpenRecentCommand.ExecuteAsync(harness.Main.RecentFiles[0]);

        harness.Document.Title.Should().Be("sample-node.dcf");
    }

    [Fact]
    public async Task A_recent_file_that_is_gone_leaves_the_list_and_says_why_it_did_not_open()
    {
        string gone = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", "gone.eds");
        var harness = new Harness(stored: new AppSettings { RecentFiles = [gone, Harness.TestFile("sample-device.eds")] });

        await harness.Main.OpenRecentCommand.ExecuteAsync(harness.Main.RecentFiles[0]);

        harness.Main.HasDocument.Should().BeFalse();
        harness.Main.StatusText.Should().StartWith("gone.eds");
        harness.Main.RecentFiles.Select(r => r.FileName).Should().Equal("sample-device.eds");
        harness.Store.Current.RecentFiles.Should().Equal(Harness.TestFile("sample-device.eds"));
    }

    [Fact]
    public async Task Changing_the_language_does_not_cost_the_recent_files_and_the_other_way_round()
    {
        var harness = new Harness();
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));

        harness.Settings.SelectedLanguage = harness.Settings.Languages.Single(l => l.Tag == "de");
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-node.dcf"));

        harness.Store.Current.Language.Should().Be("de");
        harness.Store.Current.RecentFiles.Should().HaveCount(2);
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

public sealed class FolderSummaryViewTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private (MainWindow Window, MainWindowViewModel ViewModel) ShowWindow()
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_root, "settings", "settings.json")).BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");

        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, viewModel);
    }

    // Two files of the sample data: one that is clean and one with findings (the sample node without its names), and a malformed one.
    private string MakeFolder()
    {
        string folder = Path.Join(_root, "devices");
        Directory.CreateDirectory(Path.Join(folder, "sub"));
        File.Copy(Path.Join(AppContext.BaseDirectory, "TestData", "sample-device.eds"), Path.Join(folder, "sample-device.eds"));
        File.Copy(Path.Join(AppContext.BaseDirectory, "TestData", "malformed.xdd"), Path.Join(folder, "sub", "malformed.xdd"));
        File.WriteAllLines(
            Path.Join(folder, "broken-node.dcf"),
            File.ReadLines(Path.Join(AppContext.BaseDirectory, "TestData", "sample-node.dcf"))
                .Where(l => !l.StartsWith("VendorName=", StringComparison.Ordinal) && !l.StartsWith("ProductName=", StringComparison.Ordinal)));
        return folder;
    }

    // The page is a user control with a name scope of its own.
    private static T Part<T>(Window window, string name)
        where T : Control
        => window.FindControl<FolderSummaryView>("FolderPanel")!.FindControl<T>(name)!;

    private static string? Text(Window window, string name) => Part<TextBlock>(window, name).Text;

    [AvaloniaFact]
    public async Task Allocation_dialog_keeps_the_selected_network_row()
    {
        string folder = MakeFolder();
        var path = Path.Join(folder, "drive.dcf");
        string source = File.ReadAllText(Path.Join(AppContext.BaseDirectory, "TestData", "sample-nodeid.dcf"));
        File.WriteAllText(path, source.Replace("1017", "1014", StringComparison.Ordinal));
        var (owner, main) = ShowWindow();
        await main.ValidateFolderAsync(folder);
        Dispatcher.UIThread.RunJobs();
        Part<Button>(owner, "NetworkAllocationButton").IsVisible.Should().BeTrue();
        var view = main.FolderSummary!.InspectNetwork();
        var dialog = new NetworkAllocationDialog { DataContext = view };
        var result = dialog.ShowDialog<object?>(owner);
        Dispatcher.UIThread.RunJobs();
        var row = dialog.GetVisualDescendants().OfType<Button>().First(b => b.DataContext is NetworkLine);
        row.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        (await result).Should().BeSameAs(view.Rows.Single());
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(15)]
    public void Allocation_dialog_names_contradicting_files_and_leaves_room_for_the_rows(int pairs)
    {
        FolderFileResult Device(int number, string extension, DeviceDescriptionFormat format, uint identifier)
        {
            string name = $"Linie-{number:00}/Ventilsteuerung-Antrieb-{number:00}{extension}";
            var file = new FolderFile("/plant/" + name, name);
            return new FolderFileResult(file, format, null, null, null)
            {
                Node = new NetworkDevice(file, format, (byte)number, "Drive", 1, []),
                Assignments = [new Assignment(0x1800, 1, "TPDO", "TX", null, identifier + (uint)number, false, Assessment.Active)],
            };
        }

        var allocation = new NetworkAllocation(
            Enumerable.Range(1, pairs).SelectMany(n => new[] { Device(n, ".dcf", DeviceDescriptionFormat.Dcf, 0x180), Device(n, ".xdc", DeviceDescriptionFormat.Xdc, 0x280) }), incomplete: false);
        var dialog = new NetworkAllocationDialog { DataContext = new NetworkAllocationViewModel(allocation, Localizer.Current), Width = 720, Height = 480 };
        dialog.Show();
        Dispatcher.UIThread.RunJobs();

        dialog.FindControl<StackPanel>("Contradiction")!.IsEffectivelyVisible.Should().BeTrue();
        dialog.FindControl<ScrollViewer>("ContradictoryFiles")!.Bounds.Height.Should().BeInRange(1, 56);
        ((TextBlock)dialog.FindControl<ScrollViewer>("ContradictoryFiles")!.Content!).Text!.Split('\n').Should().HaveCount(2 * pairs);
        dialog.GetVisualDescendants().OfType<TextBlock>().Should().NotContain(t => t.IsEffectivelyVisible && t.Text == Localizer.Current["Network_Partial"], "no device is missing");
        Button row = dialog.GetVisualDescendants().OfType<Button>().First(b => b.DataContext is NetworkLine);
        dialog.FindControl<ScrollViewer>("AssignmentScroller")!.Viewport.Height.Should().BeGreaterThanOrEqualTo(row.Bounds.Height);
    }

    [AvaloniaFact]
    public async Task Allocation_dialog_realizes_only_visible_rows_and_can_filter_after_scrolling()
    {
        var (owner, _) = ShowWindow();
        var file = new FolderFile(Path.Join(_root, "drive.dcf"), "drive.dcf");
        const DeviceDescriptionFormat format = DeviceDescriptionFormat.Dcf;
        var device = new FolderFileResult(file, format, null, null, null)
        {
            Node = new NetworkDevice(file, format, 5, "Drive", 1, []),
            Assignments = [.. Enumerable.Range(0, 256).Select(i => new Assignment(
                (ushort)(0x1800 + i), 1, "TPDO", "TX", null, (uint)(0x10000 + i), true, Assessment.Active))],
        };
        var view = new NetworkAllocationViewModel(new NetworkAllocation([device], incomplete: false), Localizer.Current);
        var dialog = new NetworkAllocationDialog { DataContext = view, Width = 720, Height = 480 };
        var result = dialog.ShowDialog<object?>(owner);
        Dispatcher.UIThread.RunJobs();

        IEnumerable<Button> Rows() => dialog.GetVisualDescendants().OfType<Button>().Where(b => b.DataContext is NetworkLine);
        NetworkLine first = view.Rows[0];
        NetworkLine last = view.Rows[^1];
        Rows().First().DataContext.Should().BeSameAs(first);
        Rows().Count().Should().BeLessThan(32);
        dialog.GetVisualDescendants().OfType<ProgressBar>().Count().Should().BeInRange(1, 16);

        var scroll = dialog.FindControl<ScrollViewer>("AssignmentScroller")!;
        scroll.Bounds.Width.Should().BeLessThanOrEqualTo(dialog.ClientSize.Width);
        scroll.Extent.Width.Should().BeGreaterThan(scroll.Viewport.Width);
        scroll.Offset = new Vector(120, 0);
        Dispatcher.UIThread.RunJobs();
        var header = dialog.FindControl<ScrollViewer>("AssignmentHeader")!;
        header.Offset.X.Should().Be(120);
        var title = header.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "CAN-ID");
        var cell = Rows().First().GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == first.Row.Entry.CanId);
        cell.TranslatePoint(default, dialog)!.Value.X.Should().BeApproximately(title.TranslatePoint(default, dialog)!.Value.X, 0.5);

        scroll.ScrollToEnd();
        Dispatcher.UIThread.RunJobs();
        Rows().Select(b => b.DataContext).Should().Contain(last).And.NotContain(first);

        view.Filter = first.Row.Entry.CanId;
        Dispatcher.UIThread.RunJobs();
        Rows().Single().RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        (await result).Should().BeSameAs(first);
    }

    [AvaloniaFact]
    public async Task The_folder_view_replaces_the_welcome_page_and_shows_the_totals_and_one_row_for_each_file()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        window.FindControl<FolderSummaryView>("FolderPanel")!.IsVisible.Should().BeFalse();

        await viewModel.ValidateFolderAsync(MakeFolder());
        Dispatcher.UIThread.RunJobs();

        window.FindControl<FolderSummaryView>("FolderPanel")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<Grid>("WelcomePanel")!.IsVisible.Should().BeFalse();
        window.FindControl<Grid>("DocumentPanel")!.IsVisible.Should().BeFalse();
        Text(window, "FolderTitle").Should().Be("devices");
        Text(window, "TotalFiles").Should().Be("3");
        Text(window, "TotalFilesWithErrors").Should().Be("1");
        Text(window, "TotalClean").Should().Be("1");
        Text(window, "TotalUnreadable").Should().Be("1");
        Text(window, "TotalErrors").Should().Be(viewModel.FolderSummary!.Totals.Errors.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Text(window, "ProgressLabel").Should().Be("Done. Files checked: 3");
        Part<ProgressBar>(window, "FolderProgress")!.IsVisible.Should().BeFalse("the run is over");
        Part<Button>(window, "CancelFolderButton")!.IsVisible.Should().BeFalse();
        Part<Button>(window, "ExportFolderButton")!.Command!.CanExecute(null).Should().BeTrue();

        ListBox rows = Part<ListBox>(window, "FolderRows")!;
        rows.ItemCount.Should().Be(3);
        string[] texts = [.. rows.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty)];
        texts.Should().Contain(["broken-node.dcf", "sample-device.eds", "sub/malformed.xdd", "Unreadable", "Errors", "No findings", "XDD", "EDS", "DCF"]);
        Part<TextBlock>(window, "EmptyLabel")!.IsVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task The_folder_view_counts_excluded_files_and_names_the_configuration()
    {
        string folder = MakeFolder();
        Directory.CreateDirectory(Path.Join(folder, "vendor"));
        File.Copy(Path.Join(AppContext.BaseDirectory, "TestData", "sample-device.eds"), Path.Join(folder, "vendor", "theirs.eds"));
        string config = Path.Join(folder, "edsdcf-check.json");
        File.WriteAllText(config, """{ "exclude": [ "vendor/**" ] }""");
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();

        await viewModel.ValidateFolderAsync(folder);
        Dispatcher.UIThread.RunJobs();

        Text(window, "TotalFiles").Should().Be("4");
        Text(window, "TotalExcluded").Should().Be("1");
        Text(window, "TotalUnreadable").Should().Be("1", "an excluded file is not an unreadable one");
        TextBlock label = Part<TextBlock>(window, "ConfigurationLabel");
        label.IsEffectivelyVisible.Should().BeTrue();
        label.Text.Should().Contain(config);
        string[] texts = [.. Part<ListBox>(window, "FolderRows")!.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty)];
        texts.Should().Contain(["vendor/theirs.eds", "Excluded"]);
    }

    [AvaloniaFact]
    public async Task The_folder_view_shows_no_configuration_line_without_a_configuration()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();

        await viewModel.ValidateFolderAsync(MakeFolder());
        Dispatcher.UIThread.RunJobs();

        Part<TextBlock>(window, "ConfigurationLabel").IsEffectivelyVisible.Should().BeFalse();
        Text(window, "TotalExcluded").Should().Be("0");
    }

    [AvaloniaFact]
    public async Task The_filter_hides_the_files_without_findings()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.ValidateFolderAsync(MakeFolder());

        Part<CheckBox>(window, "OnlyFindingsCheck")!.IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Part<ListBox>(window, "FolderRows")!.ItemCount.Should().Be(2);
        viewModel.FolderSummary!.Rows.Should().OnlyContain(r => r.HasFindings);
    }

    [AvaloniaFact]
    public async Task Enter_and_the_button_of_a_row_open_the_file_as_a_tab_and_the_page_gives_way()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.ValidateFolderAsync(MakeFolder());
        Dispatcher.UIThread.RunJobs();
        ListBox rows = Part<ListBox>(window, "FolderRows")!;
        rows.SelectedItem = viewModel.FolderSummary!.Rows.Single(r => r.RelativePath == "sample-device.eds");
        Dispatcher.UIThread.RunJobs();

        rows.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, PhysicalKey = PhysicalKey.Enter });
        await WaitForTabAsync(viewModel, 1);

        viewModel.Documents.Should().ContainSingle().Which.Title.Should().Be("sample-device.eds");
        window.FindControl<FolderSummaryView>("FolderPanel")!.IsEffectivelyVisible.Should().BeFalse();
        window.FindControl<Grid>("DocumentPanel")!.IsEffectivelyVisible.Should().BeTrue();

        viewModel.SwitchViewCommand.Execute(ShellView.Folder);
        Dispatcher.UIThread.RunJobs();
        Button open = window.FindControl<FolderSummaryView>("FolderPanel")!.GetVisualDescendants().OfType<Button>()
            .First(b => b.CommandParameter is FolderRowViewModel { RelativePath: "broken-node.dcf" });
        open.Command!.Execute(open.CommandParameter);
        await WaitForTabAsync(viewModel, 2);

        viewModel.Documents.Select(d => d.Title).Should().Equal("sample-device.eds", "broken-node.dcf");
    }

    // Opening a file is asynchronous; the commands of the view start it and do not return the task.
    private static async Task WaitForTabAsync(MainWindowViewModel viewModel, int count)
    {
        // Bounded by time, not by a number of turns: how many turns an open takes depends on the
        // machine, and a slow runner needs more of them than a fast one.
        long deadline = Environment.TickCount64 + 20_000;
        while (viewModel.Documents.Count < count && Environment.TickCount64 < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5);
        }

        // The tab is there before its findings: the check still reads files of the folder, the EDS a DCF names too.
        await (viewModel.FolderSummary!.OpenRowCommand.ExecutionTask ?? Task.CompletedTask);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task The_close_button_ends_the_page()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.ValidateFolderAsync(MakeFolder());
        Dispatcher.UIThread.RunJobs();

        Button close = Part<Button>(window, "CloseFolderButton")!;
        close.Command!.Execute(close.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        window.FindControl<FolderSummaryView>("FolderPanel")!.IsEffectivelyVisible.Should().BeFalse();
        window.FindControl<Grid>("FolderEmptyPanel")!.IsEffectivelyVisible.Should().BeTrue("the folder view stays in front and shows its empty state");
        window.FindControl<Grid>("WelcomePanel")!.IsEffectivelyVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task A_conflict_between_two_devices_is_shown_above_the_table_and_its_button_opens_the_file()
    {
        string folder = MakeFolder();
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.ValidateFolderAsync(folder);
        Dispatcher.UIThread.RunJobs();
        Part<Border>(window, "NetworkPanel").IsVisible.Should().BeFalse("there is one configuration only");

        foreach (string name in new[] { "valve-1.dcf", "valve-2.dcf" })
        {
            File.Copy(Path.Join(AppContext.BaseDirectory, "TestData", "sample-nodeid.dcf"), Path.Join(folder, name));
        }

        await viewModel.ValidateFolderAsync(folder);
        Dispatcher.UIThread.RunJobs();

        Part<Border>(window, "NetworkPanel").IsEffectivelyVisible.Should().BeTrue();
        Text(window, "NetworkLabel").Should().Contain("Conflicts: 1");
        Part<Button>(window, "ExportNetworkDbcButton").IsEffectivelyEnabled.Should().BeTrue();

        // The smallest window still shows files below the conflicts.
        (window.Width, window.Height) = (window.MinWidth, window.MinHeight);
        Dispatcher.UIThread.RunJobs();
        Part<ListBox>(window, "FolderRows").Bounds.Height.Should().BeGreaterThan(40, "that is a row and more");

        Button[] places = [.. Part<ItemsControl>(window, "ConflictRows").GetVisualDescendants().OfType<Button>()];
        places.Should().HaveCount(3, "the broken node has the same node-ID").And.OnlyContain(b => b.IsEffectivelyVisible);
        places[2].Command!.Execute(places[2].CommandParameter);
        await Task.Yield();
        Dispatcher.UIThread.RunJobs();
        viewModel.FolderSummary!.OpenPlaceCommand.ExecutionTask.Should().NotBeNull();
        await viewModel.FolderSummary.OpenPlaceCommand.ExecutionTask!;
        viewModel.SelectedTab!.Document.FileName.Should().Be("valve-2.dcf");
    }
}

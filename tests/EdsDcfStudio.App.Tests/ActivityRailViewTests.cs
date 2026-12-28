using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

public sealed class ActivityRailViewTests : IDisposable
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

    private static string TestFile(string name) => Path.Join(AppContext.BaseDirectory, "TestData", name);

    private static void Press(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
    }

    // A folder with a file that has errors: the sample node without its vendor and product names.
    private string MakeFolderWithErrors()
    {
        string folder = Path.Join(_root, "devices");
        Directory.CreateDirectory(folder);
        File.WriteAllLines(
            Path.Join(folder, "broken-node.dcf"),
            File.ReadLines(TestFile("sample-node.dcf"))
                .Where(l => !l.StartsWith("VendorName=", StringComparison.Ordinal) && !l.StartsWith("ProductName=", StringComparison.Ordinal)));
        return folder;
    }

    private static Button Documents(Window window) => window.FindControl<Button>("RailDocumentsButton")!;

    private static Button Folder(Window window) => window.FindControl<Button>("RailFolderButton")!;

    // What a click does: the button runs its command with its parameter.
    private static void Click(Button button)
    {
        button.Command!.CanExecute(button.CommandParameter).Should().BeTrue();
        button.Command.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void The_rail_has_a_button_for_each_view_with_an_accessible_name_and_a_tooltip_that_names_the_shortcut()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();

        window.FindControl<Border>("ActivityRail")!.IsEffectivelyVisible.Should().BeTrue();
        AutomationProperties.GetName(Documents(window)).Should().Be("Documents");
        AutomationProperties.GetName(Folder(window)).Should().Be("Folder validation");
        ToolTip.GetTip(Documents(window)).Should().Be(viewModel.DocumentsRailTooltip).And.BeOfType<string>().Which.Should().StartWith("Documents (").And.EndWith("1)");
        ToolTip.GetTip(Folder(window)).Should().Be(viewModel.FolderRailTooltip).And.BeOfType<string>().Which.Should().StartWith("Folder validation (").And.EndWith("2)");
        Documents(window).Focusable.Should().BeTrue();
        Documents(window).IsTabStop.Should().BeTrue();
        Folder(window).Focusable.Should().BeTrue();
        Folder(window).IsTabStop.Should().BeTrue();
    }

    [AvaloniaFact]
    public void The_rail_sits_between_the_command_bar_and_the_status_bar_at_the_left_edge_and_marks_the_view_in_front()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        Border rail = window.FindControl<Border>("ActivityRail")!;

        rail.Bounds.X.Should().Be(0);
        rail.Bounds.Top.Should().BeGreaterThan(0, "the command bar is above");
        rail.Bounds.Bottom.Should().BeLessThan(window.Bounds.Height, "the status bar is below");
        rail.Bounds.Width.Should().BeLessThan(80);
        rail.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Should().Equal("Documents", "Folder", "Compare", "Migration");
        Documents(window).Classes.Contains("active").Should().BeTrue();
        Folder(window).Classes.Contains("active").Should().BeFalse();

        Click(Folder(window));

        viewModel.ActiveView.Should().Be(ShellView.Folder);
        Documents(window).Classes.Contains("active").Should().BeFalse();
        Folder(window).Classes.Contains("active").Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Clicking_a_button_switches_the_content_and_the_tab_strip_belongs_to_the_documents()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        Dispatcher.UIThread.RunJobs();
        window.FindControl<Grid>("DocumentPanel")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<ListBox>("DocumentTabs")!.IsEffectivelyVisible.Should().BeTrue();

        Click(Folder(window));

        window.FindControl<Grid>("DocumentPanel")!.IsEffectivelyVisible.Should().BeFalse();
        window.FindControl<ListBox>("DocumentTabs")!.IsEffectivelyVisible.Should().BeFalse("the tab strip is not shown in the folder view");
        window.FindControl<Grid>("FolderEmptyPanel")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<TextBox>("SearchBox")!.IsEffectivelyVisible.Should().BeFalse("a document command is not offered in the folder view");
        window.FindControl<Button>("ValidateButton")!.IsEffectivelyVisible.Should().BeFalse();
        window.FindControl<Button>("FolderEmptyButton")!.IsEffectivelyVisible.Should().BeTrue();

        Click(Documents(window));

        window.FindControl<Grid>("DocumentPanel")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<ListBox>("DocumentTabs")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<Grid>("FolderEmptyPanel")!.IsEffectivelyVisible.Should().BeFalse();
        viewModel.Documents.Should().ContainSingle();
    }

    [AvaloniaFact]
    public void The_empty_state_says_what_the_view_does_and_offers_to_validate_a_folder()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        window.FindControl<Grid>("FolderEmptyPanel")!.IsEffectivelyVisible.Should().BeFalse();

        Click(Folder(window));

        window.FindControl<Grid>("FolderEmptyPanel")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<FolderSummaryView>("FolderPanel")!.IsEffectivelyVisible.Should().BeFalse();
        window.FindControl<Grid>("WelcomePanel")!.IsEffectivelyVisible.Should().BeFalse();
        window.FindControl<TextBlock>("FolderEmptyText")!.Text.Should().StartWith("Validate every device description in a folder");
        Button validate = window.FindControl<Button>("FolderEmptyButton")!;
        validate.IsEffectivelyVisible.Should().BeTrue();
        validate.Command.Should().BeSameAs(viewModel.ValidateFolderCommand);
    }

    [AvaloniaFact]
    public async Task A_run_with_errors_leaves_a_dot_on_the_folder_button_while_the_documents_are_in_front()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        Avalonia.Controls.Shapes.Ellipse dot = window.FindControl<Avalonia.Controls.Shapes.Ellipse>("RailFolderErrorDot")!;
        ProgressBar activity = window.FindControl<ProgressBar>("RailFolderActivity")!;
        dot.IsEffectivelyVisible.Should().BeFalse();
        activity.IsEffectivelyVisible.Should().BeFalse();

        await viewModel.ValidateFolderAsync(MakeFolderWithErrors());
        Dispatcher.UIThread.RunJobs();

        dot.IsEffectivelyVisible.Should().BeFalse("the summary is in front");

        Click(Documents(window));

        dot.IsEffectivelyVisible.Should().BeTrue();
        activity.IsEffectivelyVisible.Should().BeFalse("the run is over");

        Click(Folder(window));

        dot.IsEffectivelyVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Ctrl_1_and_Ctrl_2_switch_the_views()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        Dispatcher.UIThread.RunJobs();

        Press(window, Key.D2, RawInputModifiers.Control);

        viewModel.ActiveView.Should().Be(ShellView.Folder);
        window.FindControl<Grid>("FolderEmptyPanel")!.IsEffectivelyVisible.Should().BeTrue();

        Press(window, Key.D1, RawInputModifiers.Control);

        viewModel.ActiveView.Should().Be(ShellView.Documents);
        window.FindControl<Grid>("DocumentPanel")!.IsEffectivelyVisible.Should().BeTrue();
    }

    [AvaloniaFact]
    public void A_rail_button_is_operated_with_Enter_and_Space()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        Folder(window).Focus().Should().BeTrue();

        Press(window, Key.Enter);

        viewModel.ActiveView.Should().Be(ShellView.Folder);

        Documents(window).Focus().Should().BeTrue();
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        viewModel.ActiveView.Should().Be(ShellView.Documents);
    }

    [AvaloniaFact]
    public async Task The_close_key_in_the_folder_view_closes_the_summary_and_does_nothing_on_the_empty_state()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.ValidateFolderAsync(MakeFolderWithErrors());
        Dispatcher.UIThread.RunJobs();

        Press(window, Key.W, RawInputModifiers.Control);

        viewModel.FolderSummary.Should().BeNull();
        viewModel.ActiveView.Should().Be(ShellView.Folder);
        window.FindControl<Grid>("FolderEmptyPanel")!.IsEffectivelyVisible.Should().BeTrue();

        Press(window, Key.W, RawInputModifiers.Control);

        viewModel.ActiveView.Should().Be(ShellView.Folder);
    }
}

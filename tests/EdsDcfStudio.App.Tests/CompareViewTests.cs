using Avalonia;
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

public sealed class CompareViewTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static string TestFile(string name) => Path.Join(AppContext.BaseDirectory, "TestData", name);

    private async Task<(MainWindow Window, MainWindowViewModel ViewModel)> ShowTwoDocumentsAsync()
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_root, "settings.json")).BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");
        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        string other = Path.Join(_root, "other.eds");
        File.WriteAllText(other, File.ReadAllText(TestFile("sample-device.eds")).Replace("ProductName=", "ProductName=New ", StringComparison.Ordinal));
        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        await viewModel.OpenFileAsync(other);
        Dispatcher.UIThread.RunJobs();
        return (window, viewModel);
    }

    private static CompareView View(Window window) => window.FindControl<CompareView>("ComparePanel")!;

    [AvaloniaFact]
    public async Task Ctrl_3_shows_the_comparison_with_the_open_documents_on_both_sides()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await ShowTwoDocumentsAsync();
        View(window).IsEffectivelyVisible.Should().BeFalse();

        window.KeyPress(Key.D3, RawInputModifiers.Control, PhysicalKey.Digit3, "3");
        Dispatcher.UIThread.RunJobs();
        await viewModel.Compare.Running;
        Dispatcher.UIThread.RunJobs();

        CompareView view = View(window);
        view.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<Grid>("DocumentPanel")!.IsEffectivelyVisible.Should().BeFalse();
        window.FindControl<Button>("RailCompareButton")!.Classes.Should().Contain("active");
        view.FindControl<Button>("ExportCompareButton")!.Command.Should().BeSameAs(viewModel.ExportCompareReportCommand);
        view.FindControl<ComboBox>("LeftBox")!.SelectedItem.Should().BeSameAs(viewModel.Compare.Left).And.NotBeNull();
        view.FindControl<ComboBox>("RightBox")!.SelectedItem.Should().BeSameAs(viewModel.Compare.Right).And.NotBeNull();
        string?[] texts = [.. view.FindControl<ListBox>("CompareRows")!.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)];
        texts.Should().Contain(["Changed", "[DeviceInfo]", "ProductName"]);
    }

    [AvaloniaFact]
    public async Task Closing_a_document_keeps_the_choice_in_the_lists()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await ShowTwoDocumentsAsync();
        viewModel.SwitchViewCommand.Execute(ShellView.Compare);
        Dispatcher.UIThread.RunJobs();

        await viewModel.CloseDocumentCommand.ExecuteAsync(viewModel.Compare.Left!.Document);
        viewModel.SwitchViewCommand.Execute(ShellView.Compare);
        await viewModel.Compare.Running;
        Dispatcher.UIThread.RunJobs();

        viewModel.Compare.Left!.Title.Should().Be("sample-device.eds");
        View(window).FindControl<ComboBox>("LeftBox")!.SelectedItem.Should().BeSameAs(viewModel.Compare.Left);
        View(window).FindControl<ComboBox>("RightBox")!.SelectedItem.Should().BeSameAs(viewModel.Compare.Right);
        viewModel.Compare.HasResult.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Swapping_moves_the_choice_of_both_lists()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await ShowTwoDocumentsAsync();
        viewModel.SwitchViewCommand.Execute(ShellView.Compare);
        Dispatcher.UIThread.RunJobs();

        View(window).FindControl<Button>("SwapButton")!.Command!.Execute(null);
        await viewModel.Compare.Running;
        Dispatcher.UIThread.RunJobs();

        ((CompareSourceViewModel)View(window).FindControl<ComboBox>("LeftBox")!.SelectedItem!).Title.Should().Be("other.eds");
        ((CompareSourceViewModel)View(window).FindControl<ComboBox>("RightBox")!.SelectedItem!).Title.Should().Be("sample-device.eds");
    }
}

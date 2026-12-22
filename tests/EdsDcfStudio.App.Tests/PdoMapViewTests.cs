using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Controls;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

public sealed class PdoMapViewTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private async Task<(MainWindow Window, DocumentViewModel Document)> ShowAsync()
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_root, "settings.json")).BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");
        var window = new MainWindow { DataContext = viewModel, Width = 1240, Height = 800 };
        window.Show();
        await viewModel.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", "pdo-drive.eds"));
        Dispatcher.UIThread.RunJobs();
        return (window, viewModel.ActiveDocument!);
    }

    [AvaloniaFact]
    public async Task The_button_shows_the_PDOs_beside_the_tree_and_beside_the_table()
    {
        (MainWindow window, DocumentViewModel document) = await ShowAsync();
        Border pane = window.FindControl<Border>("PdoPane")!;
        pane.IsEffectivelyVisible.Should().BeFalse();

        window.FindControl<Control>("PdosButton")!.SetValue(Avalonia.Controls.Primitives.ToggleButton.IsCheckedProperty, true);
        Dispatcher.UIThread.RunJobs();

        document.ShowPdos.Should().BeTrue();
        pane.IsEffectivelyVisible.Should().BeTrue();
        Grid.GetColumn(pane).Should().Be(2);
        window.FindControl<Control>("DeviceSummary")!.IsEffectivelyVisible.Should().BeFalse();

        document.IsTableView = true;
        Dispatcher.UIThread.RunJobs();

        Grid.GetColumn(pane).Should().Be(4);
        pane.Bounds.Width.Should().BeGreaterThan(200);
    }

    [AvaloniaFact]
    public async Task The_blocks_are_as_wide_as_the_bits_they_take()
    {
        (MainWindow window, DocumentViewModel document) = await ShowAsync();
        document.ShowPdos = true;
        Dispatcher.UIThread.RunJobs();

        ItemsControl frame = window.GetVisualDescendants().OfType<ItemsControl>()
            .First(i => i.Classes.Contains("frame") && i.DataContext is PdoViewModel { Title: "RPDO 1" });
        BitPanel panel = frame.GetVisualDescendants().OfType<BitPanel>().Single();
        double bit = panel.Bounds.Width / 64;

        bit.Should().BeGreaterThan(3);
        panel.Children.Select(c => c.Bounds.Left).Should().SatisfyRespectively(
            first => first.Should().Be(0),
            second => second.Should().BeApproximately(16 * bit, 1),
            free => free.Should().BeApproximately(48 * bit, 1));
        panel.Children[^1].Bounds.Right.Should().BeApproximately(panel.Bounds.Width, 1);
    }

    [AvaloniaFact]
    public async Task A_click_on_a_block_selects_the_entry()
    {
        (MainWindow window, DocumentViewModel document) = await ShowAsync();
        document.ShowPdos = true;
        Dispatcher.UIThread.RunJobs();

        Button block = window.GetVisualDescendants().OfType<Button>()
            .First(b => b.Classes.Contains("block") && b.DataContext is PdoEntryViewModel { Address: "0x607A:00" });
        block.Command!.Execute(block.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        document.SelectedEntry!.FullAddress.Should().Be("0x1600:02");
        block.Classes.Should().Contain("selected");
    }

    [AvaloniaFact]
    public async Task Entries_with_findings_carry_the_mark_of_the_tree()
    {
        (MainWindow window, DocumentViewModel document) = await ShowAsync();
        document.ShowPdos = true;
        Dispatcher.UIThread.RunJobs();

        PdoMapView view = window.GetVisualDescendants().OfType<PdoMapView>().Single();
        view.GetVisualDescendants().OfType<FindingMark>()
            .Where(m => m.FindControl<Control>("ErrorMark")!.IsEffectivelyVisible)
            .Select(m => ((ObjectEntryViewModel)m.DataContext!).FullAddress)
            .Should().Equal("0x1602", "0x1602:04", "0x1A01", "0x1A05", "0x1A05:01");
    }
}

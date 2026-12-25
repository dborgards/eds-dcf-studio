using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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

    [AvaloniaFact]
    public async Task Alt_and_an_arrow_take_the_chosen_row_over_and_the_keyboard_stays_in_the_list()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await ShowTwoDocumentsAsync();
        foreach (ushort index in new ushort[] { 0x1017, 0x2000 })
        {
            viewModel.ActiveDocument!.GoTo(index, null);
            viewModel.ActiveDocument.Run(StructureAction.Remove);
        }

        viewModel.SwitchViewCommand.Execute(ShellView.Compare);
        await viewModel.Compare.Running;
        window.FindControl<Button>("UndoButton")!.IsVisible.Should().BeFalse("nothing was taken over");
        ListBox rows = View(window).FindControl<ListBox>("CompareRows")!;
        viewModel.Compare.SelectedRow = viewModel.Compare.Rows.Single(r => r.Address == "0x1017");
        Dispatcher.UIThread.RunJobs();
        rows.ContainerFromItem(viewModel.Compare.SelectedRow)!.Focus();

        window.KeyPress(Key.Right, RawInputModifiers.Alt, PhysicalKey.ArrowRight, null);
        await viewModel.Compare.Running;
        Dispatcher.UIThread.RunJobs();

        viewModel.Compare.Rows.Where(r => r.IsObject).Select(r => r.Address).Should().Equal("0x2000");
        viewModel.Compare.SelectedRow!.Address.Should().Be("0x2000");
        rows.ContainerFromItem(viewModel.Compare.SelectedRow)!.IsKeyboardFocusWithin.Should().BeTrue();
        window.FindControl<Button>("UndoButton")!.IsVisible.Should().BeTrue();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Several_chosen_rows_are_taken_over_together_with_the_keyboard()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await ShowTwoDocumentsAsync();
        foreach (ushort index in new ushort[] { 0x1000, 0x1017, 0x2000 })
        {
            viewModel.ActiveDocument!.GoTo(index, null);
            viewModel.ActiveDocument.Run(StructureAction.Remove);
        }

        viewModel.SwitchViewCommand.Execute(ShellView.Compare);
        await viewModel.Compare.Running;
        Dispatcher.UIThread.RunJobs();
        ListBox rows = View(window).FindControl<ListBox>("CompareRows")!;
        TextBlock label = View(window).FindControl<TextBlock>("TakeSeveralLabel")!;
        label.Text.Should().Be($"All shown: {viewModel.Compare.Rows.Count}");
        rows.SelectedItem = viewModel.Compare.Rows.Single(r => r.Address == "0x2000");
        rows.SelectedItems!.Add(viewModel.Compare.Rows.Single(r => r.Address == "0x1000"));
        label.Text.Should().Be("Selected: 2");
        viewModel.Compare.SelectedRows.Select(r => r.Address).Should().Equal("0x1000", "0x2000");
        rows.ContainerFromItem(viewModel.Compare.SelectedRows[0])!.Focus();

        window.KeyPress(Key.Right, RawInputModifiers.Alt, PhysicalKey.ArrowRight, null);
        await viewModel.Compare.Running;
        Dispatcher.UIThread.RunJobs();

        viewModel.Compare.Rows.Where(r => r.IsObject).Select(r => r.Address).Should().Equal("0x1017");
        rows.ContainerFromItem(viewModel.Compare.SelectedRow!)!.IsKeyboardFocusWithin.Should().BeTrue();
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_compatibility_switch_shows_the_verdict_and_the_rating_of_each_row()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await ShowTwoDocumentsAsync();
        viewModel.ActiveDocument!.GoTo(0x2000, null);
        viewModel.ActiveDocument.Run(StructureAction.Remove);
        viewModel.SwitchViewCommand.Execute(ShellView.Compare);
        await viewModel.Compare.Running;
        Dispatcher.UIThread.RunJobs();
        CompareView view = View(window);
        view.FindControl<StackPanel>("CompatibilityPanel")!.IsEffectivelyVisible.Should().BeFalse();

        view.FindControl<ToggleButton>("CompatibilityToggle")!.IsChecked = true;
        await viewModel.Compare.Running;
        Dispatcher.UIThread.RunJobs();

        view.FindControl<StackPanel>("CompatibilityPanel")!.IsEffectivelyVisible.Should().BeTrue();
        TextBlock verdict = view.FindControl<TextBlock>("CompatibilityLabel")!;
        verdict.Text.Should().Be(viewModel.Compare.CompatibilityText);
        verdict.Classes.Should().Contain("breaking");
        TextBlock[] impacts = [.. view.FindControl<ListBox>("CompareRows")!.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("impact"))];
        impacts.Select(t => t.Text).Should().Equal("Breaking", "Editorial");
        impacts[0].Classes.Should().Contain("breaking");
        impacts[1].Classes.Should().NotContain("breaking");
    }

    [AvaloniaFact]
    public async Task Each_machine_has_its_verdict_in_the_list_and_the_chosen_one_rates_the_rows()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await ShowTwoDocumentsAsync();
        viewModel.ActiveDocument!.GoTo(0x2000, null);
        viewModel.ActiveDocument.Run(StructureAction.Remove);
        viewModel.SwitchViewCommand.Execute(ShellView.Compare);
        await viewModel.Compare.Running;
        CompareView view = View(window);
        view.FindControl<StackPanel>("ConfigurationsPanel")!.IsEffectivelyVisible.Should().BeFalse();

        viewModel.Compare.RateCompatibility = true;
        await viewModel.Compare.AddConfigurationsAsync([TestFile("sample-node.dcf")]);
        Dispatcher.UIThread.RunJobs();

        view.FindControl<StackPanel>("ConfigurationsPanel")!.IsEffectivelyVisible.Should().BeTrue();
        ListBox list = view.FindControl<ListBox>("ConfigurationList")!;
        list.ItemCount.Should().Be(2);
        list.SelectedIndex.Should().Be(0);
        list.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "RemoveConfigurationButton").Select(b => b.IsEffectivelyVisible).Should().Equal(false, true);

        list.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        view.FindControl<TextBlock>("CompatibilityLabel")!.Text.Should().Be(viewModel.Compare.CompatibilityText);
        viewModel.Compare.SelectedConfiguration!.Title.Should().Be("sample-node.dcf");

        list.GetVisualDescendants().OfType<Button>().Last(b => b.Name == "RemoveConfigurationButton").Command!.Execute(viewModel.Compare.SelectedConfiguration);
        Dispatcher.UIThread.RunJobs();
        list.ItemCount.Should().Be(1);
        list.SelectedIndex.Should().Be(0);
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.Services;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

public sealed class MigrationViewTests : IDisposable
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

    private readonly PathPicker _picker = new();

    private static async Task SettleAsync(MainWindowViewModel viewModel)
    {
        Dispatcher.UIThread.RunJobs();
        await viewModel.Migration.Running;
        Dispatcher.UIThread.RunJobs();
    }

    private async Task<(MainWindow Window, MainWindowViewModel ViewModel, MigrationView View)> ShowAsync(string language = "en", double width = 1240, double height = 900)
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_root, "settings.json")).AddSingleton<IFilePickerService>(_picker).BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == language);
        var window = new MainWindow { DataContext = viewModel, Width = width, Height = height };
        window.Show();
        await viewModel.OpenFileAsync(TestFile("machine-4711.dcf"));
        await viewModel.OpenFileAsync(TestFile("valve-2.0.eds"));
        Dispatcher.UIThread.RunJobs();
        window.KeyPress(Key.D4, RawInputModifiers.Control, PhysicalKey.Digit4, "4");
        await SettleAsync(viewModel);
        return (window, viewModel, window.FindControl<MigrationView>("MigrationPanel")!);
    }

    [AvaloniaFact]
    public async Task Ctrl_4_shows_what_becomes_of_the_open_DCF()
    {
        (MainWindow window, MainWindowViewModel viewModel, MigrationView view) = await ShowAsync();

        view.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<Grid>("DocumentPanel")!.IsEffectivelyVisible.Should().BeFalse();
        window.FindControl<Button>("RailMigrateButton")!.Classes.Should().Contain("active");
        view.FindControl<ComboBox>("ConfigurationBox")!.SelectedItem.Should().BeSameAs(viewModel.Migration.Configuration.Selected).And.NotBeNull();
        view.FindControl<ComboBox>("OldSheetBox")!.SelectedItem.Should().BeSameAs(viewModel.Migration.OldSheet.Selected).And.NotBeNull();
        view.FindControl<ComboBox>("NewSheetBox")!.SelectedItem.Should().BeSameAs(viewModel.Migration.NewSheet.Selected).And.NotBeNull();
        view.FindControl<Button>("ExportMigrationButton")!.Command.Should().BeSameAs(viewModel.ExportMigrationReportCommand);
        view.FindControl<Button>("CreateMigratedButton")!.IsEffectivelyEnabled.Should().BeFalse();
        string?[] texts = [.. view.FindControl<ListBox>("MigrationRows")!.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)];
        texts.Should().Contain(["Default changed", "Ramp time", "100", "?"]);
    }

    [AvaloniaFact]
    public async Task The_chosen_rows_are_decided_in_the_panel()
    {
        (MainWindow window, MainWindowViewModel viewModel, MigrationView view) = await ShowAsync();
        ListBox rows = view.FindControl<ListBox>("MigrationRows")!;
        view.FindControl<StackPanel>("RulePanel")!.IsEffectivelyVisible.Should().BeFalse();

        rows.SelectAll();
        Dispatcher.UIThread.RunJobs();
        viewModel.Migration.SelectedRows.Should().Equal(viewModel.Migration.Rows);
        view.FindControl<TextBox>("OtherBox")!.IsEffectivelyVisible.Should().BeFalse();
        view.FindControl<Button>("TakeDefaultButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        view.FindControl<Button>("CreateMigratedButton")!.IsEffectivelyEnabled.Should().BeTrue();

        rows.SelectedItem = viewModel.Migration.Rows.First(r => r.Address.StartsWith("0x2001", StringComparison.Ordinal));
        Dispatcher.UIThread.RunJobs();
        view.FindControl<StackPanel>("RulePanel")!.IsEffectivelyVisible.Should().BeTrue();
        TextBox other = view.FindControl<TextBox>("OtherBox")!;
        other.Focus();
        other.Text = "120";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        viewModel.Migration.SelectedRow!.NewValue.Should().Be("120");

        view.FindControl<Button>("CreateMigratedButton")!.Command!.Execute(null);
        viewModel.ActiveDocument!.Title.Should().Be("machine-4711-migrated.dcf");
    }

    [AvaloniaTheory]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("ja")]
    public async Task In_the_smallest_window_everything_has_its_place(string language)
    {
        (MainWindow window, MainWindowViewModel viewModel, MigrationView view) = await ShowAsync(language, 900, 560);
        viewModel.Migration.SelectedRow = viewModel.Migration.Rows.First(r => r.IsOpen);
        Dispatcher.UIThread.RunJobs();

        view.FindControl<ListBox>("MigrationRows")!.Bounds.Height.Should().BeGreaterThan(150);
        foreach (string name in new[] { "ConfigurationFileButton", "OldSheetFileButton", "NewSheetFileButton", "ChooseRulesButton", "CreateMigratedButton", "ExportMigrationButton", "KeepButton", "TakeOtherButton" })
        {
            Button button = view.FindControl<Button>(name)!;
            Point corner = button.TranslatePoint(new Point(button.Bounds.Width, button.Bounds.Height), window)!.Value;
            corner.X.Should().BeLessThanOrEqualTo(window.ClientSize.Width, name);
            button.Bounds.Width.Should().BeGreaterThan(15, name);
        }
    }

    private async Task AddAsync(MainWindowViewModel viewModel, MigrationView view, int count)
    {
        // Copies, because the new files are written beside them.
        _picker.Configurations = [.. Enumerable.Range(1, count).Select(i => Path.Join(_root, $"node-{i}.dcf"))];
        Directory.CreateDirectory(_root);
        File.Copy(TestFile("valve-1.0.eds"), Path.Join(_root, "valve-1.0.eds"));
        foreach (string path in _picker.Configurations)
        {
            File.Copy(TestFile("machine-4711.dcf"), path);
        }

        await ((IAsyncRelayCommand)view.FindControl<Button>("AddConfigurationsButton")!.Command!).ExecuteAsync(null);
        await SettleAsync(viewModel);
    }

    [AvaloniaFact]
    public async Task Several_configurations_are_a_list_above_the_parameters()
    {
        (MainWindow window, MainWindowViewModel viewModel, MigrationView view) = await ShowAsync();
        view.FindControl<Border>("BatchPanel")!.IsEffectivelyVisible.Should().BeFalse();

        await AddAsync(viewModel, view, 2);

        view.FindControl<Border>("BatchPanel")!.IsEffectivelyVisible.Should().BeTrue();
        ListBox list = view.FindControl<ListBox>("BatchRows")!;
        list.ItemCount.Should().Be(3, "the one that showed is the first");
        list.SelectedItem.Should().BeSameAs(viewModel.Migration.BatchRows[0]);
        list.SelectedIndex = 1;
        await SettleAsync(viewModel);
        viewModel.Migration.Configuration.Selected!.Title.Should().Be("node-1.dcf");
        view.FindControl<ListBox>("MigrationRows")!.SelectAll();
        view.FindControl<Button>("TakeDefaultButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Button share = view.FindControl<Button>("ShareDecisionsButton")!, create = view.FindControl<Button>("CreateBatchButton")!;
        share.IsEffectivelyEnabled.Should().BeTrue();
        create.IsEffectivelyEnabled.Should().BeTrue();
        view.FindControl<Button>("ExportOverviewButton")!.IsEffectivelyEnabled.Should().BeTrue();
        await ((IAsyncRelayCommand)create.Command!).ExecuteAsync(null);
        await SettleAsync(viewModel);
        File.Exists(Path.Join(_root, "node-1-migrated.dcf")).Should().BeTrue();
        list.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Should().Contain("Created as node-1-migrated.dcf");

        view.FindControl<Button>("CloseBatchButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        view.FindControl<Border>("BatchPanel")!.IsEffectivelyVisible.Should().BeFalse();
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("de")]
    [InlineData("fr")]
    public async Task In_the_smallest_window_the_list_leaves_room_for_the_parameters(string language)
    {
        (MainWindow window, MainWindowViewModel viewModel, MigrationView view) = await ShowAsync(language, 900, 560);
        await AddAsync(viewModel, view, 6);

        view.FindControl<ListBox>("MigrationRows")!.Bounds.Height.Should().BeGreaterThan(80);
        foreach (string name in new[] { "AddConfigurationsButton", "CreateBatchButton", "ShareDecisionsButton", "ExportOverviewButton", "CloseBatchButton" })
        {
            Button button = view.FindControl<Button>(name)!;
            button.TranslatePoint(new Point(button.Bounds.Width, 0), window)!.Value.X.Should().BeLessThanOrEqualTo(window.ClientSize.Width, name);
        }

        window.Close();
    }

    [AvaloniaFact]
    public void Without_a_view_model_a_choice_does_nothing()
    {
        var view = new MigrationView();
        var window = new Window { Content = view };
        window.Show();
        ListBox rows = view.FindControl<ListBox>("MigrationRows")!;
        rows.ItemsSource = new[] { "one" };

        rows.SelectedIndex = 0;

        rows.SelectedItem.Should().Be("one");
        window.Close();
    }
}

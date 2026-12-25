using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>The "Convert…" button on the device card and the card of a converted document.</summary>
public sealed class ConversionViewTests : IDisposable
{
    private readonly string _settingsDirectory =
        Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_settingsDirectory))
        {
            Directory.Delete(_settingsDirectory, recursive: true);
        }
    }

    private async Task<(MainWindow Window, MainWindowViewModel ViewModel)> OpenAsync(string file)
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_settingsDirectory, "settings.json"))
            .BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");
        var window = new MainWindow { DataContext = viewModel, Width = 1240, Height = 800 };
        window.Show();
        await viewModel.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", file));
        Dispatcher.UIThread.RunJobs();
        return (window, viewModel);
    }

    [AvaloniaFact]
    public async Task The_device_card_converts_and_the_new_tab_shows_the_differences()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await OpenAsync("convert-device.eds");
        StackPanel section = window.FindControl<StackPanel>("ConversionSection")!;
        section.IsVisible.Should().BeFalse("an opened file has no report");
        Button button = window.FindControl<Button>("ConvertButton")!;
        button.IsEffectivelyVisible.Should().BeTrue();
        button.Content.Should().Be("Convert to XDD…");

        button.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        viewModel.ActiveDocument!.FormatName.Should().Be("XDD");
        section.IsEffectivelyVisible.Should().BeTrue();
        button.Content.Should().Be("Convert to EDS…");
        window.FindControl<TextBlock>("ConversionSummary")!.Text.Should().StartWith("Converted from convert-device.eds.");
        ListBox list = window.FindControl<ListBox>("ConversionEntries")!;
        list.IsEffectivelyVisible.Should().BeFalse();

        window.FindControl<Button>("ConversionExport")!.IsEffectivelyEnabled.Should().BeTrue();

        window.FindControl<Button>("ConversionToggle")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        list.IsEffectivelyVisible.Should().BeTrue();
        list.ItemCount.Should().Be(viewModel.ActiveDocument.Conversion!.Entries.Count);
        ConversionEntryViewModel entry = viewModel.ActiveDocument.Conversion.Entries.First(e => e.Loss.Place == "[2000]");
        list.SelectedItem = entry;
        Dispatcher.UIThread.RunJobs();
        viewModel.ActiveDocument.SelectedEntry!.Index.Should().Be(0x2000);
        list.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Should().Contain("rww → rw");
    }
}

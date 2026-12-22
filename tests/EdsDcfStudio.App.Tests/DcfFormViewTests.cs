using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>The "Create DCF" page and its button on the device card.</summary>
public sealed class DcfFormViewTests : IDisposable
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
    public async Task The_device_card_of_an_EDS_leads_to_the_page_and_the_form_creates_the_DCF()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await OpenAsync("sample-device.eds");
        DcfFormView page = window.FindControl<DcfFormView>("DcfPanel")!;
        page.IsVisible.Should().BeFalse();
        Button button = window.FindControl<Button>("CreateDcfButton")!;
        button.IsEffectivelyVisible.Should().BeTrue();

        button.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        page.IsVisible.Should().BeTrue();
        TextBox nodeId = page.FindControl<TextBox>("NodeIdBox")!;
        nodeId.IsFocused.Should().BeTrue();
        ComboBox rates = page.FindControl<ComboBox>("BitRateBox")!;
        rates.SelectedItem.Should().Be((ushort)250);
        rates.ItemCount.Should().Be(4);
        page.FindControl<TextBlock>("ModifiedNote")!.IsVisible.Should().BeFalse();
        page.FindControl<TextBlock>("NoBitRateHint")!.IsVisible.Should().BeFalse();
        TextBlock refusal = page.FindControl<TextBlock>("NodeIdError")!;
        refusal.IsEffectivelyVisible.Should().BeFalse();

        page.FindControl<Button>("DcfCreateButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        refusal.Text.Should().Be("Enter a node-ID from 1 to 127.");

        nodeId.Text = "5";
        rates.SelectedItem = (ushort)500;
        page.FindControl<TextBox>("NodeNameBox")!.Text = "Valve 5";
        page.FindControl<TextBox>("NetworkNameBox")!.Text = "Plant";
        page.FindControl<TextBox>("NetNumberBox")!.Text = "2";
        page.FindControl<Button>("DcfCreateButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        page.IsVisible.Should().BeFalse();
        viewModel.ActiveDocument!.Document.Commissioning.Should().BeEquivalentTo(
            new { NodeId = (byte)5, Baudrate = (ushort)500, NodeName = "Valve 5", NetworkName = "Plant", NetNumber = 2u });
        window.FindControl<FieldView>("NodeNameField")!.FindControl<SelectableTextBlock>("ValueText")!.Text.Should().Be("Valve 5");
        button.IsEffectivelyVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task A_DCF_has_no_button()
    {
        (MainWindow window, _) = await OpenAsync("sample-node.dcf");

        window.FindControl<Button>("CreateDcfButton")!.IsEffectivelyVisible.Should().BeFalse();
    }
}

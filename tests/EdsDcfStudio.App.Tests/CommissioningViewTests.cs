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

/// <summary>The node of a DCF, edited in the device card.</summary>
public sealed class CommissioningViewTests : IDisposable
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

    private (MainWindow Window, MainWindowViewModel ViewModel) Shell()
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_settingsDirectory, "settings.json"))
            .BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");
        var window = new MainWindow { DataContext = viewModel, Width = 1240, Height = 800 };
        window.Show();
        return (window, viewModel);
    }

    // A DCF of the CiA 401 template for node 5, as "Create DCF…" makes it.
    private (MainWindow Window, MainWindowViewModel ViewModel) Created()
    {
        (MainWindow window, MainWindowViewModel viewModel) = Shell();
        viewModel.NewCommand.Execute(null);
        viewModel.NewDevice.SelectedTemplate = viewModel.NewDevice.Templates.Single(t => t.Specification == "CiA 401");
        viewModel.NewDevice.VendorName = "Test Vendor";
        viewModel.NewDevice.ProductName = "I/O block";
        viewModel.NewDevice.CreateCommand.Execute(null);
        viewModel.CreateDcfCommand.Execute(null);
        viewModel.DcfForm!.NodeIdText = "5";
        viewModel.DcfForm.CreateCommand.Execute(null);
        Settle();
        return (window, viewModel);
    }

    private static void Settle() => Dispatcher.UIThread.RunJobs();

    private static string? Shown(Control view) => view.FindControl<SelectableTextBlock>("ValueText")!.Text;

    [AvaloniaFact]
    public void A_new_node_id_typed_into_the_card_shows_in_the_details_and_in_the_table()
    {
        (MainWindow window, MainWindowViewModel viewModel) = Created();
        DocumentViewModel document = viewModel.ActiveDocument!;
        FieldView nodeId = window.FindControl<FieldView>("NodeIdField")!;
        Shown(nodeId).Should().Be("5");

        nodeId.FindControl<Button>("EditButton")!.Command!.Execute(null);
        Settle();
        TextBox box = nodeId.FindControl<TextBox>("EditBox")!;
        box.Text = "9";
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle();

        Shown(nodeId).Should().Be("9");
        viewModel.StatusText.Should().Be("Node-ID changed to 9. Configured values that followed: 1.");

        document.GoTo(0x1800, 1).Should().BeTrue();
        Settle();
        window.FindControl<FieldView>("DefaultValueField")!.FindControl<SelectableTextBlock>("OtherText")!.Text.Should().Be("0x189 · 393");
        Shown(window.FindControl<FieldView>("ValueField")!).Should().Be("0x189");

        document.IsTableView = true;
        Settle();
        window.FindControl<ListBox>("ObjectRows")!.GetVisualDescendants().OfType<TextBlock>()
            .Select(t => t.Text).Should().Contain("0x189").And.NotContain("0x185");

        document.Undo();
        Settle();
        window.FindControl<ListBox>("ObjectRows")!.GetVisualDescendants().OfType<TextBlock>()
            .Select(t => t.Text).Should().Contain("0x185");
    }

    [AvaloniaFact]
    public async Task The_bit_rate_is_chosen_from_a_list_in_the_card()
    {
        // The sample device supports 125, 250, 500 and 1000 kbit/s.
        (MainWindow window, MainWindowViewModel viewModel) = Shell();
        await viewModel.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", "sample-node.dcf"));
        Settle();
        ChoiceFieldView rate = window.FindControl<ChoiceFieldView>("BitRateField")!;

        rate.FindControl<Button>("EditButton")!.Command!.Execute(null);
        Settle();
        ComboBox box = rate.FindControl<ComboBox>("ChoiceBox")!;
        box.IsDropDownOpen.Should().BeTrue();
        box.SelectedItem.Should().Be("250 kbit/s");
        box.ItemCount.Should().Be(4);
        box.SelectedItem = "125 kbit/s";
        Settle();

        viewModel.ActiveDocument!.Document.Commissioning!.Baudrate.Should().Be(125);
        Shown(rate).Should().Be("125 kbit/s");
    }
}

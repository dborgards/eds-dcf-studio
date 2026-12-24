using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

public sealed class NodeIdsViewTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    // A DCF of the CiA 401 template for node 5, with an UNSIGNED8 that has no result from node-ID 16 on.
    private (MainWindow Window, DocumentViewModel Document) Show()
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_root, "settings.json")).BuildServiceProvider();
        MainWindowViewModel main = services.GetRequiredService<MainWindowViewModel>();
        main.Settings.SelectedLanguage = main.Settings.Languages.Single(l => l.Tag == "en");
        var window = new MainWindow { DataContext = main, Width = 1240, Height = 800 };
        window.Show();
        main.NewCommand.Execute(null);
        main.NewDevice!.SelectedTemplate = main.NewDevice.Templates.First(t => t.Template.Id == "cia401");
        main.NewDevice.VendorName = "Vendor";
        main.NewDevice.CreateCommand.Execute(null);
        DocumentViewModel eds = main.ActiveDocument!;
        eds.GoTo(0x1800, 2);
        eds.SelectedEntry!.DefaultValueField.BeginEdit();
        eds.SelectedEntry.DefaultValueField.EditText = "$NODEID+0xF0";
        eds.SelectedEntry.DefaultValueField.Commit().Should().BeTrue();
        main.CreateDcfCommand.Execute(null);
        main.DcfForm!.NodeIdText = "5";
        main.DcfForm.CreateCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        return (window, main.ActiveDocument!);
    }

    [AvaloniaFact]
    public void The_warning_stands_below_the_node_id_and_opens_the_formulas()
    {
        (MainWindow window, DocumentViewModel document) = Show();
        Control warning = window.FindControl<Control>("NodeIdWarning")!;
        warning.IsEffectivelyVisible.Should().BeFalse();

        document.NodeIdField.BeginEdit();
        document.NodeIdField.EditText = "20";
        document.NodeIdField.Commit().Should().BeTrue();
        Dispatcher.UIThread.RunJobs();

        warning.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<TextBlock>("NodeIdWarningText")!.Text.Should().Contain("0x1800:02");

        Button button = window.FindControl<Button>("NodeIdWarningButton")!;
        button.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Border pane = window.FindControl<Border>("NodeIdsPane")!;
        pane.IsEffectivelyVisible.Should().BeTrue();
        Grid.GetColumn(pane).Should().Be(2);
        window.FindControl<ToggleButton>("NodeIdsButton")!.IsChecked.Should().BeTrue();
        window.GetVisualDescendants().OfType<ListBoxItem>().First(i => i.DataContext is NodeIdRowViewModel)
            .DataContext.Should().BeOfType<NodeIdRowViewModel>().Which.Address.Should().Be("0x1800:02");

        document.IsTableView = true;
        Dispatcher.UIThread.RunJobs();
        Grid.GetColumn(pane).Should().Be(4);
    }
}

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

public sealed class ProfileViewTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private (MainWindow Window, DocumentViewModel Document) Show(double width = 1240)
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_root, "settings.json")).BuildServiceProvider();
        MainWindowViewModel main = services.GetRequiredService<MainWindowViewModel>();
        main.Settings.SelectedLanguage = main.Settings.Languages.Single(l => l.Tag == "en");
        var window = new MainWindow { DataContext = main, Width = width, Height = 800 };
        window.Show();
        main.NewCommand.Execute(null);
        main.NewDevice!.SelectedTemplate = main.NewDevice.Templates.First(t => t.Template.Id == "cia402");
        main.NewDevice.VendorName = "Vendor";
        main.NewDevice.CreateCommand.Execute(null);
        DocumentViewModel document = main.ActiveDocument!;
        document.GoTo(0x6041, null);
        document.Run(StructureAction.Remove);
        Dispatcher.UIThread.RunJobs();
        return (window, document);
    }

    private static ListBoxItem Row(MainWindow window, string index)
        => window.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.DataContext is ProfileObjectViewModel row && row.IndexText == index);

    [AvaloniaFact]
    public void The_button_shows_the_profile_in_the_place_of_the_overview()
    {
        (MainWindow window, DocumentViewModel document) = Show();
        Border pane = window.FindControl<Border>("ProfilePane")!;
        pane.IsEffectivelyVisible.Should().BeFalse();

        document.SelectPaneCommand.Execute(window.FindControl<RadioButton>("ProfileButton")!.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        pane.IsEffectivelyVisible.Should().BeTrue();
        Grid.GetColumn(pane).Should().Be(2);
        window.FindControl<Control>("DeviceSummary")!.IsEffectivelyVisible.Should().BeFalse();

        document.IsTableView = true;
        Dispatcher.UIThread.RunJobs();
        Grid.GetColumn(pane).Should().Be(4);
    }

    [AvaloniaFact]
    public void The_button_of_a_missing_object_adds_it()
    {
        (MainWindow window, DocumentViewModel document) = Show();
        document.ShowProfile = true;
        Dispatcher.UIThread.RunJobs();
        Button add = Row(window, "0x6041").GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible);

        add.Command!.Execute(add.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        document.ProfileObjects!.HasMissing.Should().BeFalse();
        Row(window, "0x6041").IsSelected.Should().BeTrue();
    }
}

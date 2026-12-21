using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>The button of the finding card and the menu of a row of the problems panel that repair a finding.</summary>
public sealed class QuickFixViewTests : IDisposable
{
    private readonly string _directory =
        Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public QuickFixViewTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    // Two findings: a wrong SubNumber, which has a fix, and a default value above its limit, which has none.
    private async Task<(MainWindow Window, DocumentViewModel Document)> OpenAsync()
    {
        string text = (await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "TestData", "sample-device.eds")))
            .Replace("SubNumber=3", "SubNumber=5", StringComparison.Ordinal)
            .Replace("HighLimit=1000", "HighLimit=-1", StringComparison.Ordinal);
        string file = Path.Join(_directory, "device.eds");
        await File.WriteAllTextAsync(file, text);

        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_directory, "settings.json"))
            .BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");
        var window = new MainWindow { DataContext = viewModel, Width = 1400, Height = 900 };
        window.Show();
        await viewModel.OpenFileAsync(file);
        Dispatcher.UIThread.RunJobs();
        return (window, viewModel.ActiveDocument!);
    }

    private static void Choose(DocumentViewModel document, string code)
    {
        document.ChooseIssue(document.Issues.First(i => i.Code == code));
        Dispatcher.UIThread.RunJobs();
    }

    private static Button FixButton(Window window) => window.FindControl<Button>("QuickFixButton")!;

    // The content of the row of a finding, which carries its menu.
    private static Grid Row(MainWindow window, ValidationIssueViewModel issue)
        => window.FindControl<ListBox>("IssueList")!.ContainerFromItem(issue)!
            .GetVisualDescendants().OfType<Grid>().First(g => g.ContextMenu is not null);

    // As a right click or the menu key does.
    private static void AskForMenu(Control control)
    {
        control.RaiseEvent(new ContextRequestedEventArgs());
        Dispatcher.UIThread.RunJobs();
    }

    private static bool WasSought(ValidationIssueViewModel issue)
        => (bool)typeof(ValidationIssueViewModel).GetField("_fixSought", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(issue)!;

    [AvaloniaFact]
    public async Task The_card_has_the_button_only_for_a_finding_with_a_fix_and_a_click_applies_it()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();

        Choose(document, "VAL003");

        FixButton(window).IsEffectivelyVisible.Should().BeFalse();

        Choose(document, "OBJ006");

        Button button = FixButton(window);
        button.IsEffectivelyVisible.Should().BeTrue();
        button.IsEffectivelyEnabled.Should().BeTrue();
        window.FindControl<ScrollViewer>("InspectorScroll")!.GetVisualDescendants().OfType<TextBlock>()
            .Single(t => t.Name == "QuickFixText").Text.Should().Be("Set SubNumber of 0x1018 to 3");

        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        button.Command!.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        document.Issues.Should().NotContain(i => i.Code == "OBJ006");
        document.History.Position.Should().Be(1);
        window.FindControl<Border>("FindingCard")!.IsEffectivelyVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task The_menu_of_a_row_offers_the_fix_and_stays_closed_without_one()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        ValidationIssueViewModel fixable = document.Issues.First(i => i.Code == "OBJ006");
        ValidationIssueViewModel other = document.Issues.First(i => i.Code == "VAL003");
        WasSought(fixable).Should().BeFalse("showing the list must not try fixes");

        Grid without = Row(window, other);
        AskForMenu(without);

        without.ContextMenu!.IsOpen.Should().BeFalse();

        Grid row = Row(window, fixable);
        AskForMenu(row);

        row.ContextMenu!.IsOpen.Should().BeTrue();
        MenuItem item = row.ContextMenu.Items.OfType<MenuItem>().Single();
        item.Header.Should().Be("Set SubNumber of 0x1018 to 3");

        item.Command!.Execute(item.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        document.Issues.Should().NotContain(i => i.Code == "OBJ006");
    }
}

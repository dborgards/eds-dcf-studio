using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Services;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>The question for the node-ID before a DBC file is written, and the comparison with one.</summary>
public sealed class DbcExportViewTests
{
    private static readonly Localizer English = new(System.Globalization.CultureInfo.GetCultureInfo("en"));

    [AvaloniaFact]
    public async Task The_node_ID_is_taken_with_Enter_once_it_is_valid()
    {
        var window = new Window();
        window.Show();
        Task<byte?> answer = new ConfirmationService(() => window, English).AskNodeIdAsync("drive.eds");
        Dispatcher.UIThread.RunJobs();
        ConfirmDialog dialog = window.OwnedWindows.Should().ContainSingle().Which.Should().BeOfType<ConfirmDialog>().Subject;
        TextBox box = dialog.FindControl<TextBox>("InputBox")!;
        Button confirm = dialog.FindControl<Button>("ConfirmButton")!;

        dialog.Message.Should().Contain("drive.eds has no node-ID");
        box.IsFocused.Should().BeTrue();
        AutomationProperties.GetName(box).Should().Be("Node-ID");
        AutomationProperties.GetHelpText(box).Should().Be("1 to 127, decimal or 0x hexadecimal.");
        confirm.IsEnabled.Should().BeFalse("nothing is typed yet");
        dialog.Input.Should().BeEmpty();
        dialog.KeyTextInput("128");
        confirm.IsEnabled.Should().BeFalse();
        box.Text = "0x10";
        Dispatcher.UIThread.RunJobs();
        confirm.IsEnabled.Should().BeTrue();
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        (await answer).Should().Be(16);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Escape_exports_nothing_and_neither_does_a_missing_window()
    {
        var window = new Window();
        window.Show();
        Task<byte?> answer = new ConfirmationService(() => window, English).AskNodeIdAsync("drive.eds");
        Dispatcher.UIThread.RunJobs();
        window.OwnedWindows[0].KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        (await answer).Should().BeNull();
        (await new ConfirmationService(() => null, English).AskNodeIdAsync("drive.eds")).Should().BeNull();
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_comparison_shows_a_row_for_each_difference_and_leads_to_the_object(bool choose)
    {
        string folder = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;
        try
        {
            string bus = Path.Join(folder, "bus.dbc");
            await File.WriteAllTextAsync(bus, "BO_ 392 A: 8 Plc\n SG_ S : 0|8@1+ (1,0) [0|0] \"\" Plc\n SG_ Broken\n", TestContext.Current.CancellationToken);
            ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(folder, "settings.json"))
                .AddSingleton<IFilePickerService>(new PathPicker { Path = bus }).BuildServiceProvider();
            MainWindowViewModel main = services.GetRequiredService<MainWindowViewModel>();
            main.Settings.SelectedLanguage = main.Settings.Languages.Single(l => l.Tag == "en");
            var window = new MainWindow { DataContext = main };
            window.Show();
            await main.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", "machine-4711.dcf"));

            Task comparing = main.CompareDbcCommand.ExecuteAsync(null);
            while (window.OwnedWindows.Count == 0)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
                Dispatcher.UIThread.RunJobs();
            }

            DbcComparisonDialog dialog = window.OwnedWindows[0].Should().BeOfType<DbcComparisonDialog>().Subject;
            Dispatcher.UIThread.RunJobs();
            dialog.Title.Should().Be("machine-4711.dcf compared with bus.dbc");
            dialog.FindControl<TextBlock>("Unreadable")!.IsVisible.Should().BeTrue();
            dialog.FindControl<TextBlock>("Equal")!.IsVisible.Should().BeFalse();
            Button[] rows = [.. dialog.FindControl<ItemsControl>("DifferenceRows")!.GetVisualDescendants().OfType<Button>()];
            rows.Should().ContainSingle();
            AutomationProperties.GetName(rows[0]).Should().Be("Difference, TPDO 1, 0x185, The DBC file has no message with this CAN identifier.");

            Button pressed = choose ? rows[0] : dialog.FindControl<Button>("CloseButton")!;
            pressed.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            await comparing;

            window.OwnedWindows.Should().BeEmpty();
            (main.ActiveDocument!.SelectedEntry?.Address.Contains("0x1800", StringComparison.Ordinal) == true).Should().Be(choose);
            window.Close();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}

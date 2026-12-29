using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using EdsDcfStudio.App.Services;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.App.Tests;

/// <summary>The question for the node-ID before a DBC file is written.</summary>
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
}

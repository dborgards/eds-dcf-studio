using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        // Ctrl on Windows and Linux, Cmd on macOS: the modifier is the platform's, not ours.
        KeyBindings.Clear();
        if (ViewModel is { } viewModel)
        {
            KeyModifiers command = Avalonia.Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers
                ?? KeyModifiers.Control;
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.N, command), Command = viewModel.NewCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.O, command), Command = viewModel.OpenCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.S, command), Command = viewModel.SaveCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.W, command), Command = viewModel.CloseDocumentCommand });
        }
    }

    /// <summary>Opens the About panel, as the info button does. Used by the macOS application menu.</summary>
    public void ShowAbout()
    {
        Activate();
        AboutButton.Flyout?.ShowAt(AboutButton);
    }

    // Theme and language are chosen from lists inside flyouts; a choice closes its flyout, as a
    // menu would. Selection changes that come from the view model (start-up, tests) find the
    // flyout closed, and hiding a closed flyout does nothing.
    private void OnMenuSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        ThemeButton.Flyout?.Hide();
        LanguageButton.Flyout?.Hide();
    }

    private static string? DroppedDeviceDescription(DragEventArgs e)
        => e.DataTransfer.TryGetFiles()?
            .Select(f => f.TryGetLocalPath())
            .FirstOrDefault(p => p is not null && DeviceDescriptionFormats.TryFromPath(p, out _));

    private void OnDragOver(object? sender, DragEventArgs e)
        => e.DragEffects = DroppedDeviceDescription(e) is null ? DragDropEffects.None : DragDropEffects.Copy;

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (DroppedDeviceDescription(e) is { } path && ViewModel is { } viewModel)
        {
            await viewModel.OpenFileAsync(path);
        }
    }
}

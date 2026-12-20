using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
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

        // Tunnelling, so that Up, Down, Enter and Esc reach the palette before the text box uses them.
        PaletteOverlay.AddHandler(KeyDownEvent, OnPaletteKeyDown, RoutingStrategies.Tunnel);
    }

    private bool _menuOwnsShortcuts;

    /// <summary>
    /// <see langword="true"/> while the window's native menu carries the shortcuts (macOS): the
    /// window then registers no key bindings of its own, so that no shortcut runs twice.
    /// </summary>
    public bool MenuOwnsShortcuts
    {
        get => _menuOwnsShortcuts;
        set
        {
            if (_menuOwnsShortcuts != value)
            {
                _menuOwnsShortcuts = value;
                RegisterKeyBindings();
            }
        }
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    // What had the focus when the palette opened, so that closing it puts the user back there.
    private IInputElement? _focusBeforePalette;
    private MainWindowViewModel? _observed;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        Observe(ViewModel);
        RegisterKeyBindings();
    }

    private void RegisterKeyBindings()
    {
        KeyBindings.Clear();

        // The native menu carries every one of these gestures.
        if (!MenuOwnsShortcuts && ViewModel is { } viewModel)
        {
            // Ctrl on Windows and Linux, Cmd on macOS: the modifier is the platform's, not ours.
            KeyModifiers command = MainMenu.PlatformCommandModifier();
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.N, command), Command = viewModel.NewCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.O, command), Command = viewModel.OpenCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.S, command), Command = viewModel.SaveCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.W, command), Command = viewModel.CloseDocumentCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.K, command), Command = viewModel.OpenPaletteCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F, command), Command = viewModel.FocusSearchCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F8), Command = viewModel.NextFindingCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F8, KeyModifiers.Shift), Command = viewModel.PreviousFindingCommand });
        }
    }

    private void Observe(MainWindowViewModel? viewModel)
    {
        if (ReferenceEquals(_observed, viewModel))
        {
            return;
        }

        if (_observed is not null)
        {
            _observed.Palette.PropertyChanged -= OnPaletteChanged;
            _observed.FocusSearchRequested -= OnFocusSearchRequested;
            _observed.RevealRequested -= OnRevealRequested;
        }

        _observed = viewModel;
        if (viewModel is not null)
        {
            viewModel.Palette.PropertyChanged += OnPaletteChanged;
            viewModel.FocusSearchRequested += OnFocusSearchRequested;
            viewModel.RevealRequested += OnRevealRequested;
        }
    }

    private void OnPaletteChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CommandPaletteViewModel.IsOpen) || sender is not CommandPaletteViewModel palette)
        {
            return;
        }

        if (palette.IsOpen)
        {
            _focusBeforePalette = FocusManager?.GetFocusedElement();
            Dispatcher.UIThread.Post(() =>
            {
                PaletteInput.Focus();
                PaletteInput.SelectAll();
            }, DispatcherPriority.Loaded);
        }
        else
        {
            IInputElement? previous = _focusBeforePalette;
            _focusBeforePalette = null;
            Dispatcher.UIThread.Post(() =>
            {
                // The control may be gone or hidden by now (a document closed, a tab changed).
                if (previous is Visual { IsEffectivelyVisible: true } && previous.Focusable)
                {
                    previous.Focus();
                }
                else
                {
                    Focus();
                }
            }, DispatcherPriority.Loaded);
        }
    }

    private void OnPaletteKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel?.Palette is not { IsOpen: true } palette)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Escape:
                palette.Close();
                break;
            case Key.Down:
                palette.MoveSelection(1);
                break;
            case Key.Up:
                palette.MoveSelection(-1);
                break;
            case Key.Enter:
                palette.RunSelected();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void OnPaletteBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        ViewModel?.Palette.Close();
        e.Handled = true;
    }

    private void OnPaletteResultTapped(object? sender, TappedEventArgs e)
    {
        if ((e.Source as Control)?.DataContext is PaletteItemViewModel item)
        {
            ViewModel?.Palette.Run(item);
        }
    }

    // A tap on the finding that is selected already changes no selection, but still means "go there".
    private void OnIssueTapped(object? sender, TappedEventArgs e)
    {
        if ((e.Source as Control)?.DataContext is ValidationIssueViewModel issue
            && ReferenceEquals(issue, ViewModel?.ActiveDocument?.SelectedIssue))
        {
            ViewModel.ActiveDocument.GoToSelectedIssue();
        }
    }

    private void OnFocusSearchRequested(object? sender, EventArgs e)
    {
        if (SearchBox.IsEffectivelyVisible)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
        }
    }

    // The tree and the table scroll to a selection the user made; one the program made may be
    // out of sight. The containers exist only after the layout has caught up with the selection.
    private void OnRevealRequested(object? sender, ObjectEntryViewModel entry)
        => Dispatcher.UIThread.Post(() =>
        {
            if (ViewModel?.ActiveDocument?.IsTableView == true)
            {
                ObjectRows.ScrollIntoView(entry);
            }
            else
            {
                ObjectTree.TreeContainerFromItem(entry)?.BringIntoView();
            }
        }, DispatcherPriority.Loaded);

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

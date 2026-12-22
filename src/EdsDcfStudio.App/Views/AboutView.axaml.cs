using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

public sealed partial class AboutView : UserControl
{
    public AboutView() => InitializeComponent();

    // The clipboard belongs to the window the control is shown in, which makes this a view concern.
    private async void OnCopyDetails(object? sender, RoutedEventArgs e)
        => await CopyAsync((DataContext as AboutViewModel)?.Report);

    private async void OnCopyCrashReport(object? sender, RoutedEventArgs e)
        => await CopyAsync((DataContext as AboutViewModel)?.CrashReport?.Text);

    private async Task CopyAsync(string? text)
    {
        if (text is not null && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
        }
    }
}

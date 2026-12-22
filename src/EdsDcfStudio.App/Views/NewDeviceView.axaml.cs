using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace EdsDcfStudio.App.Views;

public sealed partial class NewDeviceView : UserControl
{
    private const string MessageSuffix = "Error";

    public NewDeviceView() => InitializeComponent();

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);

        // The page is one view for as long as the window lives; it opens at its top each time.
        if (change.Property == IsVisibleProperty && IsVisible)
        {
            FormScroller.ScrollToHome();
        }
    }

    // The click is raised before the command runs; what it refused shows afterwards, and may be
    // scrolled out of sight.
    private void OnCreateClick(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(ShowFirstMessage);

    private void ShowFirstMessage()
    {
        TextBlock? message = FormScroller.GetVisualDescendants().OfType<TextBlock>()
            .FirstOrDefault(t => t.Name?.EndsWith(MessageSuffix, StringComparison.Ordinal) == true && t.IsEffectivelyVisible);

        // The label, the field and the message are in one panel.
        (message?.Parent as Control)?.BringIntoView();
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace EdsDcfStudio.App.Views;

/// <summary>The "Find and replace" page; what it finds and changes is decided by its view model.</summary>
public sealed partial class ReplaceView : UserControl
{
    /// <summary>Creates the view.</summary>
    public ReplaceView() => InitializeComponent();

    // Whoever opens the page types next; the box takes the focus only once the layout has caught up.
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible)
        {
            Dispatcher.UIThread.Post(() =>
            {
                FindBox.Focus();
                FindBox.SelectAll();
            }, DispatcherPriority.Loaded);
        }
    }
}

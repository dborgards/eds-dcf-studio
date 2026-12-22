using Avalonia.Controls;
using Avalonia.Threading;

namespace EdsDcfStudio.App.Views;

/// <summary>The "Create DCF" page; this view only moves the focus to the node-ID.</summary>
public sealed partial class DcfFormView : UserControl
{
    /// <summary>Creates the view.</summary>
    public DcfFormView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        // The box takes the focus only once the page is laid out.
        if (DataContext is not null)
        {
            Dispatcher.UIThread.Post(() => NodeIdBox.Focus(), DispatcherPriority.Loaded);
        }
    }
}

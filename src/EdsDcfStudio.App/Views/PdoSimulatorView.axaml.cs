using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace EdsDcfStudio.App.Views;

/// <summary>Reads and writes the frames of one PDO, compares two versions of it and keeps test cases.</summary>
public partial class PdoSimulatorView : UserControl
{
    public PdoSimulatorView() => InitializeComponent();

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // A frame is what comes next: it can be pasted straight away.
        Dispatcher.UIThread.Post(() =>
        {
            FrameBox.Focus();
            FrameBox.SelectAll();
        });
    }
}

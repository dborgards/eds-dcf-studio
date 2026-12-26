using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>
/// The form for a new object, sub-object, duplicate, move, new names or copied objects whose place is taken. What it accepts is decided by
/// <see cref="StructureFormViewModel"/>; this view moves the focus and passes the keys on.
/// </summary>
public sealed partial class StructureFormView : UserControl
{
    /// <summary>Creates the view.</summary>
    public StructureFormView() => InitializeComponent();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // The boxes take the focus only once the layout has caught up.
        Dispatcher.UIThread.Post(() =>
        {
            if (DataContext is StructureFormViewModel form)
            {
                (form.ShowIndex ? IndexBox : NameBox).Focus();
            }
        }, DispatcherPriority.Loaded);
    }

    // A text box leaves Enter and Esc to the form; a choice box takes Enter for its list.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Handled || e.KeyModifiers != KeyModifiers.None || DataContext is not StructureFormViewModel form)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            form.SubmitCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            form.CancelCommand.Execute(null);
            e.Handled = true;
        }
    }
}

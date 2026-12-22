using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>All PDOs of a document, the bits of each drawn to scale; an object can be dropped on one that takes it.</summary>
public partial class PdoMapView : UserControl
{
    private PdoViewModel? _target;

    public PdoMapView()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => Mark(null));
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    // The window takes files; an object is for the PDOs, whether or not one of them is below it.
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetValue(ObjectDrag.Format) is not { } entry)
        {
            return;
        }

        PdoViewModel? pdo = Find<PdoViewModel>(e);
        Mark(pdo?.Accepts(entry) == true ? pdo : null);
        e.DragEffects = _target is null ? DragDropEffects.None : DragDropEffects.Link;
        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetValue(ObjectDrag.Format) is not { } entry)
        {
            return;
        }

        e.Handled = true;
        Mark(null);
        Find<PdoViewModel>(e)?.Map(entry, Find<PdoEntryViewModel>(e));
    }

    private void Mark(PdoViewModel? pdo)
    {
        if (ReferenceEquals(_target, pdo))
        {
            return;
        }

        _target?.IsDropTarget = false;
        _target = pdo;
        _target?.IsDropTarget = true;
    }

    // What the pointer is over: the card, the block or the row is told by its view model.
    private static T? Find<T>(DragEventArgs e)
        where T : class
        => (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<StyledElement>().Select(v => v.DataContext).OfType<T>().FirstOrDefault();
}

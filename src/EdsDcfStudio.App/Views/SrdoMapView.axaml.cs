using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>
/// The SRDOs of a document: the plain and the inverted frame of each drawn to scale, one below the
/// other; an object can be dropped on one that takes it.
/// </summary>
public sealed partial class SrdoMapView : UserControl
{
    private SrdoViewModel? _target;

    public SrdoMapView()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => Mark(null));
        AddHandler(DragDrop.DropEvent, OnDrop);
        KeyDown += OnKeyDown;
    }

    // Del takes the pair whose entry has the focus out of its SRDO, and so does the key macOS calls "delete".
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Delete or Key.Back) || e.KeyModifiers != KeyModifiers.None
            || ((StyledElement)e.Source!).DataContext is not SrdoEntryViewModel entry || !entry.Pair.CanRemove)
        {
            return;
        }

        e.Handled = true;
        SrdoPairViewModel pair = entry.Pair;
        pair.RemoveCommand.Execute(null);

        // The entries are others now. The pair that moved up is next, or else the last one.
        UpdateLayout();
        this.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("entry") && b.DataContext is SrdoEntryViewModel other && other.Pair.Srdo.MappingAddress == pair.Srdo.MappingAddress)
            .LastOrDefault(b => string.CompareOrdinal(((SrdoEntryViewModel)b.DataContext!).Number, entry.Number) <= 0)
            ?.Focus();
    }

    // The window takes files; an object is for the SRDOs, whether or not one of them is below it.
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetValue(ObjectDrag.Format) is not { } entry)
        {
            return;
        }

        SrdoViewModel? srdo = Find(e);
        Mark(srdo?.Accepts(entry) == true ? srdo : null);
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
        Find(e)?.Map(entry);
    }

    private void Mark(SrdoViewModel? srdo)
    {
        _target?.IsDropTarget = false;
        _target = srdo;
        _target?.IsDropTarget = true;
    }

    // The card the pointer is over.
    private static SrdoViewModel? Find(DragEventArgs e)
        => ((Visual)e.Source!).GetSelfAndVisualAncestors().OfType<StyledElement>().Select(v => v.DataContext).OfType<SrdoViewModel>().FirstOrDefault();
}

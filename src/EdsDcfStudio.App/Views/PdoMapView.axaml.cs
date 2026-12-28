using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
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
        KeyDown += OnKeyDown;
        SimulatorHost.PropertyChanged += OnSimulatorHostChanged;
    }

    // The button that opened the simulator has the focus again after it. The PDO may be another one by then.
    private void OnSimulatorHostChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == ContentControl.ContentProperty && e.OldValue is PdoSimulatorViewModel closed && e.NewValue is null && SimulatorHost.IsKeyboardFocusWithin)
        {
            string? title = closed.SelectedPdo?.Title;
            Dispatcher.UIThread.Post(() => FocusSimulateButton(title));
        }
    }

    private void RevealMapping(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: PdoSummaryRow row })
        {
            var target = PdoGroups.GetVisualDescendants().OfType<Button>().FirstOrDefault(b =>
                ReferenceEquals(b.DataContext, row.Card) &&
                ReferenceEquals(b.Command, row.Card.HasMapping ? row.Card.GoToMappingCommand : row.Card.GoToCommunicationCommand));
            target?.Focus();
            target?.BringIntoView();
        }
    }

    private void FocusSimulateButton(string? title)
        => this.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.Classes.Contains("simulate") && b.DataContext is PdoViewModel pdo && pdo.Title == title)
            ?.Focus();

    // Del takes the entry that has the focus out of its PDO, and so does the key macOS calls "delete".
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Delete or Key.Back) || e.KeyModifiers != KeyModifiers.None
            || (e.Source as StyledElement)?.DataContext is not PdoEntryViewModel { CanChange: true } entry)
        {
            return;
        }

        e.Handled = true;
        PdoViewModel pdo = entry.Pdo;
        entry.RemoveCommand.Execute(null);

        // The entries are others now. The one that moved up is next, or else the last one.
        FocusEntry(e => e.IsActive && e.Pdo.MappingAddress == pdo.MappingAddress, entry.Number);
    }

    // A block does not take the focus itself; its row does, so that the keys work after a click.
    private void OnBlockClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as StyledElement)?.DataContext is PdoEntryViewModel entry)
        {
            FocusEntry(e => ReferenceEquals(e, entry), entry.Number);
        }
    }

    private void FocusEntry(Func<PdoEntryViewModel, bool> among, string number)
    {
        UpdateLayout();
        this.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("entry") && b.DataContext is PdoEntryViewModel entry && among(entry))
            .LastOrDefault(b => string.CompareOrdinal(((PdoEntryViewModel)b.DataContext!).Number, number) <= 0)
            ?.Focus();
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

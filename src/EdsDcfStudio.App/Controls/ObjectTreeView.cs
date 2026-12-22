using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Controls;

/// <summary>
/// The object dictionary as a tree. <see cref="ObjectTreePanel"/> creates only the rows in sight;
/// this class adds what <see cref="TreeView"/> does not do for rows that do not exist: it scrolls to
/// a selected entry that has none yet, and gives the keys the rows they act on.
/// </summary>
public sealed class ObjectTreeView : TreeView
{
    private bool _willReveal;

    public ObjectTreeView()
    {
        // The base class scrolls to the selected entry whenever its row is created again, which
        // would pull users back each time they scroll past it.
        AutoScrollToSelectedItem = false;
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    protected override Type StyleKeyOverride => typeof(TreeView);

    /// <summary>Scrolls to a node, creating its row when it has none.</summary>
    /// <returns>The row; <see langword="null"/> when the tree does not show the node or something above it is folded.</returns>
    public Control? Reveal(object node)
    {
        ArgumentNullException.ThrowIfNull(node);

        if (!IsEffectivelyVisible || OwnerOf(node) is not { } owner || owner.Items.IndexOf(node) is not (>= 0 and var index))
        {
            return null;
        }

        TreeViewItem? row = RowAt(owner, index);
        row?.BringIntoView();
        return row;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);

        if ((change.Property == SelectedItemProperty || change.Property == IsVisibleProperty) && SelectedItem is not null && !_willReveal)
        {
            // The rows exist only after the layout has caught up with the change.
            _willReveal = true;
            Dispatcher.UIThread.Post(
                () =>
                {
                    _willReveal = false;
                    if (SelectedItem is { } selected)
                    {
                        Reveal(selected);
                    }
                },
                DispatcherPriority.Loaded);
        }
    }

    // The control a node is a row of: the tree for an area, else the row of the node it is listed below.
    private ItemsControl? OwnerOf(object node)
        => node switch
        {
            ObjectEntryViewModel { Parent: { } parent } => UnfoldedRow(OwnerOf(parent), parent),
            ObjectEntryViewModel entry => UnfoldedRow(this, Items.OfType<ObjectAreaViewModel>().FirstOrDefault(a => a.Children.Contains(entry))),
            _ => this,
        };

    private static TreeViewItem? UnfoldedRow(ItemsControl? owner, object? node)
        => owner is not null && node is not null && RowAt(owner, owner.Items.IndexOf(node)) is { IsExpanded: true } row ? row : null;

    // The base class moves the focus to the row above or below and folds what is below a row. It
    // takes for granted that these rows exist.
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is not Visual source || GetContainerFromEventSource(source) is not { } row)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Up when Neighbour(row, -1) is { IsExpanded: true, ItemCount: > 0 } above:
                RowAt(above, above.ItemCount - 1);
                break;
            case Key.Down when row is { IsExpanded: true, ItemCount: > 0 }:
                RowAt(row, 0);
                break;
            case Key.Down:
                // After the last row below a node comes the one after the node.
                TreeViewItem? last = row;
                while (last is not null && Neighbour(last, 1) is null)
                {
                    last = last.Parent as TreeViewItem;
                }

                break;
            case Key.Multiply:
                ExpandObjects(row, _ => true);
                break;
            case Key.Divide:
                ExpandObjects(row, _ => false);
                break;
            case Key.Right when e.KeyModifiers.HasFlag(KeyModifiers.Control):
                ExpandObjects(row, _ => true);
                break;
            case Key.Left when e.KeyModifiers.HasFlag(KeyModifiers.Control):
                ExpandObjects(row, _ => false);
                break;
            case Key.Enter when e.KeyModifiers.HasFlag(KeyModifiers.Control):
                ExpandObjects(row, area => !area.IsExpanded);
                break;
        }
    }

    // For the objects of an area that have no row; the base class does the same to the rows.
    private static void ExpandObjects(TreeViewItem row, Func<ObjectAreaViewModel, bool> expand)
    {
        if (row.DataContext is ObjectAreaViewModel area)
        {
            bool isExpanded = expand(area);
            foreach (ObjectTreeNodeViewModel child in area.Children.Where(c => c.Children.Count > 0))
            {
                child.IsExpanded = isExpanded;
            }
        }
    }

    private static TreeViewItem? Neighbour(TreeViewItem row, int step)
        => row.Parent is ItemsControl owner ? RowAt(owner, owner.IndexFromContainer(row) + step) : null;

    private static TreeViewItem? RowAt(ItemsControl owner, int index)
    {
        if (index < 0 || index >= owner.ItemCount)
        {
            return null;
        }

        if (owner.ContainerFromIndex(index) is null)
        {
            owner.ScrollIntoView(index);
        }

        return owner.ContainerFromIndex(index) as TreeViewItem;
    }
}

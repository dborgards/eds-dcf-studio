using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Generators;
using Avalonia.Input;
using Avalonia.Layout;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Controls;

/// <summary>
/// Lists the objects of one area in the tree and creates only the rows in sight. All rows of the
/// tree are equally high, so the place of each object follows from what is expanded above it, and
/// the scroll bar is exact. <see cref="VirtualizingStackPanel"/> estimates instead, from the average
/// of what it shows: one expanded object moves everything, and rows below it are not found
/// (docs/decisions/0031-the-tree-creates-only-the-rows-in-sight.md).
/// </summary>
public sealed class ObjectTreePanel : VirtualizingPanel
{
    // Rows kept ready above and below, so that a turn of the wheel does not have to wait for them.
    private const int Overscan = 6;

    private readonly SortedDictionary<int, Control> _rows = [];
    private Rect _viewport;
    private double _rowHeight;
    private double _width;

    public ObjectTreePanel() => EffectiveViewportChanged += OnViewportChanged;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Items.Count == 0)
        {
            return default;
        }

        if (_rowHeight <= 0)
        {
            Control first = Realize(0);
            first.Measure(availableSize);
            _rowHeight = first.DesiredSize.Height / RowsOf(0);
        }

        RealizeInSight(availableSize);

        // Another font or language can make the rows higher or lower. An expanded row is no measure:
        // the rows below it may not exist yet.
        double height = _rows.Where(r => RowsOf(r.Key) == 1).Select(r => r.Value.DesiredSize.Height).FirstOrDefault(_rowHeight);
        if (height > 0 && Math.Abs(height - _rowHeight) > 0.01)
        {
            _rowHeight = height;
            RealizeInSight(availableSize);
        }

        return new Size(_width, TopOf(Items.Count));
    }

    private void RealizeInSight(Size availableSize)
    {
        (int start, int end) = InSight();
        foreach (int index in _rows.Keys.Where(i => (i < start || i > end) && !_rows[i].IsKeyboardFocusWithin).ToArray())
        {
            Release(index);
        }

        for (int index = start; index <= end; index++)
        {
            Realize(index);
        }

        foreach (Control row in _rows.Values)
        {
            row.Measure(availableSize);
            _width = Math.Max(_width, row.DesiredSize.Width);
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double top = 0;
        int next = 0;
        foreach ((int index, Control row) in _rows)
        {
            for (; next < index; next++)
            {
                top += RowsOf(next) * _rowHeight;
            }

            row.Arrange(new Rect(0, top, finalSize.Width, RowsOf(index) * _rowHeight));
        }

        return finalSize;
    }

    protected override void OnItemsChanged(IReadOnlyList<object?> items, NotifyCollectionChangedEventArgs e)
    {
        // The document hands the tree new areas whenever their objects change, so there is nothing
        // to keep for a single object that comes or goes.
        foreach (int index in _rows.Keys.ToArray())
        {
            Release(index);
        }

        _width = 0;
        InvalidateMeasure();
    }

    protected override Control? ScrollIntoView(int index)
    {
        if (index < 0 || index >= Items.Count || !IsEffectivelyVisible)
        {
            return null;
        }

        // What is expanded may have changed out of sight.
        InvalidateMeasure();
        UpdateLayout();
        this.BringIntoView(new Rect(0, TopOf(index), 1, _rowHeight));
        UpdateLayout();
        return ContainerFromIndex(index);
    }

    protected override Control? ContainerFromIndex(int index) => _rows.GetValueOrDefault(index);

    protected override int IndexFromContainer(Control container)
    {
        foreach ((int index, Control row) in _rows)
        {
            if (ReferenceEquals(row, container))
            {
                return index;
            }
        }

        return -1;
    }

    protected override IEnumerable<Control>? GetRealizedContainers() => _rows.Values;

    // The tree finds the next row itself.
    protected override IInputElement? GetControl(NavigationDirection direction, IInputElement? from, bool wrap) => null;

    private void OnViewportChanged(object? sender, EffectiveViewportChangedEventArgs e)
    {
        _viewport = e.EffectiveViewport.Intersect(new Rect(Bounds.Size));
        (int start, int end) = InSight(overscan: 0);
        for (int index = start; index <= end; index++)
        {
            if (!_rows.ContainsKey(index))
            {
                InvalidateMeasure();
                return;
            }
        }
    }

    // The first and the last object with a row in the viewport; none is in sight while the viewport is empty.
    private (int Start, int End) InSight(int overscan = Overscan)
    {
        if (_viewport.Height <= 0 || _rowHeight <= 0)
        {
            return (0, -1);
        }

        double from = _viewport.Top - (overscan * _rowHeight);
        double to = _viewport.Bottom + (overscan * _rowHeight);
        int start = -1;
        double top = 0;
        for (int index = 0; index < Items.Count; index++)
        {
            if (top >= to)
            {
                return start < 0 ? (0, -1) : (start, index - 1);
            }

            top += RowsOf(index) * _rowHeight;
            if (start < 0 && top > from)
            {
                start = index;
            }
        }

        return start < 0 ? (0, -1) : (start, Items.Count - 1);
    }

    private double TopOf(int index)
    {
        int rows = 0;
        for (int i = 0; i < index; i++)
        {
            rows += RowsOf(i);
        }

        return rows * _rowHeight;
    }

    // An object takes one row, and one more for each sub-object while it is expanded.
    private int RowsOf(int index)
        => Items[index] is ObjectTreeNodeViewModel { IsExpanded: true } node ? 1 + node.Children.Count : 1;

    private Control Realize(int index)
    {
        if (_rows.TryGetValue(index, out Control? row))
        {
            return row;
        }

        object? item = Items[index];
        ItemContainerGenerator generator = ItemContainerGenerator!;
        generator.NeedsContainer(item, index, out object? recycleKey);
        row = generator.CreateContainer(item, index, recycleKey);
        _rows.Add(index, row);
        generator.PrepareItemContainer(row, item, index);
        AddInternalChild(row);
        generator.ItemContainerPrepared(row, item, index);
        return row;
    }

    private void Release(int index)
    {
        Control row = _rows[index];
        ItemContainerGenerator!.ClearItemContainer(row);
        _rows.Remove(index);
        RemoveInternalChild(row);
    }
}

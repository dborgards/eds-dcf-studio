using Avalonia;
using Avalonia.Controls;

namespace EdsDcfStudio.App.Controls;

/// <summary>
/// The least widths of a grid's columns, set from one list, so that the header of a table and every
/// row of it stay alike: a star column takes the value as its minimum, any other column as its width.
/// </summary>
public static class ColumnMinimums
{
    public static readonly AttachedProperty<IReadOnlyList<double>?> SourceProperty =
        AvaloniaProperty.RegisterAttached<Grid, IReadOnlyList<double>?>("Source", typeof(ColumnMinimums));

    static ColumnMinimums() => SourceProperty.Changed.AddClassHandler<Grid>(Apply);

    public static IReadOnlyList<double>? GetSource(Grid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        return grid.GetValue(SourceProperty);
    }

    public static void SetSource(Grid grid, IReadOnlyList<double>? value)
    {
        ArgumentNullException.ThrowIfNull(grid);
        grid.SetValue(SourceProperty, value);
    }

    private static void Apply(Grid grid, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is not IReadOnlyList<double> widths)
        {
            return;
        }

        for (int i = 0; i < Math.Min(widths.Count, grid.ColumnDefinitions.Count); i++)
        {
            ColumnDefinition column = grid.ColumnDefinitions[i];
            if (column.Width.IsStar)
            {
                column.MinWidth = widths[i];
            }
            else
            {
                column.Width = new GridLength(widths[i]);
            }
        }
    }
}

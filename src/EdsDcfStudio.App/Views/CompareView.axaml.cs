using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>The comparison view: the two sides, the filter and one row for each difference.</summary>
public sealed partial class CompareView : UserControl
{
    /// <summary>Creates the view; its data context is a <see cref="CompareViewModel"/>.</summary>
    public CompareView()
    {
        InitializeComponent();

        // Before the list, which moves its selection with the arrows whatever else is pressed.
        CompareRows.AddHandler(KeyDownEvent, OnRowKeyDownFirst, RoutingStrategies.Tunnel);
    }

    private CompareViewModel? ViewModel => DataContext as CompareViewModel;

    // A double click on a row shows its object; its attribute lines have a data context of their own.
    private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (ViewModel is { SelectedRow: { } row } compare && (e.Source as Control)?.DataContext is ComparisonRowViewModel or ComparedAttribute)
        {
            compare.ShowRowCommand.Execute(row);
        }
    }

    // In the order of the list, whatever order they were chosen in.
    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ViewModel is { } compare)
        {
            HashSet<object?> chosen = [.. CompareRows.SelectedItems?.Cast<object?>() ?? []];
            compare.SelectedRows = [.. compare.Rows.Where(chosen.Contains)];
        }
    }

    // Enter shows the object of the chosen row.
    private void OnRowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.Source is not Button && ViewModel is { SelectedRow: { } row } compare)
        {
            compare.ShowRowCommand.Execute(row);
            e.Handled = true;
        }
    }

    // Alt and an arrow take the chosen row over to that side, or all of them when several are chosen.
    private void OnRowKeyDownFirst(object? sender, KeyEventArgs e)
    {
        if (e is { KeyModifiers: KeyModifiers.Alt, Key: Key.Left or Key.Right } && ViewModel is { SelectedRow: { } chosen } compare)
        {
            e.Handled = true;
            _ = TakeOverAsync(compare, chosen, e.Key == Key.Right);
        }
    }

    // The rows are made again afterwards; the keyboard stays in the list, on the row that follows.
    private async Task TakeOverAsync(CompareViewModel compare, ComparisonRowViewModel row, bool toRight)
    {
        await (compare.SelectedRows.Count > 1
            ? (toRight ? compare.TakeSeveralToRightCommand : compare.TakeSeveralToLeftCommand).ExecuteAsync(null)
            : (toRight ? compare.TakeToRightCommand : compare.TakeToLeftCommand).ExecuteAsync(row));
        if (compare.SelectedRow is { } next)
        {
            CompareRows.UpdateLayout();
            CompareRows.ContainerFromItem(next)?.Focus();
        }
    }
}

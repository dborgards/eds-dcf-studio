using Avalonia.Controls;
using Avalonia.Input;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>The folder summary page: totals, progress and one row for each device description.</summary>
public sealed partial class FolderSummaryView : UserControl
{
    /// <summary>Creates the page; its data context is a <see cref="FolderSummaryViewModel"/>.</summary>
    public FolderSummaryView() => InitializeComponent();

    private FolderSummaryViewModel? ViewModel => DataContext as FolderSummaryViewModel;

    private async void InspectNetwork(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window { DataContext: MainWindowViewModel main } owner &&
            ViewModel is { } summary)
        {
            var view = summary.InspectNetwork();
            var dialog = new NetworkAllocationDialog { DataContext = view };
            switch (await dialog.ShowDialog<object?>(owner))
            {
                case NetworkLine line:
                    await main.LocateAssignmentAsync(line.Row);
                    break;
                case EdsDcfStudio.Core.Reports.NetworkAllocation allocation:
                    await main.ExportAllocationAsync(allocation);
                    break;
            }
        }
    }

    // A double click on a row opens the file; a click in the empty part of the list is not on a row.
    private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (ViewModel is { } summary && (e.Source as Control)?.DataContext is FolderRowViewModel row)
        {
            summary.OpenRowCommand.Execute(row);
        }
    }

    // Enter opens the chosen row, as it does in a file manager.
    private void OnRowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ViewModel is { SelectedRow: { } row } summary)
        {
            summary.OpenRowCommand.Execute(row);
            e.Handled = true;
        }
    }
}

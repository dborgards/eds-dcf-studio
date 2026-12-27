using Avalonia.Controls;
using Avalonia.Interactivity;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

public sealed partial class DeviceReviewDialog : Window
{
    public DeviceReviewDialog() => InitializeComponent();

    private void Synchronize(object? sender, RoutedEventArgs e)
    {
        if (DataContext is DeviceReviewViewModel view && view.ApplyIdentity())
        {
            Close();
        }
    }

    private void Locate(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ReviewLine row })
        {
            Close(row);
        }
    }

    private void SelectRange(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: IdBand band } && DataContext is DeviceReviewViewModel view)
        {
            view.SelectBand(band);
            Pages.SelectedIndex = 0;
        }
    }

    private void ClearRange(object? sender, RoutedEventArgs e) => (DataContext as DeviceReviewViewModel)?.SelectBand(null);
    private void Dismiss(object? sender, RoutedEventArgs e) => Close();
    private void ExportDevice(object? sender, RoutedEventArgs e) => Close(ReviewExport.Device);
    private void ExportSupplier(object? sender, RoutedEventArgs e) => Close(ReviewExport.Supplier);
    private void ExportIds(object? sender, RoutedEventArgs e) => Close(ReviewExport.Identifiers);
    private void ExportArchive(object? sender, RoutedEventArgs e) => Close(ReviewExport.Archive);
}

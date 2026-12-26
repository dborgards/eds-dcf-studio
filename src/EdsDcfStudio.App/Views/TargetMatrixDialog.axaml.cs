using Avalonia.Controls;
using Avalonia.Interactivity;
using EdsDcfStudio.App.Services;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

public sealed partial class TargetMatrixDialog : Window
{
    public TargetMatrixDialog() => InitializeComponent();

    private void OnSelect(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MatrixCell cell } && DataContext is TargetMatrixViewModel matrix)
        {
            matrix.Select(cell);
            Details.Offset = default;
        }
    }

    private void OnLocate(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MatrixIssue issue })
        {
            Close(issue);
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    private async void OnExport(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not TargetMatrixViewModel matrix)
        {
            return;
        }

        Export.IsEnabled = false;
        try
        {
            await matrix.ExportAsync(new FilePickerService(() => this, matrix.Localizer), TargetPdf.Write);
        }
        finally
        {
            Export.IsEnabled = true;
        }
    }
}

using Avalonia.Controls;
using Avalonia.Interactivity;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

public sealed partial class NetworkAllocationDialog : Window
{
    public NetworkAllocationDialog() => InitializeComponent();

    private void Locate(object? sender, RoutedEventArgs e) => Close((sender as Button)?.DataContext);
    private void Export(object? sender, RoutedEventArgs e) => Close((DataContext as NetworkAllocationViewModel)?.Allocation);
    private void Dismiss(object? sender, RoutedEventArgs e) => Close();
}

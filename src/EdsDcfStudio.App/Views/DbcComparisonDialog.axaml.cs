using Avalonia.Controls;
using Avalonia.Interactivity;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>The PDOs of a document beside a DBC file. Closes with the row whose object is to be shown.</summary>
public sealed partial class DbcComparisonDialog : Window
{
    public DbcComparisonDialog() => InitializeComponent();

    private void Locate(object? sender, RoutedEventArgs e) => Close(((Button)sender!).DataContext);

    private void Dismiss(object? sender, RoutedEventArgs e) => Close();
}

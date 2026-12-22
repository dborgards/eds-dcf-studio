using Avalonia.Controls;
using Avalonia.Input;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>The comparison view: the two sides, the filter and one row for each difference.</summary>
public sealed partial class CompareView : UserControl
{
    /// <summary>Creates the view; its data context is a <see cref="CompareViewModel"/>.</summary>
    public CompareView() => InitializeComponent();

    private CompareViewModel? ViewModel => DataContext as CompareViewModel;

    // A double click on a row shows its object; its attribute lines have a data context of their own.
    private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (ViewModel is { SelectedRow: { } row } compare && (e.Source as Control)?.DataContext is ComparisonRowViewModel or ComparedAttribute)
        {
            compare.ShowRowCommand.Execute(row);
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
}

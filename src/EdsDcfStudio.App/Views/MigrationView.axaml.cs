using Avalonia.Controls;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>The migration view: the three files, one row for each parameter, the decisions and the rules.</summary>
public sealed partial class MigrationView : UserControl
{
    /// <summary>Creates the view; its data context is a <see cref="MigrationViewModel"/>.</summary>
    public MigrationView() => InitializeComponent();

    /// <summary>The list of configurations takes its share of the height, so that the parameters below it keep theirs.</summary>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnSizeChanged(e);
        BatchRows.MaxHeight = Math.Clamp((e.NewSize.Height - 300) / 3, 62, 180);
    }

    // In the order of the list, whatever order they were chosen in.
    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is MigrationViewModel migration)
        {
            HashSet<object?> chosen = [.. MigrationRows.SelectedItems!.Cast<object?>()];
            migration.SelectedRows = [.. migration.Rows.Where(chosen.Contains)];
        }
    }
}

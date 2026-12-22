using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>The objects the device profile requires and allows, the missing ones first.</summary>
public sealed partial class ProfileView : UserControl
{
    public ProfileView()
    {
        InitializeComponent();

        // Tunnelling: a row of a list takes Enter as a click on it.
        ProfileList.AddHandler(KeyDownEvent, OnRowKeyDown, RoutingStrategies.Tunnel);
    }

    // Enter does what the button of the row does: adds the object, or all of them, or shows the optional ones.
    private void OnRowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || e.Source is not ListBoxItem { DataContext: ProfileRowViewModel { KeyCommand: { } command } row })
        {
            return;
        }

        int index = ProfileList.IndexFromContainer((ListBoxItem)e.Source);
        e.Handled = true;
        command.Execute(null);

        // The rows are new: the keyboard goes to the object just added, or stays at the heading. A form that opened has taken the focus itself.
        if (!row.IsObject || (DataContext as ProfileViewModel)?.Rows.Contains(row) != true)
        {
            Dispatcher.UIThread.Post(() => FocusRow(row.IsObject && ProfileList.SelectedIndex >= 0 ? ProfileList.SelectedIndex : index), DispatcherPriority.Loaded);
        }
    }

    // The row at the index, or the next one that can have the focus.
    private void FocusRow(int index)
    {
        if (DataContext is not ProfileViewModel { Rows: { Count: > 0 } rows })
        {
            return;
        }

        index = Math.Clamp(index, 0, rows.Count - 1);
        int next = Enumerable.Range(index, rows.Count - index).Concat(Enumerable.Range(0, index).Reverse()).FirstOrDefault(i => rows[i].IsReachable, -1);
        if (next >= 0)
        {
            ProfileList.ScrollIntoView(next);
            ProfileList.UpdateLayout();
            ProfileList.ContainerFromIndex(next)?.Focus();
        }
    }
}

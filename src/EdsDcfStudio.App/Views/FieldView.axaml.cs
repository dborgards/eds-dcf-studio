using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>
/// One attribute of the selected object in the details panel, with its in-place editor. What may
/// be typed, and what a change does, is decided by <see cref="ObjectFieldViewModel"/>; this view
/// opens and closes the text box, moves the focus and passes the keys on.
/// </summary>
public sealed partial class FieldView : UserControl
{
    private ObjectFieldViewModel? _observed;

    /// <summary>Creates the view.</summary>
    public FieldView()
    {
        InitializeComponent();

        // Tunnelling, so that Enter and Esc are ours before the text box looks at them.
        EditBox.AddHandler(KeyDownEvent, OnEditKeyDown, RoutingStrategies.Tunnel);
        EditBox.LostFocus += OnEditLostFocus;
        ShowPanel.DoubleTapped += (_, e) =>
        {
            ViewModel?.BeginEdit();
            e.Handled = true;
        };
    }

    private ObjectFieldViewModel? ViewModel => DataContext as ObjectFieldViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_observed is not null)
        {
            _observed.PropertyChanged -= OnFieldChanged;
        }

        _observed = ViewModel;
        if (_observed is not null)
        {
            _observed.PropertyChanged += OnFieldChanged;
        }
    }

    // Enter or F2 on the value, or on the pencil, opens the text box.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (!e.Handled && ViewModel is { IsEditing: false, CanEdit: true } field && e.KeyModifiers == KeyModifiers.None && e.Key is Key.Enter or Key.F2)
        {
            field.BeginEdit();
            e.Handled = true;
        }
    }

    private void OnFieldChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ObjectFieldViewModel.IsEditing) && ViewModel is { IsEditing: true })
        {
            // The text box exists in the layout only after this change has been handled.
            Dispatcher.UIThread.Post(() =>
            {
                EditBox.Focus();
                EditBox.SelectAll();
            }, DispatcherPriority.Loaded);
        }
    }

    private void OnEditKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } field || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            if (field.Commit())
            {
                EditButton.Focus();
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            field.Cancel();
            EditButton.Focus();
            e.Handled = true;
        }
    }

    // Leaving the text box applies what is valid, and drops what is not: the user is not kept in a text box.
    private void OnEditLostFocus(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { IsEditing: true } field && !field.Commit())
        {
            field.Cancel();
        }
    }
}

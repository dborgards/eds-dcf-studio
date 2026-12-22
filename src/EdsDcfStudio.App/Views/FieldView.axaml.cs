using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>
/// One value with its in-place editor: an attribute of the selected object in the details panel,
/// or an entry of an overview card. What may be typed, and what a change does, is decided by
/// <see cref="EditableFieldViewModel"/>; this view
/// opens and closes the text box, moves the focus and passes the keys on.
/// </summary>
public sealed partial class FieldView : UserControl
{
    private EditableFieldViewModel? _observed;

    /// <summary>Defines the <see cref="Label"/> property.</summary>
    public static readonly StyledProperty<string?> LabelProperty = AvaloniaProperty.Register<FieldView, string?>(nameof(Label));

    /// <summary>What the value is called: the label beside it, for a screen reader.</summary>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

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

    private EditableFieldViewModel? ViewModel => DataContext as EditableFieldViewModel;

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

        ClearSelection();
    }

    // A selection belongs to the text it was made in. The control keeps its start and end when the
    // text changes, so a double click that opened the editor (and selected a word on the way) would
    // leave a marked stretch on the new value, and on the next object's value after it.
    private void ClearSelection()
    {
        ValueText.ClearSelection();
        OtherText.ClearSelection();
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
        if (e.PropertyName is nameof(EditableFieldViewModel.IsEditing) or nameof(EditableFieldViewModel.Text) or nameof(EditableFieldViewModel.Other))
        {
            ClearSelection();
        }

        if (e.PropertyName == nameof(EditableFieldViewModel.IsEditing) && ViewModel is { IsEditing: true })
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

    // Leaving the text box applies what is valid. What is not stays, with its message: a click on
    // Save or on a tab's close button takes the focus first, and must still find the text.
    private void OnEditLostFocus(object? sender, RoutedEventArgs e) => ViewModel?.Commit();
}

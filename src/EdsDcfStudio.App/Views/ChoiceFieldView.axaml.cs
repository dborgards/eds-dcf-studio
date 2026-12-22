using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>
/// One attribute that is chosen from a list: the object type or the data type in the details panel.
/// What can be chosen, and what a choice does, is decided by <see cref="ChoiceFieldViewModel"/>;
/// this view opens and closes the list, moves the focus and passes the keys on.
/// </summary>
public sealed partial class ChoiceFieldView : UserControl
{
    private ChoiceFieldViewModel? _observed;

    // True while the view itself sets the box: that is not a choice.
    private bool _filling;

    /// <summary>Defines the <see cref="Label"/> property.</summary>
    public static readonly StyledProperty<string?> LabelProperty = AvaloniaProperty.Register<ChoiceFieldView, string?>(nameof(Label));

    /// <summary>What the value is called: the label beside it, for a screen reader.</summary>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <summary>Creates the view.</summary>
    public ChoiceFieldView()
    {
        InitializeComponent();

        // Tunnelling, so that Esc is ours before the list closes itself with it.
        AddHandler(KeyDownEvent, OnEscape, RoutingStrategies.Tunnel);
        ChoiceBox.SelectionChanged += OnSelectionChanged;
        ChoiceBox.DropDownClosed += OnDropDownClosed;
        ShowPanel.DoubleTapped += (_, e) =>
        {
            ViewModel?.BeginEdit();
            e.Handled = true;
        };
    }

    private ChoiceFieldViewModel? ViewModel => DataContext as ChoiceFieldViewModel;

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

        ValueText.ClearSelection();
    }

    // Enter or F2 on the value, or on the pencil, opens the list.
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
        if (e.PropertyName != nameof(EditableFieldViewModel.IsEditing) || sender is not ChoiceFieldViewModel field)
        {
            return;
        }

        if (field.IsEditing)
        {
            _filling = true;
            ChoiceBox.SelectedItem = field.Text;
            _filling = false;

            // The box exists in the layout only after this change has been handled.
            Dispatcher.UIThread.Post(() =>
            {
                if (field.IsEditing && ReferenceEquals(ViewModel, field))
                {
                    ChoiceBox.Focus();
                    ChoiceBox.IsDropDownOpen = true;
                }
            }, DispatcherPriority.Loaded);
        }
        else
        {
            ChoiceBox.IsDropDownOpen = false;

            // After the change, which may have put another entry in the panel.
            Dispatcher.UIThread.Post(KeepFocus, DispatcherPriority.Loaded);
        }
    }

    // The focus goes with the list, or with the panel while it shows the changed entry. It comes back
    // to the pencil, unless the user has put it somewhere else meanwhile.
    private void KeepFocus()
    {
        object? focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (focused is null || ReferenceEquals(focused, ChoiceBox))
        {
            EditButton.Focus();
        }
    }

    // The change replaces what the box shows, so it is made after the box is done with the choice.
    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_filling && ViewModel is { IsEditing: true } field && ChoiceBox.SelectedItem is string choice && choice != field.Text)
        {
            Dispatcher.UIThread.Post(() => field.Choose(choice));
        }
    }

    // A list closed without a choice leaves the value; posted, so that a choice just made comes first.
    private void OnDropDownClosed(object? sender, EventArgs e)
    {
        if (ViewModel is { IsEditing: true } field)
        {
            Dispatcher.UIThread.Post(field.Cancel);
        }
    }

    private void OnEscape(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && ViewModel is { IsEditing: true } field)
        {
            field.Cancel();
            e.Handled = true;
        }
    }
}

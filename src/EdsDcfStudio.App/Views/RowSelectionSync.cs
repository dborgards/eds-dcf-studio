using System.Collections;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>
/// Keeps the object table and <see cref="DocumentViewModel.SelectedRows"/> in step, in code rather
/// than by binding: a list that gets new rows drops its selection, which must not reach the view
/// model, and the list's own <c>SelectedItem</c> is the first selected row, not the one selected last.
/// </summary>
internal sealed class RowSelectionSync
{
    private readonly ListBox _list;
    private DocumentViewModel? _document;

    // Set while the list is given rows or a selection, so that what it reports meanwhile is not taken as the user's.
    private bool _showing;

    public RowSelectionSync(ListBox list)
    {
        _list = list;
        _list.SelectionChanged += OnSelectionChanged;
        _list.GotFocus += OnRowFocused;
    }

    /// <summary>Shows the rows and the selection of <paramref name="document"/>.</summary>
    public void Show(DocumentViewModel? document)
    {
        if (_document is not null)
        {
            _document.PropertyChanged -= OnDocumentChanged;
        }

        _document = document;
        if (_document is not null)
        {
            _document.PropertyChanged += OnDocumentChanged;
        }

        ShowRows();
    }

    private void OnDocumentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DocumentViewModel.Rows))
        {
            ShowRows();
        }
        else if (e.PropertyName is nameof(DocumentViewModel.SelectedRows) or nameof(DocumentViewModel.SelectedRow))
        {
            ShowSelection();
        }
    }

    private void ShowRows()
    {
        _showing = true;
        try
        {
            _list.ItemsSource = _document?.Rows;
        }
        finally
        {
            _showing = false;
        }

        ShowSelection();
    }

    private void ShowSelection()
    {
        if (_showing || _document is not { } document || _list.SelectedItems is not { } selected)
        {
            return;
        }

        IReadOnlyList<ObjectEntryViewModel> wanted = document.SelectedRows;
        if (Same(selected, wanted))
        {
            return;
        }

        _showing = true;
        try
        {
            if (wanted.Count == 1)
            {
                // The one selection is also the row the arrow keys go on from.
                _list.SelectedItem = wanted[0];
                return;
            }

            _list.Selection.BeginBatchUpdate();
            _list.Selection.Clear();
            HashSet<ObjectEntryViewModel> rows = [.. wanted];
            for (int i = 0; i < document.Rows.Count; i++)
            {
                if (rows.Contains(document.Rows[i]))
                {
                    _list.Selection.Select(i);
                }
            }

            _list.Selection.EndBatchUpdate();
        }
        finally
        {
            _showing = false;
        }
    }

    private static bool Same(IList selected, IReadOnlyList<ObjectEntryViewModel> wanted)
        => selected.Count == wanted.Count && new HashSet<object?>(selected.Cast<object?>()).SetEquals(wanted);

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_showing || _document is not { } document || _list.SelectedItems is not { } selected)
        {
            return;
        }

        // The table cannot take the selection away: a click that deselects the last row would leave
        // the inspector on a row the table no longer marks, so the rows are marked again.
        if (selected.Count == 0)
        {
            ShowSelection();
            return;
        }

        ObjectEntryViewModel[] rows = [.. selected.OfType<ObjectEntryViewModel>()];
        document.SelectRows(rows, Primary(document, rows, e));
    }

    // The arrow keys change the selection before they move the focus: the selected row the focus
    // arrives on becomes the primary one.
    private void OnRowFocused(object? sender, RoutedEventArgs e)
    {
        if (!_showing && _document is { HasMultiSelection: true } document
            && RowOf(e.Source) is { } row && document.SelectedRows.Contains(row) && !ReferenceEquals(row, document.SelectedEntry))
        {
            document.SelectRows(document.SelectedRows, row);
        }
    }

    private static ObjectEntryViewModel? RowOf(object? element)
        => (element as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as ObjectEntryViewModel;

    // The row the user is on: the one with the keyboard focus, else one just added, else the one
    // that was primary before.
    private ObjectEntryViewModel Primary(DocumentViewModel document, ObjectEntryViewModel[] rows, SelectionChangedEventArgs e)
    {
        if (RowOf(TopLevel.GetTopLevel(_list)?.FocusManager?.GetFocusedElement()) is { } on && rows.Contains(on))
        {
            return on;
        }

        return e.AddedItems.OfType<ObjectEntryViewModel>().LastOrDefault(rows.Contains)
            ?? (document.SelectedEntry is { } primary && rows.Contains(primary) ? primary : rows[^1]);
    }
}

using System.Collections;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Controls;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>
/// Keeps the object tree and the selection of the document in step, and lets several entries be
/// selected. <see cref="TreeView"/> finds the rows between two others through their controls, which
/// exist only for the rows in sight, so the document says which rows lie between them.
/// </summary>
internal sealed class TreeSelectionSync
{
    private readonly ObjectTreeView _tree;
    private DocumentViewModel? _document;

    // Where a range starts: the row that was last clicked or gone to without Shift.
    private ObjectEntryViewModel? _anchor;

    // Set while the tree is given a selection, so that what it reports meanwhile is not taken as the user's.
    private bool _showing;

    // Set while a range is selected, which leaves its start where it is.
    private bool _extending;

    public TreeSelectionSync(ObjectTreeView tree)
    {
        _tree = tree;
        _tree.SelectionChanged += OnSelectionChanged;
        _tree.AddHandler(InputElement.PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        _tree.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>Shows the nodes and the selection of <paramref name="document"/>.</summary>
    public void Show(DocumentViewModel? document)
    {
        if (_document is not null)
        {
            _document.PropertyChanged -= OnDocumentChanged;
        }

        _document = document;
        _anchor = document?.SelectedEntry;
        if (_document is not null)
        {
            _document.PropertyChanged += OnDocumentChanged;
        }

        // The nodes of the document before drop the selection, which is not the user's doing.
        _showing = true;
        try
        {
            _tree.ItemsSource = _document?.Areas;
        }
        finally
        {
            _showing = false;
        }

        ShowSelection();
    }

    private void OnDocumentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DocumentViewModel.SelectedNode) or nameof(DocumentViewModel.SelectedRows) or nameof(DocumentViewModel.IsUpdatingEntries))
        {
            ShowSelection();
        }
    }

    private void ShowSelection()
    {
        if (_document is not { IsUpdatingEntries: false } document)
        {
            return;
        }

        if (!_extending)
        {
            _anchor = document.SelectedEntry;
        }

        // The primary entry first: the tree takes that one for its SelectedItem and scrolls to it.
        object[] wanted = document.HasMultiSelection
            ? [.. document.SelectedRows.OrderBy(r => r != document.SelectedEntry)]
            : document.SelectedNode is { } node ? [node] : [];
        IList selected = _tree.SelectedItems;
        if (selected.Count == wanted.Length && selected.Cast<object>().ToHashSet().SetEquals(wanted) && ReferenceEquals(_tree.SelectedItem, wanted.FirstOrDefault()))
        {
            return;
        }

        _showing = true;
        try
        {
            _tree.SelectedItem = wanted.FirstOrDefault();
            foreach (object row in wanted.Skip(1))
            {
                selected.Add(row);
            }
        }
        finally
        {
            _showing = false;
        }
    }

    // The tree is shown only with a document, so the handlers below have one.

    // A click or a key without modifiers has selected one node.
    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_showing && !_document!.IsUpdatingEntries)
        {
            _document.SelectedNode = (ObjectTreeNodeViewModel?)_tree.SelectedItem;
        }
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        DocumentViewModel document = _document!;
        var source = (Visual)e.Source!;
        if (!e.GetCurrentPoint(_tree).Properties.IsLeftButtonPressed
            || source.FindAncestorOfType<ToggleButton>(includeSelf: true) is not null
            || source.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.DataContext is not ObjectEntryViewModel entry)
        {
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            Extend(document, entry);
        }
        else if (e.KeyModifiers == MainMenu.PlatformCommandModifier())
        {
            document.ToggleRow(entry);
            _anchor = entry;
        }
        else
        {
            // One of several is selected alone by the click, which the tree does not report as new.
            if (document.HasMultiSelection)
            {
                document.SelectRows([entry]);
            }

            return;
        }

        _tree.Reveal(entry)!.Focus();
        e.Handled = true;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        DocumentViewModel document = _document!;
        if (document.SelectedEntry is not { } current)
        {
            return;
        }

        if (e.Key == Key.A && e.KeyModifiers == MainMenu.PlatformCommandModifier())
        {
            document.SelectWholeTree();
            e.Handled = true;
        }
        else if (e.Key == Key.Space && e.KeyModifiers != KeyModifiers.None
            && (e.KeyModifiers & ~KeyModifiers.Shift) is var others && (others == KeyModifiers.None || others == MainMenu.PlatformCommandModifier()))
        {
            // For the row with the focus, which Ctrl and an arrow move without selecting; an area is no entry.
            if (((Visual)e.Source!).FindAncestorOfType<TreeViewItem>(includeSelf: true)?.DataContext is ObjectEntryViewModel focused)
            {
                if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                {
                    Extend(document, focused);
                }
                else
                {
                    document.ToggleRow(focused);
                    _anchor = focused;
                }
            }

            e.Handled = true;
        }
        else if (e.Key is Key.Up or Key.Down && e.KeyModifiers == KeyModifiers.Shift)
        {
            if (document.TreeRowBeside(current, e.Key == Key.Down ? 1 : -1) is { } next)
            {
                Extend(document, next);
                _tree.Reveal(next)!.Focus();
            }

            e.Handled = true;
        }
    }

    private void Extend(DocumentViewModel document, ObjectEntryViewModel to)
    {
        _extending = true;
        try
        {
            document.SelectTreeRange(_anchor, to);
        }
        finally
        {
            _extending = false;
        }
    }
}

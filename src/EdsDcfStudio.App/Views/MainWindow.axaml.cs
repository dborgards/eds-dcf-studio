using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AddHandler(GotFocusEvent, OnFocusMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(LostFocusEvent, OnFocusMoved, RoutingStrategies.Bubble, handledEventsToo: true);

        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        ObjectDrag.Attach(ObjectTree, () => ViewModel?.ActiveDocument);
        ObjectDrag.Attach(ObjectRows, () => ViewModel?.ActiveDocument);

        ObjectTree.AddHandler(KeyDownEvent, OnObjectKeyDown);
        ObjectRows.AddHandler(KeyDownEvent, OnObjectKeyDown);
        ObjectTree.AddHandler(KeyDownEvent, OnObjectCopyKeyDown);
        ObjectRows.AddHandler(KeyDownEvent, OnObjectCopyKeyDown);
        _rowSelection = new RowSelectionSync(ObjectRows);
        _treeSelection = new TreeSelectionSync(ObjectTree);

        DocumentGrid.SizeChanged += (_, e) =>
        {
            FitColumns();
            FitProblems(e.NewSize.Height);
        };
        ObjectRows.SizeChanged += (_, e) => FitTable(e.NewSize.Width);
        ObjectTableHeader.LayoutUpdated += (_, _) => FitHeaders();
        ObjectRows.AddHandler(ScrollViewer.ScrollChangedEvent, (_, e) => FollowTableScroll(e.Source, ObjectTableHeaderScroll));
        ObjectTableHeaderScroll.ScrollChanged += (_, e) => FollowTableScroll(e.Source, ObjectRows.Scroll as ScrollViewer);

        ZoomScroll.SizeChanged += (_, _) => FitShell();

        // Tunnelling, so that Up, Down, Enter and Esc reach the palette before the text box uses them.
        PaletteOverlay.AddHandler(KeyDownEvent, OnPaletteKeyDown, RoutingStrategies.Tunnel);
    }

    private async void OpenTargetMatrix(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.CreateTargetMatrix() is not { } matrix)
        {
            return;
        }

        var dialog = new TargetMatrixDialog { DataContext = matrix };
        if (await dialog.ShowDialog<MatrixIssue?>(this) is { } issue)
        {
            matrix.Locate(issue);
        }
    }

    private bool _menuOwnsShortcuts;

    /// <summary>
    /// <see langword="true"/> while the window's native menu carries the shortcuts (macOS): the
    /// window then registers no key bindings of its own, so that no shortcut runs twice.
    /// </summary>
    public bool MenuOwnsShortcuts
    {
        get => _menuOwnsShortcuts;
        set
        {
            if (_menuOwnsShortcuts != value)
            {
                _menuOwnsShortcuts = value;
                RegisterKeyBindings();
            }
        }
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    // What had the focus when the palette opened, so that closing it puts the user back there.
    private IInputElement? _focusBeforePalette;
    private MainWindowViewModel? _observed;
    private DocumentViewModel? _observedDocument;
    private readonly RowSelectionSync _rowSelection;
    private readonly TreeSelectionSync _treeSelection;

    // The share of the width the source pane gets beside the table, as a star value next to the table's 1*; it
    // keeps what the user dragged it to while the pane is hidden.
    private double _sourceShare = 0.9;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        Observe(ViewModel);
        ViewModel?.ShowDbcComparison = result => new DbcComparisonDialog { DataContext = result }.ShowDialog<DbcDifferenceLine?>(this);
        ViewModel?.ViewUpdated = async () => await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        RegisterKeyBindings();
    }

    private void RegisterKeyBindings()
    {
        KeyBindings.Clear();

        // The native menu carries every one of these gestures.
        if (!MenuOwnsShortcuts && ViewModel is { } viewModel)
        {
            // Ctrl on Windows and Linux, Cmd on macOS: the modifier is the platform's, not ours.
            KeyModifiers command = MainMenu.PlatformCommandModifier();
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.N, command), Command = viewModel.NewCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.O, command), Command = viewModel.OpenCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.S, command), Command = viewModel.SaveCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.S, command | KeyModifiers.Shift), Command = viewModel.SaveAsCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.W, command), Command = viewModel.CloseDocumentCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Z, command), Command = viewModel.UndoCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Y, command), Command = viewModel.RedoCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Z, command | KeyModifiers.Shift), Command = viewModel.RedoCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F2), Command = viewModel.EditSelectedCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.K, command), Command = viewModel.OpenPaletteCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F, command), Command = viewModel.FocusSearchCommand });
            KeyBindings.Add(new KeyBinding { Gesture = MainMenu.ReplaceGesture(command), Command = viewModel.ReplaceCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.D1, command), Command = viewModel.SwitchViewCommand, CommandParameter = ShellView.Documents });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.D2, command), Command = viewModel.SwitchViewCommand, CommandParameter = ShellView.Folder });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.D3, command), Command = viewModel.SwitchViewCommand, CommandParameter = ShellView.Compare });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.D4, command), Command = viewModel.SwitchViewCommand, CommandParameter = ShellView.Migration });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F8), Command = viewModel.NextFindingCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F8, KeyModifiers.Shift), Command = viewModel.PreviousFindingCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F1), Command = viewModel.About.OpenManualCommand });
            RegisterZoomKeys(viewModel.Settings, command);
        }
    }

    // The plus key is "=" on some keyboards and needs Shift there to say "+"; the number pad has its own keys.
    private void RegisterZoomKeys(SettingsViewModel settings, KeyModifiers command)
    {
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.OemPlus, command), Command = settings.ZoomInCommand });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.OemPlus, command | KeyModifiers.Shift), Command = settings.ZoomInCommand });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Add, command), Command = settings.ZoomInCommand });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.OemMinus, command), Command = settings.ZoomOutCommand });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Subtract, command), Command = settings.ZoomOutCommand });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.D0, command), Command = settings.ResetZoomCommand });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.NumPad0, command), Command = settings.ResetZoomCommand });
    }

    // The menu of macOS matches a shortcut by the character of its key, and its "Zoom in" is Cmd and "=". A
    // keyboard whose plus key says "+" by itself (German and many others) never says "=" with Cmd alone, and one
    // that needs Shift for "+" does not match either. Whatever the menu leaves arrives here as a key press.
    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && IsZoomInOfTheMenu(e) && ViewModel?.Settings.ZoomInCommand is { } zoomIn)
        {
            e.Handled = true;
            if (zoomIn.CanExecute(null))
            {
                zoomIn.Execute(null);
            }
        }
    }

    private bool IsZoomInOfTheMenu(KeyEventArgs e)
    {
        KeyModifiers command = MainMenu.PlatformCommandModifier();
        return MenuOwnsShortcuts
            && e.KeySymbol == "+"
            && (e.KeyModifiers == command || e.KeyModifiers == (command | KeyModifiers.Shift));
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.ZoomPercent))
        {
            ApplyZoom();
        }
    }

    // The zoom scales the layout, not the rendering: a larger zoom leaves the content less room, as a
    // smaller window would. Popups take the scale from the control they open from (see Studio.axaml).
    private void ApplyZoom()
    {
        double scale = Scale;
        ZoomRoot.LayoutTransform = new ScaleTransform(scale, scale);
        ZoomStatus.LayoutTransform = new ScaleTransform(scale, scale);
        PaletteZoom.LayoutTransform = new ScaleTransform(scale, scale);
        FitShell();
    }

    private double Scale => (ViewModel?.Settings.ZoomPercent ?? ZoomLevels.Default) / 100.0;

    // The least room the layout can do with, in its own (unzoomed) units. It is below the window's
    // minimum size, so only a zoom can get there; everything above the status line then scrolls, so
    // that nothing is out of reach.
    private const double ShellMinWidth = 800;
    private const double ShellMinHeight = 470;
    private const double PaletteWidth = 600;

    private void FitShell()
    {
        Size room = ZoomScroll.Bounds.Size / Scale;
        if (room.Width <= 0 || room.Height <= 0)
        {
            return;
        }

        bool narrow = room.Width < ShellMinWidth - 0.5;
        bool low = room.Height < ShellMinHeight - 0.5;
        ZoomScroll.HorizontalScrollBarVisibility = narrow ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        ZoomScroll.VerticalScrollBarVisibility = low ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        Shell.Width = narrow ? ShellMinWidth : double.NaN;
        Shell.Height = low ? ShellMinHeight : double.NaN;

        // The palette lies over what is in sight, whatever is scrolled.
        PaletteCard.Width = Math.Min(PaletteWidth, room.Width - 32);
    }

    private void Observe(MainWindowViewModel? viewModel)
    {
        if (ReferenceEquals(_observed, viewModel))
        {
            return;
        }

        if (_observed is not null)
        {
            _observed.TextEditorUndoRedo = null;
            _observed.Palette.PropertyChanged -= OnPaletteChanged;
            _observed.FocusSearchRequested -= OnFocusSearchRequested;
            _observed.RevealRequested -= OnRevealRequested;
            _observed.SourceRevealRequested -= OnSourceRevealRequested;
            _observed.PropertyChanged -= OnViewModelChanged;
            _observed.Settings.PropertyChanged -= OnSettingsChanged;
        }

        _observed = viewModel;
        if (viewModel is not null)
        {
            viewModel.TextEditorUndoRedo = UndoRedoInFocusedTextBox;
            viewModel.Palette.PropertyChanged += OnPaletteChanged;
            viewModel.FocusSearchRequested += OnFocusSearchRequested;
            viewModel.RevealRequested += OnRevealRequested;
            viewModel.SourceRevealRequested += OnSourceRevealRequested;
            viewModel.PropertyChanged += OnViewModelChanged;
            viewModel.Settings.PropertyChanged += OnSettingsChanged;
        }

        WatchDocument();
        UpdateSourceColumn();
        FitColumns();
        ApplyZoom();
    }

    // Del removes the selected object or sub-object while the tree or the table has the focus; on
    // macOS, where the menu owns the shortcuts, ⌘⌫ as well. Not while typed text is not applied.
    private void OnObjectKeyDown(object? sender, KeyEventArgs e)
    {
        bool remove = (e.Key == Key.Delete && e.KeyModifiers == KeyModifiers.None)
            || (MenuOwnsShortcuts && e.Key == Key.Back && e.KeyModifiers == KeyModifiers.Meta);
        if (!remove || e.Source is TextBox
            || ViewModel is not { ActiveDocument: { IsEditingValue: false } document } viewModel
            || !viewModel.RemoveEntryCommand.CanExecute(null))
        {
            return;
        }

        viewModel.RemoveEntryCommand.Execute(null);
        e.Handled = true;

        FocusSelectedEntry(document);
    }

    // The rows are new after a change of the structure: the focus goes to the selected one, so that the keys keep working.
    private void FocusSelectedEntry(DocumentViewModel document)
        => Dispatcher.UIThread.Post(() =>
        {
            if (document.SelectedEntry is { } entry)
            {
                Control? row = document.IsTableView ? ObjectRows.ContainerFromItem(entry) : ObjectTree.Reveal(entry);
                row?.Focus();
            }
        }, DispatcherPriority.Background);

    // Ctrl+C (⌘C) in the tree or table copies the selected objects, as text their addresses; Ctrl+V (⌘V) adds
    // what was copied. In a text box both are about its text.
    private async void OnObjectCopyKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != MainMenu.PlatformCommandModifier() || e.Source is TextBox || ViewModel is not { ActiveDocument: { } document } viewModel)
        {
            return;
        }

        if (e.Key == Key.C && viewModel.CopyObjectsCommand.CanExecute(null))
        {
            e.Handled = true;
            await viewModel.CopyObjectsCommand.ExecuteAsync(null);
        }
        else if (e.Key == Key.V && viewModel.PasteObjectsCommand.CanExecute(null))
        {
            e.Handled = true;
            await viewModel.PasteObjectsCommand.ExecuteAsync(null);

            // A form that asks for the place has the focus itself.
            if (!document.HasStructureForm)
            {
                FocusSelectedEntry(document);
            }
        }
    }

    // Undo and Redo are offered while a text box has the focus, also when the document has nothing to undo.
    private void OnFocusMoved(object? sender, RoutedEventArgs e)
        => ViewModel?.IsTextEditorFocused = FocusManager?.GetFocusedElement() is TextBox { IsReadOnly: false };

    // While a text box has the focus, Ctrl+Z is about what is typed there: the text box takes the
    // undo, also when it has nothing to undo, and the document's history is left alone.
    private bool UndoRedoInFocusedTextBox(bool redo)
    {
        if (FocusManager?.GetFocusedElement() is not TextBox { IsReadOnly: false } box)
        {
            return false;
        }

        if (redo)
        {
            box.Redo();
        }
        else
        {
            box.Undo();
        }

        return true;
    }

    // Closing the window must not lose what the user changed or created and has not saved; the
    // question is asked for each such document, and one "no" keeps the window open.
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);

        if (e.Cancel || _closeConfirmed || ViewModel is not { } viewModel || !viewModel.Documents.Any(d => d.HasUnsavedChanges || d.HasOpenInput))
        {
            return;
        }

        e.Cancel = true;
        _ = ConfirmAndCloseAsync(viewModel);
    }

    private bool _closeConfirmed;

    private async Task ConfirmAndCloseAsync(MainWindowViewModel viewModel)
    {
        if (await viewModel.ConfirmCloseWindowAsync())
        {
            _closeConfirmed = true;
            Close();
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainWindowViewModel.ActiveDocument) or nameof(MainWindowViewModel.ShowDocument))
        {
            WatchDocument();
            UpdateSourceColumn();
            FitColumns();
            if (ViewModel is { ShowDocument: true, ActiveDocument: { ShowSource: true } shown })
            {
                // Another document's lines are in the list now, at the top.
                PostRevealSource(shown);
            }
        }
    }

    private void WatchDocument()
    {
        if (ReferenceEquals(_observedDocument, ViewModel?.ActiveDocument))
        {
            return;
        }

        if (_observedDocument is not null)
        {
            _observedDocument.PropertyChanged -= OnDocumentChanged;
            _observedDocument.IssueChosen -= OnIssueChosen;
        }

        _observedDocument = ViewModel?.ActiveDocument;
        _rowSelection.Show(_observedDocument);
        _treeSelection.Show(_observedDocument);
        if (_observedDocument is not null)
        {
            _observedDocument.PropertyChanged += OnDocumentChanged;
            _observedDocument.IssueChosen += OnIssueChosen;
        }
    }

    private void OnDocumentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DocumentViewModel.PaneBesideTable) or nameof(DocumentViewModel.IsTableView))
        {
            UpdateSourceColumn();
            FitColumns();
        }
    }

    // The table's columns have minimum widths: what a cell needs, and at least the longest word of the
    // header in the language shown. Where the list is narrower than their sum, the table keeps a width that
    // lets the values be read and scrolls sideways; the header and every row get the same width, so that
    // their columns line up.
    private static readonly double[] CellMinimums = [14, 56, 44, 140, 76, 88, 42, 40, 68, 68];
    private const double ColumnGap = 6;
    private const double TablePadding = 34;
    private const double TableScrollRoom = 94;
    private const double SortMarkWidth = 15;

    private double[] _columnMinimums = CellMinimums;
    private string _headerTitles = string.Empty;

    private void FitTable(double viewport)
    {
        if (viewport > 0)
        {
            double fit = _columnMinimums.Sum() + (ColumnGap * (_columnMinimums.Length - 1)) + TablePadding;
            double width = (viewport >= fit - 0.5 ? viewport : fit + TableScrollRoom) - TablePadding;
            ObjectTableHeader.Width = width;
            ObjectTable.Resources["ObjectRowWidth"] = width;
        }
    }

    // After every layout of the header, because that is when a new language has reached its texts; the
    // widths are worked out again only when a title differs. One pixel is spare, because the drawn text may be a
    // fraction wider than the measured one.
    private void FitHeaders()
    {
        (int Column, TextBlock Text)[] headers =
        [
            .. ObjectTableHeader.Children.OfType<Button>().SelectMany(
                button => button.GetVisualDescendants().OfType<TextBlock>(),
                (button, text) => (Grid.GetColumn(button), text)),
        ];
        string titles = string.Join('\n', headers.Select(h => h.Text.Text));
        if (headers.Length == 0 || titles == _headerTitles)
        {
            return;
        }

        _headerTitles = titles;
        double[] minimums = [.. CellMinimums];
        foreach ((int column, TextBlock text) in headers)
        {
            minimums[column] = Math.Max(minimums[column], Math.Ceiling(LongestWord(text) + SortMarkWidth) + 1);
        }

        _columnMinimums = minimums;
        ObjectTable.Resources["ObjectColumnMinimums"] = minimums;
        FitTable(ObjectRows.Bounds.Width);
    }

    // The widest of the pieces a title can be broken into: at a space or behind a hyphen.
    private static double LongestWord(TextBlock text)
    {
        var typeface = new Typeface(text.FontFamily, text.FontStyle, text.FontWeight);
        return (text.Text ?? string.Empty)
            .Replace("-", "- ", StringComparison.Ordinal)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => new FormattedText(
                word, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, text.FontSize, foreground: null).Width)
            .DefaultIfEmpty()
            .Max();
    }

    // Widths and offsets are compared as the layout rounds them, not bit by bit.
    private static bool Same(double a, double b) => Math.Abs(a - b) < 0.5;

    private static void FollowTableScroll(object? source, ScrollViewer? follower)
    {
        if (source is ScrollViewer leader && follower is not null && !Same(follower.Offset.X, leader.Offset.X))
        {
            follower.Offset = follower.Offset.WithX(leader.Offset.X);
        }
    }

    // In a low window the problems panel leaves the larger part of the height to what is above it.
    private const double ProblemsMaxHeight = 260;
    private const double ProblemsLeastHeight = 180;

    private void FitProblems(double height)
        => ProblemPanel.MaxHeight = Math.Clamp(height * 0.42, ProblemsLeastHeight, ProblemsMaxHeight);

    // The tree and the inspector keep the width the user gave them as long as the window has room for it
    // and for the centre; in a smaller window the inspector gives way first, then the tree, each down to its
    // minimum. A width that differs from the one set here was dragged, and is the new wish.
    private const double TreeMinWidth = 220;
    private const double TableCentreMinWidth = 100;
    private double _treeWish = 320;
    private double _treeSet = 320;
    private double _inspectorWish = 316;
    private double _inspectorSet = 316;

    private void FitColumns()
    {
        ColumnDefinitions columns = DocumentGrid.ColumnDefinitions;
        double total = DocumentGrid.Bounds.Width;
        if (total <= 0)
        {
            return;
        }

        if (columns[0].Width.IsAbsolute && !Same(columns[0].Width.Value, _treeSet))
        {
            _treeWish = columns[0].Width.Value;
        }

        if (columns[6].Width.IsAbsolute && !Same(columns[6].Width.Value, _inspectorSet))
        {
            _inspectorWish = columns[6].Width.Value;
        }

        bool table = ViewModel?.ActiveDocument?.IsTableView == true;
        bool sourceColumn = columns[4].Width.Value > 0;
        double centre = table ? TableCentreMinWidth : CentreMinWidth;
        double splitters = InspectorSplitterWidth + (GridSplitterWidth * (sourceColumn ? 2 : 1));
        double over = _treeWish + centre + _inspectorWish + splitters + (sourceColumn ? columns[4].MinWidth : 0) - total;

        double inspector = Math.Max(InspectorMinWidth, _inspectorWish - Math.Max(0, over));
        over -= _inspectorWish - inspector;
        double tree = Math.Max(TreeMinWidth, _treeWish - Math.Max(0, over));
        over -= _treeWish - tree;

        columns[0].MinWidth = TreeMinWidth;
        columns[2].MinWidth = table ? 0 : Math.Max(CentreLeastWidth, CentreMinWidth - Math.Max(0, over));
        columns[6].MinWidth = InspectorMinWidth;
        _treeSet = tree;
        _inspectorSet = inspector;
        columns[0].Width = new GridLength(tree);
        columns[6].Width = new GridLength(inspector);
    }

    // The card of the chosen finding is the first thing in the inspector; an inspector that was
    // scrolled down would keep it out of sight. Only a choice does this, not a list that is
    // filtered or grouped around the finding that stays chosen.
    private void OnIssueChosen(object? sender, ValidationIssueViewModel issue) => InspectorScroll.Offset = default;

    // Beside the tree the source stands where the file overview was and needs no column. Beside
    // the table it sits in a column of its own: none while it is hidden, a share of the width
    // while it is shown. Hiding it remembers the share it was given.
    private void UpdateSourceColumn()
    {
        ColumnDefinition column = DocumentGrid.ColumnDefinitions[4];
        bool show = ViewModel is { ShowDocument: true, ActiveDocument.PaneBesideTable: true };
        bool shown = column.Width.Value > 0;

        if (show && !shown)
        {
            column.MinWidth = 220;
            column.Width = new GridLength(_sourceShare, GridUnitType.Star);
        }
        else if (!show && shown)
        {
            // Dragging a splitter leaves the columns with whatever lengths it chose (stars or
            // pixels); what is remembered is the proportion the user saw, and the centre goes
            // back to taking the room that is left.
            ColumnDefinition summary = DocumentGrid.ColumnDefinitions[2];
            if (column.ActualWidth > 0 && summary.ActualWidth > 0)
            {
                _sourceShare = Math.Clamp(column.ActualWidth / summary.ActualWidth, 0.2, 5);
            }

            summary.Width = new GridLength(1, GridUnitType.Star);
            column.MinWidth = 0;
            column.Width = new GridLength(0);
        }
    }

    // The inspector's edge moves the inspector alone; the columns left of it share what remains,
    // whichever of them are shown. The centre always keeps room to work in.
    private const double InspectorMinWidth = 280;
    private const double CentreMinWidth = 300;
    // Under a large zoom, when both side panes are at their minimum, the centre gives as well.
    private const double CentreLeastWidth = 240;
    // The two grid splitters are as wide as the theme makes them at least; the inspector's edge is what it says.
    private const double GridSplitterWidth = 6;
    private const double InspectorSplitterWidth = 4;
    private (double X, double Width)? _inspectorDrag;

    private void OnInspectorSplitterPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(DocumentGrid).Properties.IsLeftButtonPressed)
        {
            _inspectorDrag = (e.GetPosition(DocumentGrid).X, DocumentGrid.ColumnDefinitions[6].ActualWidth);
            e.Pointer.Capture(InspectorSplitter);
            e.Handled = true;
        }
    }

    private void OnInspectorSplitterMoved(object? sender, PointerEventArgs e)
    {
        if (_inspectorDrag is { } start)
        {
            SetInspectorWidth(start.Width - (e.GetPosition(DocumentGrid).X - start.X));
        }
    }

    private void OnInspectorSplitterReleased(object? sender, PointerReleasedEventArgs e)
    {
        _inspectorDrag = null;
        e.Pointer.Capture(null);
    }

    private void OnInspectorSplitterKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right)
        {
            SetInspectorWidth(DocumentGrid.ColumnDefinitions[6].ActualWidth + (e.Key == Key.Left ? 16 : -16));
            e.Handled = true;
        }
    }

    private void SetInspectorWidth(double width)
    {
        ColumnDefinitions columns = DocumentGrid.ColumnDefinitions;

        // Something left of the inspector has to give and take the room: the centre, unless the
        // source column does.
        if (!columns[2].Width.IsStar && !columns[4].Width.IsStar)
        {
            columns[2].Width = new GridLength(1, GridUnitType.Star);
        }

        // What stays for the others: the splitters, the tree beside the centre (the table lies over
        // both), the centre, and the source column while it is shown.
        double others = columns[1].ActualWidth + columns[3].ActualWidth + columns[5].ActualWidth
            // The table lies over the tree's column and the centre, and cannot be narrower than that column.
            + (ViewModel?.ActiveDocument?.IsTableView == true
                ? Math.Max(columns[0].ActualWidth, CentreMinWidth)
                : columns[0].ActualWidth + CentreMinWidth)
            + (columns[4].Width.Value > 0 ? columns[4].MinWidth : 0);
        double most = Math.Max(InspectorMinWidth, DocumentGrid.Bounds.Width - others);
        _inspectorWish = _inspectorSet = Math.Clamp(width, InspectorMinWidth, most);
        columns[6].Width = new GridLength(_inspectorSet);
    }

    private void OnSourceRevealRequested(object? sender, int line)
    {
        if (sender is DocumentViewModel document && ReferenceEquals(document, ViewModel?.ActiveDocument))
        {
            PostRevealSource(document, line);
        }
    }

    // The rows exist only after the layout has caught up. The end of the section is scrolled to
    // first, then its header, so that a short section is seen whole and a long one starts at its header.
    // A line that is not the header of the marked section (a finding's line) is scrolled to as it is.
    private void PostRevealSource(DocumentViewModel document, int? line = null)
        => Dispatcher.UIThread.Post(() =>
        {
            // By now another tab may be in front or the pane hidden; the list then shows other lines.
            if (ViewModel is not { ShowDocument: true } viewModel || !ReferenceEquals(viewModel.ActiveDocument, document)
                || !document.ShowSource || document.Source is not { } source)
            {
                return;
            }

            (int first, int last) = source.HighlightedLines;
            if (line is { } requested && (first != requested || first < 1))
            {
                if (requested >= 1 && requested <= source.Lines.Count)
                {
                    SourceLines.ScrollIntoView(requested - 1);
                }
            }
            else if (first >= 1)
            {
                SourceLines.ScrollIntoView(Math.Min(last, source.Lines.Count) - 1);
                SourceLines.ScrollIntoView(first - 1);
            }
        }, DispatcherPriority.Loaded);

    private void OnPaletteChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CommandPaletteViewModel.IsOpen) || sender is not CommandPaletteViewModel palette)
        {
            return;
        }

        if (palette.IsOpen)
        {
            _focusBeforePalette = FocusManager?.GetFocusedElement();
            Dispatcher.UIThread.Post(() =>
            {
                PaletteInput.Focus();
                PaletteInput.SelectAll();
            }, DispatcherPriority.Loaded);
        }
        else
        {
            IInputElement? previous = _focusBeforePalette;
            _focusBeforePalette = null;
            Dispatcher.UIThread.Post(() =>
            {
                // The control may be gone or hidden by now (a document closed, a tab changed).
                if (previous is Visual { IsEffectivelyVisible: true } && previous.Focusable)
                {
                    previous.Focus();
                }
                else
                {
                    Focus();
                }
            }, DispatcherPriority.Loaded);
        }
    }

    private void OnPaletteKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel?.Palette is not { IsOpen: true } palette)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Escape:
                palette.Close();
                break;
            case Key.Down:
                palette.MoveSelection(1);
                break;
            case Key.Up:
                palette.MoveSelection(-1);
                break;
            case Key.Enter:
                palette.RunSelected();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void OnPaletteBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        ViewModel?.Palette.Close();
        e.Handled = true;
    }

    private void OnPaletteResultTapped(object? sender, TappedEventArgs e)
    {
        if ((e.Source as Control)?.DataContext is PaletteItemViewModel item)
        {
            ViewModel?.Palette.Run(item);
        }
    }

    // A tap on the finding that is selected already changes no selection, but still means "go there".
    private void OnIssueTapped(object? sender, TappedEventArgs e)
    {
        if ((e.Source as Control)?.DataContext is ValidationIssueViewModel issue
            && ReferenceEquals(issue, ViewModel?.ActiveDocument?.SelectedIssue))
        {
            ViewModel.ActiveDocument.GoToSelectedIssue();
        }
    }

    // No menu on a finding without a quick fix. Asked only when the menu is asked for, as the search
    // for a fix tries it on the whole document; the menu leaves a handled request alone.
    private void OnFindingContextRequested(object? sender, ContextRequestedEventArgs e)
        => e.Handled = sender is not Control { DataContext: ValidationIssueViewModel { HasFix: true } };

    private void OnFocusSearchRequested(object? sender, EventArgs e)
    {
        if (SearchBox.IsEffectivelyVisible)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
        }
    }

    // The tree and the table scroll to a selection the user made; one the program made may be
    // out of sight. The containers exist only after the layout has caught up with the selection.
    private void OnRevealRequested(object? sender, ObjectEntryViewModel entry)
        => Dispatcher.UIThread.Post(() =>
        {
            if (ViewModel?.ActiveDocument?.IsTableView == true)
            {
                ObjectRows.ScrollIntoView(entry);
            }
            else
            {
                ObjectTree.Reveal(entry);
            }
        }, DispatcherPriority.Loaded);

    /// <summary>Opens the About panel, as the info button does. Used by the macOS application menu.</summary>
    public void ShowAbout()
    {
        Activate();
        AboutButton.Flyout?.ShowAt(AboutButton);
    }

    /// <summary>Offers <paramref name="menu"/> behind a button in the command bar, where there is no menu bar.</summary>
    internal void ShowMenuButton(MainMenu menu)
    {
        MenuButton.Flyout = menu.CreateFlyout();
        MenuButton.IsVisible = true;
    }

    private void OnReplaceWanted(object? sender, RoutedEventArgs e) => ViewModel?.ReplaceCommand.Execute(null);

    // Theme and language are chosen from lists inside flyouts; a choice closes its flyout, as a
    // menu would. Selection changes that come from the view model (start-up, tests) find the
    // flyout closed, and hiding a closed flyout does nothing.
    private void OnMenuSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        ThemeButton.Flyout?.Hide();
        LanguageButton.Flyout?.Hide();
    }

    // Both close the flyout first: the file dialog comes in front of it, and the chip behind it changes.
    private void OnDataSheetChosen(object? sender, RoutedEventArgs e)
    {
        DataSheetChipButton.Flyout?.Hide();
        ViewModel?.ChooseDataSheetCommand.Execute(null);
    }

    private void OnDataSheetFolderWanted(object? sender, RoutedEventArgs e)
    {
        DataSheetChipButton.Flyout?.Hide();
        ViewModel?.AllowFolderCommand.Execute(null);
    }

    private void OnNamedDataSheetWanted(object? sender, RoutedEventArgs e)
    {
        DataSheetChipButton.Flyout?.Hide();
        ViewModel?.UseNamedDataSheetCommand.Execute(null);
    }

    private static string[] DroppedDeviceDescriptions(DragEventArgs e)
        =>
        [
            .. (e.DataTransfer.TryGetFiles() ?? [])
                .Select(f => f.TryGetLocalPath())
                .OfType<string>()
                .Where(p => DeviceDescriptionFormats.TryFromPath(p, out _)),
        ];

    private void OnDragOver(object? sender, DragEventArgs e)
        => e.DragEffects = DroppedDeviceDescriptions(e) is [] ? DragDropEffects.None : DragDropEffects.Copy;

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (DroppedDeviceDescriptions(e) is { Length: > 0 } paths && ViewModel is { } viewModel)
        {
            await viewModel.OpenFilesAsync(paths);
        }
    }
}

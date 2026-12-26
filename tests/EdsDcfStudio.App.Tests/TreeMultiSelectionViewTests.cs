using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Controls;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>Selecting several entries of the object tree with mouse and keyboard, and the commands for them.</summary>
public sealed class TreeMultiSelectionViewTests : IDisposable
{
    private readonly string _settingsDirectory =
        Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_settingsDirectory))
        {
            Directory.Delete(_settingsDirectory, recursive: true);
        }
    }

    private async Task<(MainWindow Window, DocumentViewModel Document, ObjectTreeView Tree)> OpenAsync(string file = "sample-node.dcf")
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_settingsDirectory, "settings.json")).BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");
        var window = new MainWindow { DataContext = viewModel, Width = 1400, Height = 900 };
        window.Show();
        await viewModel.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", file));
        Dispatcher.UIThread.RunJobs();
        return (window, viewModel.ActiveDocument!, window.FindControl<ObjectTreeView>("ObjectTree")!);
    }

    private static ObjectEntryViewModel Entry(DocumentViewModel document, string address)
        => document.Entries.Single(e => e.FullAddress == address);

    private static void ClickOn(MainWindow window, Visual on, RawInputModifiers modifiers = RawInputModifiers.None, MouseButton button = MouseButton.Left)
    {
        Point at = on.TranslatePoint(new Point(on.Bounds.Width / 2, on.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, button, modifiers);
        window.MouseUp(at, button, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    private static TextBlock Heading(ObjectTreeView tree, DocumentViewModel document, string address)
        => tree.Reveal(Entry(document, address))!.GetVisualDescendants().OfType<TextBlock>().First(t => t.Classes.Contains("address"));

    private static void Click(MainWindow window, ObjectTreeView tree, string address, RawInputModifiers modifiers = RawInputModifiers.None, MouseButton button = MouseButton.Left)
        => ClickOn(window, Heading(tree, (DocumentViewModel)tree.DataContext!, address), modifiers, button);

    private static void Press(MainWindow window, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static string[] Selected(DocumentViewModel document) => [.. document.SelectedRows.Select(r => r.FullAddress)];

    private static string[] Marked(ObjectTreeView tree)
        => [.. tree.GetVisualDescendants().OfType<TreeViewItem>().Where(i => i.IsSelected)
            .Select(i => ((ObjectEntryViewModel)i.DataContext!).FullAddress).Order(StringComparer.Ordinal)];

    [AvaloniaFact]
    public async Task Clicks_with_Ctrl_and_Shift_select_several_entries_and_a_plain_one_ends_it()
    {
        (MainWindow window, DocumentViewModel document, ObjectTreeView tree) = await OpenAsync();
        Click(window, tree, "0x6000");

        Click(window, tree, "0x1017", RawInputModifiers.Control);

        Selected(document).Should().Equal("0x1017", "0x6000");
        Marked(tree).Should().Equal("0x1017", "0x6000");
        window.FindControl<Control>("SelectionCard")!.IsEffectivelyVisible.Should().BeTrue();

        Click(window, tree, "0x6000", RawInputModifiers.Shift);
        Selected(document).Should().Equal("0x1017", "0x1018", "0x2000", "0x6000");
        Click(window, tree, "0x1000", RawInputModifiers.Shift);
        Selected(document).Should().Equal(["0x1000", "0x1001", "0x1017"], "a range keeps its start");
        Marked(tree).Should().Equal("0x1000", "0x1001", "0x1017");

        Click(window, tree, "0x1001", button: MouseButton.Right);
        Selected(document).Should().HaveCount(3, "the menu is for all of them");
        Press(window, Key.Escape, PhysicalKey.Escape);

        Click(window, tree, "0x1001");
        Selected(document).Should().Equal("0x1001");
        Marked(tree).Should().Equal("0x1001");
        window.FindControl<Control>("DetailCard")!.IsEffectivelyVisible.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Shift_arrows_and_Ctrl_A_select_in_the_tree()
    {
        (MainWindow window, DocumentViewModel document, ObjectTreeView tree) = await OpenAsync();
        Press(window, Key.A, PhysicalKey.A, RawInputModifiers.Control);
        document.SelectedRows.Should().BeEmpty("nothing in the tree has the focus");
        Click(window, tree, "0x1001");

        Press(window, Key.Down, PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        Press(window, Key.Down, PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        Selected(document).Should().Equal("0x1001", "0x1017", "0x1018");

        for (int i = 0; i < 4; i++)
        {
            Press(window, Key.Up, PhysicalKey.ArrowUp, RawInputModifiers.Shift);
        }

        Selected(document).Should().Equal(["0x1000", "0x1001"], "there is none above the first");
        ((TreeViewItem)window.FocusManager!.GetFocusedElement()!).DataContext.Should().Be(Entry(document, "0x1000"));

        Press(window, Key.Down, PhysicalKey.ArrowDown);
        Selected(document).Should().Equal(["0x1001"], "an arrow alone goes on to one entry");
        Marked(tree).Should().Equal("0x1001");

        Press(window, Key.A, PhysicalKey.A, RawInputModifiers.Control);
        Selected(document).Should().Equal("0x1000", "0x1001", "0x1017", "0x1018", "0x2000", "0x6000", "0x6040");
    }

    [AvaloniaFact]
    public async Task Space_with_Ctrl_or_Shift_selects_the_row_with_the_focus()
    {
        (MainWindow window, DocumentViewModel document, ObjectTreeView tree) = await OpenAsync();
        Click(window, tree, "0x1001");
        tree.Reveal(Entry(document, "0x1018"))!.Focus();

        Press(window, Key.Space, PhysicalKey.Space, RawInputModifiers.Control);
        Selected(document).Should().Equal("0x1001", "0x1018");
        Marked(tree).Should().Equal("0x1001", "0x1018");
        Press(window, Key.Space, PhysicalKey.Space, RawInputModifiers.Control);
        Selected(document).Should().Equal("0x1001");
        tree.Reveal(Entry(document, "0x2000"))!.Focus();
        Press(window, Key.Space, PhysicalKey.Space, RawInputModifiers.Control | RawInputModifiers.Shift);
        Selected(document).Should().Equal(["0x1018", "0x2000"], "the range starts at the row that was gone to last");

        Click(window, tree, "0x1001");
        tree.Reveal(Entry(document, "0x1018"))!.Focus();
        Press(window, Key.Space, PhysicalKey.Space, RawInputModifiers.Shift);
        Selected(document).Should().Equal("0x1001", "0x1017", "0x1018");

        tree.GetVisualDescendants().OfType<TreeViewItem>().First(i => i.DataContext is ObjectAreaViewModel).Focus();
        Press(window, Key.Space, PhysicalKey.Space, RawInputModifiers.Shift);
        Selected(document).Should().Equal(["0x1001", "0x1017", "0x1018"], "an area is no entry");
        tree.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = tree, Key = Key.Space, KeyModifiers = KeyModifiers.Shift });
        Selected(document).Should().HaveCount(3, "the tree itself is no row");
        Marked(tree).Should().Equal("0x1001", "0x1017", "0x1018");

        tree.Reveal(Entry(document, "0x2000"))!.Focus();
        Press(window, Key.Space, PhysicalKey.Space, RawInputModifiers.Alt);
        Selected(document).Should().Equal(["0x2000"], "other keys are left to the tree, which selects one row");
    }

    [AvaloniaFact]
    public async Task An_area_and_the_arrow_that_folds_an_object_are_not_part_of_a_selection()
    {
        (MainWindow window, DocumentViewModel document, ObjectTreeView tree) = await OpenAsync();
        Click(window, tree, "0x6000");
        TreeViewItem identity = (TreeViewItem)tree.Reveal(Entry(document, "0x1018"))!;
        ToggleButton arrow = identity.GetVisualDescendants().OfType<ToggleButton>().First();

        ClickOn(window, arrow, RawInputModifiers.Control);

        identity.IsExpanded.Should().BeTrue();
        Selected(document).Should().Equal("0x6000");

        TextBlock area = tree.GetVisualDescendants().OfType<TextBlock>().First(t => t.DataContext is ObjectAreaViewModel);
        ClickOn(window, area);
        document.SelectedNode.Should().BeOfType<ObjectAreaViewModel>();
        document.SelectedRows.Should().BeEmpty();
        Press(window, Key.A, PhysicalKey.A, RawInputModifiers.Control);

        Click(window, tree, "0x6000");
        Point below = tree.TranslatePoint(new Point(60, tree.Bounds.Height - 10), window)!.Value;
        window.MouseDown(below, MouseButton.Left, RawInputModifiers.Shift);
        window.MouseUp(below, MouseButton.Left, RawInputModifiers.Shift);
        Dispatcher.UIThread.RunJobs();
        Selected(document).Should().Equal(["0x6000"], "there is no row to go to");
    }

    [AvaloniaFact]
    public async Task Delete_removes_the_selected_entries_and_undo_marks_them_again()
    {
        (MainWindow window, DocumentViewModel document, ObjectTreeView tree) = await OpenAsync();
        Click(window, tree, "0x2000");
        Click(window, tree, "0x6000", RawInputModifiers.Shift);

        Press(window, Key.Delete, PhysicalKey.Delete);

        document.Entries.Should().NotContain(e => e.Index == 0x2000 || e.Index == 0x6000);
        Marked(tree).Should().Equal("0x6040");

        document.Undo();
        Dispatcher.UIThread.RunJobs();

        Selected(document).Should().Equal("0x2000", "0x6000");
        Marked(tree).Should().Equal("0x2000", "0x6000");

        document.SearchText = "0x6";
        Dispatcher.UIThread.RunJobs();
        Marked(tree).Should().Equal("0x6000");
        document.SearchText = string.Empty;
        Dispatcher.UIThread.RunJobs();
        Marked(tree).Should().Equal("0x6000");
    }

    [AvaloniaFact]
    public async Task Each_document_shows_its_own_selection_and_closing_the_last_one_empties_the_tree()
    {
        (MainWindow window, DocumentViewModel first, ObjectTreeView tree) = await OpenAsync();
        var viewModel = (MainWindowViewModel)window.DataContext!;
        Click(window, tree, "0x2000");
        Click(window, tree, "0x6000", RawInputModifiers.Control);

        await viewModel.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", "sample-device.eds"));
        Dispatcher.UIThread.RunJobs();
        Marked(tree).Should().BeEmpty();

        viewModel.ActiveDocument = first;
        Dispatcher.UIThread.RunJobs();
        Selected(first).Should().Equal("0x2000", "0x6000");
        Marked(tree).Should().Equal("0x2000", "0x6000");

        while (viewModel.ActiveDocument is not null)
        {
            await viewModel.CloseDocumentCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
        }

        tree.ItemsSource.Should().BeNull();
        Selected(first).Should().Equal(["0x2000", "0x6000"], "the tree does not take the selection from a closed document");
    }

    [AvaloniaFact]
    public async Task The_card_calculates_values_and_opens_the_forms()
    {
        (MainWindow window, DocumentViewModel document, ObjectTreeView tree) = await OpenAsync();
        Click(window, tree, "0x1017");
        Click(window, tree, "0x6040", RawInputModifiers.Control);
        document.SetValueOfSelectedRows("10");
        Dispatcher.UIThread.RunJobs();

        window.FindControl<TextBox>("SelectionFactorBox")!.Text = "2";
        window.FindControl<TextBox>("SelectionOffsetBox")!.Text = "1";
        Dispatcher.UIThread.RunJobs();
        window.FindControl<TextBlock>("SelectionScalePreview")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<Button>("SelectionScaleButton")!.Command!.Execute(null);
        Entry(document, "0x6040").Value.Should().Be("21");

        window.FindControl<Button>("SelectionMoveButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        StructureFormView form = window.GetVisualDescendants().OfType<StructureFormView>().Single();
        form.FindControl<TextBox>("IndexBox")!.IsFocused.Should().BeTrue();
        form.FindControl<TextBox>("IndexBox")!.Text = "1016";
        Dispatcher.UIThread.RunJobs();
        form.FindControl<TextBlock>("FormPreview")!.Text.Should().Contain("0x6040 → 0x603F");
        Press(window, Key.Enter, PhysicalKey.Enter);

        Selected(document).Should().Equal("0x1016", "0x603F");
        Marked(tree).Should().Equal("0x1016", "0x603F");
    }
}

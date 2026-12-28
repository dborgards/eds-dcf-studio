using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Controls;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

public sealed class PdoMapViewTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private async Task<(MainWindow Window, DocumentViewModel Document)> ShowAsync(double height = 800)
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_root, "settings.json")).BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");
        var window = new MainWindow { DataContext = viewModel, Width = 1240, Height = height };
        window.Show();
        await viewModel.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", "pdo-drive.eds"));
        Dispatcher.UIThread.RunJobs();
        return (window, viewModel.ActiveDocument!);
    }

    [AvaloniaFact]
    public async Task Summary_navigates_to_the_matching_card()
    {
        (MainWindow window, DocumentViewModel document) = await ShowAsync();
        document.ShowPdos = true;
        Dispatcher.UIThread.RunJobs();
        var row = document.Pdos!.Summary.Single(r => r.Card.Title == "TPDO 2");
        Button button = window.GetVisualDescendants().OfType<Button>().Single(b => ReferenceEquals(b.DataContext, row));
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        window.GetVisualDescendants().OfType<Button>().Single(b => b.IsFocused).Command.Should().BeSameAs(row.Card.GoToMappingCommand);
    }

    [AvaloniaTheory]
    [InlineData("de")]
    [InlineData("en")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("ja")]
    [InlineData("ko")]
    [InlineData("zh-Hans")]
    public async Task Summary_shows_every_column_at_the_usual_window_width(string language)
    {
        (MainWindow window, DocumentViewModel document) = await ShowAsync();
        SettingsViewModel settings = ((MainWindowViewModel)window.DataContext!).Settings;
        settings.SelectedLanguage = settings.Languages.Single(l => l.Tag == language);
        document.ShowPdos = true;
        Dispatcher.UIThread.RunJobs();

        ItemsControl summary = window.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "PdoSummary");
        ScrollViewer scroll = summary.FindAncestorOfType<ScrollViewer>()!;
        scroll.Extent.Width.Should().BeLessThanOrEqualTo(scroll.Viewport.Width);
        foreach (TextBlock text in scroll.GetVisualDescendants().OfType<Grid>().SelectMany(g => g.Children.OfType<TextBlock>()))
        {
            text.TextLayout.WidthIncludingTrailingWhitespace.Should().BeLessThanOrEqualTo(text.Bounds.Width + 0.5, text.Text);
        }
    }

    [AvaloniaFact]
    public async Task The_button_shows_the_PDOs_beside_the_tree_and_beside_the_table()
    {
        (MainWindow window, DocumentViewModel document) = await ShowAsync();
        Border pane = window.FindControl<Border>("PdoPane")!;
        pane.IsEffectivelyVisible.Should().BeFalse();

        document.SelectPaneCommand.Execute(window.FindControl<RadioButton>("PdosButton")!.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        document.ShowPdos.Should().BeTrue();
        pane.IsEffectivelyVisible.Should().BeTrue();
        Grid.GetColumn(pane).Should().Be(2);
        window.FindControl<Control>("DeviceSummary")!.IsEffectivelyVisible.Should().BeFalse();

        document.IsTableView = true;
        Dispatcher.UIThread.RunJobs();

        Grid.GetColumn(pane).Should().Be(4);
        pane.Bounds.Width.Should().BeGreaterThan(200);
    }

    [AvaloniaFact]
    public async Task The_blocks_are_as_wide_as_the_bits_they_take()
    {
        (MainWindow window, DocumentViewModel document) = await ShowAsync();
        document.ShowPdos = true;
        Dispatcher.UIThread.RunJobs();

        ItemsControl frame = window.GetVisualDescendants().OfType<ItemsControl>()
            .First(i => i.Classes.Contains("frame") && i.DataContext is PdoViewModel { Title: "RPDO 1" });
        BitPanel panel = frame.GetVisualDescendants().OfType<BitPanel>().Single();
        double bit = panel.Bounds.Width / 64;

        bit.Should().BeGreaterThan(3);
        panel.Children.Select(c => c.Bounds.Left).Should().SatisfyRespectively(
            first => first.Should().Be(0),
            second => second.Should().BeApproximately(16 * bit, 1),
            free => free.Should().BeApproximately(48 * bit, 1));
        panel.Children[^1].Bounds.Right.Should().BeApproximately(panel.Bounds.Width, 1);
    }

    [AvaloniaFact]
    public async Task A_click_on_a_block_selects_the_entry()
    {
        (MainWindow window, DocumentViewModel document) = await ShowAsync();
        document.ShowPdos = true;
        Dispatcher.UIThread.RunJobs();

        Button block = window.GetVisualDescendants().OfType<Button>()
            .First(b => b.Classes.Contains("block") && b.DataContext is PdoEntryViewModel { Address: "0x607A:00" });
        block.Command!.Execute(block.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        document.SelectedEntry!.FullAddress.Should().Be("0x1600:02");
        block.Classes.Should().Contain("selected");
    }

    [AvaloniaFact]
    public async Task Entries_with_findings_carry_the_mark_of_the_tree()
    {
        (MainWindow window, DocumentViewModel document) = await ShowAsync();
        document.ShowPdos = true;
        Dispatcher.UIThread.RunJobs();

        PdoMapView view = window.GetVisualDescendants().OfType<PdoMapView>().Single();
        view.GetVisualDescendants().OfType<FindingMark>()
            .Where(m => m.FindControl<Control>("ErrorMark")!.IsEffectivelyVisible)
            .Select(m => ((ObjectEntryViewModel)m.DataContext!).FullAddress)
            .Should().Equal("0x1602", "0x1602:04", "0x1A01", "0x1A05", "0x1A05:01");
    }

    private static Point Centre(Visual control, Visual window)
        => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    private static Border Card(MainWindow window, string title)
        => window.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("pdo") && b.DataContext is PdoViewModel pdo && pdo.Title == title);

    [AvaloniaFact]
    public async Task An_object_dropped_on_a_PDO_is_mapped_into_it()
    {
        (MainWindow window, DocumentViewModel document) = await ShowAsync(1500);
        document.ShowPdos = true;
        document.GoTo(0x6060, null);
        Dispatcher.UIThread.RunJobs();
        using DataTransfer data = ObjectDrag.Data(document.SelectedEntry!);

        // One that cannot take it is not marked, and nothing happens there.
        Point full = Centre(Card(window, "TPDO 1"), window);
        window.DragDrop(full, RawDragEventType.DragEnter, data, DragDropEffects.Link);
        window.DragDrop(full, RawDragEventType.DragOver, data, DragDropEffects.Link);
        Card(window, "TPDO 1").Classes.Should().NotContain("droptarget");
        window.DragDrop(full, RawDragEventType.Drop, data, DragDropEffects.Link);
        document.IsModified.Should().BeFalse();

        Point free = Centre(Card(window, "RPDO 2"), window);
        window.DragDrop(free, RawDragEventType.DragEnter, data, DragDropEffects.Link);
        window.DragDrop(free, RawDragEventType.DragOver, data, DragDropEffects.Link);
        Card(window, "RPDO 2").Classes.Should().Contain("droptarget");
        window.DragDrop(free, RawDragEventType.Drop, data, DragDropEffects.Link);
        Dispatcher.UIThread.RunJobs();

        document.Pdos!.Groups[0].Pdos[1].Usage.Should().Be("8 of 64 bits used, 56 free");
        Card(window, "RPDO 2").Classes.Should().NotContain("droptarget");
    }

    // Avalonia hands macOS no type at all for a drag of in-process formats only, and then no window
    // takes the drop. The headless platform passes the data on as it is and does not show that.
    [AvaloniaFact]
    public async Task A_drag_carries_a_format_the_operating_system_sees_but_no_text()
    {
        (_, DocumentViewModel document) = await ShowAsync();
        document.GoTo(0x6060, null);

        using DataTransfer data = ObjectDrag.Data(document.SelectedEntry!);

        data.Items.Should().ContainSingle().Which.Formats.Should().Contain(f => f.Kind == DataFormatKind.Application);
        data.Formats.Should().Contain(ObjectDrag.Format).And.NotContain(DataFormat.Text);
    }

    [AvaloniaFact]
    public async Task The_view_says_how_an_object_is_mapped()
    {
        (MainWindow window, DocumentViewModel document) = await ShowAsync();
        document.ShowPdos = true;
        Dispatcher.UIThread.RunJobs();

        window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PdoHowToMap").IsEffectivelyVisible.Should().BeTrue();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_object_is_dragged_from_the_tree_and_from_the_table(bool table)
    {
        (MainWindow window, DocumentViewModel document) = await ShowAsync(1500);
        document.IsTableView = table;
        document.ShowPdos = true;
        document.GoTo(0x6060, null);
        Dispatcher.UIThread.RunJobs();
        Control list = window.FindControl<Control>(table ? "ObjectRows" : "ObjectTree")!;
        TextBlock row = list.GetVisualDescendants().OfType<TextBlock>()
            .First(t => t.IsEffectivelyVisible && t.DataContext is ObjectEntryViewModel { FullAddress: "0x6060" });

        Point from = Centre(row, window), to = Centre(Card(window, "RPDO 2"), window);
        window.MouseDown(from, MouseButton.Left);
        foreach (Point at in new[] { new Point(from.X + 10, from.Y), to, new Point(to.X + 1, to.Y) })
        {
            window.MouseMove(at, RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
        }

        window.MouseUp(to, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        document.Pdos!.Groups[0].Pdos[1].Usage.Should().Be("8 of 64 bits used, 56 free");
    }

    [AvaloniaTheory]
    [InlineData(PhysicalKey.Delete)]
    [InlineData(PhysicalKey.Backspace)]
    public async Task The_delete_keys_take_out_the_entry_whose_block_was_clicked(PhysicalKey key)
    {
        (MainWindow window, DocumentViewModel document) = await ShowAsync(1500);
        document.ShowPdos = true;
        Dispatcher.UIThread.RunJobs();
        Button block = window.GetVisualDescendants().OfType<Button>()
            .First(b => b.Classes.Contains("block") && b.DataContext is PdoEntryViewModel { Address: "0x6040:00" });
        Point at = Centre(block, window);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        window.KeyPressQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        document.Pdos!.Groups[0].Pdos[0].Entries.Where(e => e.IsActive).Select(e => e.Address).Should().Equal("0x607A:00");

        // The entry that moved up has the focus, so that the key can be pressed again.
        window.KeyPressQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        document.Pdos.Groups[0].Pdos[0].Entries.Should().NotContain(e => e.IsActive);

        document.Undo();
        document.Undo();
        document.IsModified.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Blocks_and_rows_have_a_menu_that_takes_the_entry_out()
    {
        (MainWindow window, DocumentViewModel document) = await ShowAsync(1500);
        document.ShowPdos = true;
        Dispatcher.UIThread.RunJobs();

        foreach (string kind in new[] { "block", "entry" })
        {
            Button button = window.GetVisualDescendants().OfType<Button>()
                .First(b => b.Classes.Contains(kind) && b.DataContext is PdoEntryViewModel { Address: "0x6040:00" });
            button.ContextMenu!.Open(button);
            Dispatcher.UIThread.RunJobs();
            MenuItem remove = button.ContextMenu.Items.OfType<MenuItem>().Last();
            remove.Command.Should().BeSameAs(((PdoEntryViewModel)button.DataContext!).RemoveCommand);
            button.ContextMenu.Close();
        }
    }

    [AvaloniaFact]
    public async Task Changing_a_mapping_leaves_the_view_where_it_was_scrolled_to()
    {
        (MainWindow window, DocumentViewModel document) = await ShowAsync();
        document.ShowPdos = true;
        Dispatcher.UIThread.RunJobs();
        ScrollViewer scroll = window.GetVisualDescendants().OfType<PdoMapView>().Single().FindControl<ScrollViewer>("PdoScroll")!;
        scroll.Offset = new Vector(0, 300);
        Dispatcher.UIThread.RunJobs();

        document.Pdos!.Groups[1].Pdos[0].Entries[0].MoveDownCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        scroll.Offset.Y.Should().Be(300);
    }
}

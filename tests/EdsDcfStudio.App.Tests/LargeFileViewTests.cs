using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.App.Controls;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>The tree of a file with thousands of objects: it creates the rows in sight and behaves as if it had all of them.</summary>
public sealed class LargeFileViewTests : IDisposable
{
    private const int ObjectCount = 5000;

    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public LargeFileViewTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [AvaloniaFact]
    public async Task Only_the_rows_in_sight_are_created()
    {
        (MainWindow window, _) = await OpenAsync();

        Rows(window).Should().HaveCountLessThan(200, "a row for each of the 5000 objects takes many seconds");
    }

    [AvaloniaFact]
    public async Task Going_to_an_object_far_away_scrolls_the_tree_to_it()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();

        document.GoTo(0x3000, 2).Should().BeTrue();
        Settle(window);

        TreeViewItem row = Row(window, document.SelectedEntry!);
        row.IsSelected.Should().BeTrue();
        ShouldBeInSight(window, row);
    }

    [AvaloniaFact]
    public async Task A_range_has_the_rows_between_that_were_never_created()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        document.GoTo(0x2000, null);
        Settle(window);
        ObjectEntryViewModel first = document.SelectedEntry!;
        ObjectEntryViewModel last = document.Entries.Single(e => e.Index == 0x3000 && e.SubIndex is null);
        var tree = window.FindControl<ObjectTreeView>("ObjectTree")!;
        Control row = tree.Reveal(last)!;
        Settle(window);
        Point at = row.TranslatePoint(new Point(120, 10), window)!.Value;

        window.MouseDown(at, MouseButton.Left, RawInputModifiers.Shift);
        window.MouseUp(at, MouseButton.Left, RawInputModifiers.Shift);
        Settle(window);

        document.SelectedRows.Should().HaveCount(document.Entries.Count(e => e.SubIndex is null && e.Index >= first.Index && e.Index <= last.Index));
        document.SelectedRows.Count.Should().BeGreaterThan(1000);
        document.SelectedEntry.Should().BeSameAs(last);
        Row(window, last).IsSelected.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Scrolling_away_and_back_keeps_the_selection_and_what_is_expanded()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        document.GoTo(0x2100, 3);
        Settle(window);
        ObjectEntryViewModel selected = document.SelectedEntry!;
        ScrollViewer scroll = Scroll(window);
        Vector home = scroll.Offset;

        foreach (double part in new[] { 0.3, 0.6, 1, 0.5 })
        {
            scroll.Offset = new Vector(0, part * scroll.Extent.Height);
            Settle(window);
            scroll.Offset.Y.Should().BeGreaterThan(1000, "the selected row must not pull the tree back");
            document.SelectedEntry.Should().BeSameAs(selected);
        }

        scroll.Offset = home;
        Settle(window);

        document.SelectedEntry.Should().BeSameAs(selected);
        selected.Parent!.IsExpanded.Should().BeTrue();
        Row(window, selected).IsSelected.Should().BeTrue();
        document.Areas.SelectMany(a => a.Children).Where(o => o.IsExpanded).Should().Equal(selected.Parent);
    }

    [AvaloniaFact]
    public async Task The_arrow_keys_go_on_from_a_row_that_was_scrolled_out_of_sight()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        document.GoTo(0x2801, null);
        Settle(window);
        Row(window, document.SelectedEntry!).Focus();
        Scroll(window).Offset = default;
        Settle(window);

        window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
        Settle(window);
        document.SelectedEntry!.Index.Should().Be(0x2800);
        ShouldBeInSight(window, Row(window, document.SelectedEntry));

        window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        Settle(window);
        document.SelectedEntry!.Index.Should().Be(0x2802);
    }

    [AvaloniaFact]
    public async Task Holding_an_arrow_key_walks_through_the_tree_in_both_directions()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        document.GoTo(0x2100, null);
        document.SelectedEntry!.IsExpanded = true;
        Settle(window);
        Row(window, document.SelectedEntry).Focus();

        for (int i = 0; i < 100; i++)
        {
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            Settle(window);
        }

        // 0x2100 has the sub-objects 0 to 3; each is one step.
        document.SelectedEntry!.Index.Should().Be(0x2100 + 96);
        ShouldBeInSight(window, Row(window, document.SelectedEntry));

        for (int i = 0; i < 100; i++)
        {
            window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
            Settle(window);
        }

        document.SelectedEntry!.FullAddress.Should().Be("0x2100");
    }

    [AvaloniaFact]
    public async Task Rows_that_become_higher_do_not_overlap()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        var tree = window.FindControl<TreeView>("ObjectTree")!;
        double extent = Scroll(window).Extent.Height;

        tree.Styles.Add(new Style(x => x.OfType<TreeViewItem>()) { Setters = { new Setter(Layoutable.MinHeightProperty, 60d) } });
        Settle(window);

        Scroll(window).Extent.Height.Should().BeGreaterThan(extent * 1.5);
        document.GoTo(0x3000, null).Should().BeTrue();
        Settle(window);
        TreeViewItem row = Row(window, document.SelectedEntry!);
        ShouldBeInSight(window, row);
        TreeViewItem[] rows = [.. row.GetVisualParent()!.GetVisualChildren().OfType<TreeViewItem>().OrderBy(r => r.Bounds.Top)];
        rows.Zip(rows.Skip(1)).Should().OnlyContain(pair => pair.Second.Bounds.Top >= pair.First.Bounds.Bottom - 0.01);
        row.Bounds.Height.Should().BeApproximately(60, 0.01);
    }

    [AvaloniaFact]
    public async Task Up_from_an_area_goes_to_the_last_object_of_the_area_before()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        var tree = window.FindControl<TreeView>("ObjectTree")!;
        ObjectTreeNodeViewModel last = document.Areas[^1];
        ObjectTreeNodeViewModel before = document.Areas[^2];
        last.Children.Should().NotBeEmpty();
        document.SelectedNode = last;
        Settle(window);
        tree.ContainerFromItem(last)!.Focus();

        window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
        Settle(window);

        document.SelectedNode.Should().BeSameAs(before.Children[^1]);
    }

    [AvaloniaFact]
    public async Task The_selection_is_in_sight_after_a_search_is_cleared_and_after_the_table()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        document.SearchText = "0x3100";
        Settle(window);
        document.GoTo(0x3100, null);
        document.SearchText = string.Empty;
        Settle(window);
        ShouldBeInSight(window, Row(window, document.SelectedEntry!));

        document.IsTableView = true;
        Settle(window);
        document.GoTo(0x2400, null);
        Settle(window);
        document.IsTableView = false;
        Settle(window);
        ShouldBeInSight(window, Row(window, document.SelectedEntry!));
    }

    // The horizontal scroll bar lies over the rows and takes the click.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_last_row_can_be_scrolled_clear_of_the_horizontal_scroll_bar(bool table)
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        document.IsTableView = table;
        window.Width = 700;
        Settle(window);
        Control list = window.FindControl<Control>(table ? "ObjectRows" : "ObjectTree")!;
        ScrollViewer scroll = list.GetVisualDescendants().OfType<ScrollViewer>().First();

        for (int i = 0; i < 5; i++)
        {
            scroll.Offset = new Vector(0, scroll.Extent.Height);
            Settle(window);
        }

        ScrollBar bar = scroll.GetVisualDescendants().OfType<ScrollBar>().Single(b => b.Orientation == Avalonia.Layout.Orientation.Horizontal && ReferenceEquals(b.TemplatedParent, scroll));
        double bottom = list.GetVisualDescendants()
            .OfType<Control>().Where(c => c is TreeViewItem or ListBoxItem && c.IsEffectivelyVisible)
            .Max(r => r.TranslatePoint(new Point(0, r.Bounds.Height), scroll)!.Value.Y);
        bottom.Should().BeLessThanOrEqualTo(bar.TranslatePoint(default, scroll)!.Value.Y + 0.5).And.BeGreaterThan(scroll.Bounds.Height / 2);
    }

    [AvaloniaFact]
    public async Task The_findings_of_an_edit_follow_it_on_the_UI_thread()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        document.GoTo(0x2100, 0).Should().BeTrue();
        Settle(window);
        ObjectFieldViewModel field = document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = "2";
        bool onUiThread = false;
        document.PropertyChanged += (_, e) => onUiThread |= e.PropertyName == nameof(DocumentViewModel.Issues) && Dispatcher.UIThread.CheckAccess();

        field.Commit().Should().BeTrue();
        document.EditsChecked.IsCompleted.Should().BeFalse("the edit does not wait for the check");
        await document.EditsChecked;
        Settle(window);

        onUiThread.Should().BeTrue();
        document.Issues.Should().Contain(i => i.Code == "OBJ007" && i.IsNewSinceSave);
    }

    private async Task<(MainWindow Window, DocumentViewModel Document)> OpenAsync()
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_directory, "settings.json")).BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        var window = new MainWindow { DataContext = viewModel, Width = 1240, Height = 800 };
        window.Show();

        (await viewModel.OpenFileAsync(WriteFile())).Should().BeTrue();
        Settle(window);
        return (window, viewModel.ActiveDocument!);
    }

    // Every fourth object is an array of three elements, the last ten lie in the area of the device profile.
    private string WriteFile()
    {
        ElectronicDataSheet sheet = CanOpenFile.Eds.ReadFile(Path.Join(AppContext.BaseDirectory, "TestData", "sample-device.eds"));
        foreach (int i in Enumerable.Range(0, ObjectCount))
        {
            ushort index = (ushort)(i < ObjectCount - 10 ? 0x2100 + i : 0x6800 + i);
            sheet.ObjectDictionary.Objects[index] = i % 4 == 0 ? Array(index) : Variable(index);
            (index < 0x6000 ? sheet.ObjectDictionary.ManufacturerObjects : sheet.ObjectDictionary.OptionalObjects).Add(index);
        }

        string path = Path.Join(_directory, "large.eds");
        CanOpenFile.Eds.WriteFile(sheet, path);
        return path;
    }

    private static CanOpenObject Variable(ushort index) => new()
    {
        Index = index,
        ParameterName = $"Parameter {index:X4}",
        ObjectType = 0x7,
        DataType = 0x6,
        AccessType = AccessType.ReadWrite,
        DefaultValue = "1",
    };

    private static CanOpenObject Array(ushort index)
    {
        var array = new CanOpenObject { Index = index, ParameterName = $"Channels {index:X4}", ObjectType = 0x8, SubNumber = 4 };
        foreach (byte sub in new byte[] { 0, 1, 2, 3 })
        {
            array.SubObjects[sub] = new CanOpenSubObject
            {
                SubIndex = sub,
                ParameterName = sub == 0 ? "Highest sub-index supported" : $"Channel {sub}",
                ObjectType = 0x7,
                DataType = (ushort)(sub == 0 ? 0x5 : 0x6),
                AccessType = sub == 0 ? AccessType.Constant : AccessType.ReadWrite,
                DefaultValue = sub == 0 ? "3" : "1",
            };
        }

        return array;
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static TreeViewItem[] Rows(MainWindow window)
        => [.. window.FindControl<TreeView>("ObjectTree")!.GetVisualDescendants().OfType<TreeViewItem>().Where(r => r.IsEffectivelyVisible)];

    private static TreeViewItem Row(MainWindow window, ObjectEntryViewModel entry)
        => Rows(window).Should().ContainSingle(r => ReferenceEquals(r.DataContext, entry)).Subject;

    private static ScrollViewer Scroll(MainWindow window)
        => window.FindControl<TreeView>("ObjectTree")!.GetVisualDescendants().OfType<ScrollViewer>().First();

    private static void ShouldBeInSight(MainWindow window, TreeViewItem row)
    {
        ScrollViewer scroll = Scroll(window);
        double top = row.TranslatePoint(default, scroll)!.Value.Y;
        top.Should().BeInRange(-1, scroll.Bounds.Height - 10);
    }
}

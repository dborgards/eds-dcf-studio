using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Controls;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>Nothing may overlap or be crushed where the window is small.</summary>
public sealed class SmallWindowTests : IDisposable
{
    private readonly string _directory =
        Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public SmallWindowTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        Directory.Delete(_directory, recursive: true);
    }

    private static void Settle()
    {
        for (int i = 0; i < 4; i++)
        {
            Dispatcher.UIThread.RunJobs();
        }
    }

    private async Task<(MainWindow Window, DocumentViewModel Document)> OpenAsync(
        string language, double width, double height, string? file = null)
    {
        ServiceProvider services = App
            .ConfigureServices(Application.Current!, () => null, Path.Join(_directory, "settings.json"))
            .BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == language);
        var window = new MainWindow { DataContext = viewModel, Width = width, Height = height };
        MainMenu.Attach(window, viewModel, services.GetRequiredService<ILocalizer>(), isMacOS: false);
        window.Show();
        await viewModel.OpenFileAsync(file ?? BrokenFile());
        Settle();
        return (window, viewModel.ActiveDocument!);
    }

    // Two findings: an object without its name, and a record that counts more sub-objects than it has.
    private string BrokenFile()
    {
        string text = File.ReadAllText(Path.Join(AppContext.BaseDirectory, "TestData", "sample-device.eds"))
            .Replace("ParameterName=Device Type", "ParameterName=", StringComparison.Ordinal)
            .Replace("SubNumber=3", "SubNumber=7", StringComparison.Ordinal);
        string path = Path.Join(_directory, "broken.eds");
        File.WriteAllText(path, text);
        return path;
    }

    private static void Modify(DocumentViewModel document)
    {
        document.GoTo(0x1017, null).Should().BeTrue();
        EditableFieldViewModel field = document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = "1000";
        field.Commit();
        Settle();
    }

    private static Rect Area(Visual control, Visual window)
        => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static void AssertApart(Window window, params Control[] controls)
    {
        Control[] shown = [.. controls.Where(c => c.IsEffectivelyVisible)];
        for (int i = 0; i < shown.Length; i++)
        {
            Rect first = Area(shown[i], window);
            first.Right.Should().BeLessThanOrEqualTo(window.ClientSize.Width, $"{shown[i].Name} is inside the window");
            for (int j = i + 1; j < shown.Length; j++)
            {
                first.Deflate(0.5).Intersects(Area(shown[j], window).Deflate(0.5))
                    .Should().BeFalse($"{shown[i].Name} and {shown[j].Name} must not overlap");
            }
        }
    }

    private static T Named<T>(Window window, string name)
        where T : Control => window.FindControl<T>(name)!;

    [AvaloniaTheory]
    [InlineData("de")]
    [InlineData("en")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("ja")]
    [InlineData("ko")]
    [InlineData("zh-Hans")]
    public async Task The_header_of_the_tree_stays_inside_a_narrow_tree(string language)
    {
        (MainWindow window, _) = await OpenAsync(language, 1240, 700);
        ColumnDefinition tree = Named<Grid>(window, "DocumentGrid").ColumnDefinitions[0];
        foreach (int width in new[] { 220, 260, 320, 380, 420, 421, 460 })
        {
            tree.Width = new GridLength(width);
            Settle();

            Rect pane = Area(Named<Border>(window, "ObjectDictionary"), window);
            pane.Width.Should().Be(width);
            Area(Named<Button>(window, "AddObjectButton"), window).Right.Should().BeLessThanOrEqualTo(pane.Right, $"the tree is {width} wide");
        }
    }

    // Every view keeps its name, and they take one line, so that the panes below keep their height.
    [AvaloniaTheory]
    [InlineData("de")]
    [InlineData("en")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("ja")]
    [InlineData("ko")]
    [InlineData("zh-Hans")]
    public async Task The_names_of_all_views_fit_into_one_line_of_the_smallest_window(string language)
    {
        (MainWindow window, _) = await OpenAsync(language, 900, 560);
        RadioButton[] views = [.. Named<WrapPanel>(window, "ViewButtons").Children.OfType<RadioButton>().Where(b => b.IsVisible)];

        views.Should().HaveCount(7);
        (views.Max(v => Area(v, window).Y) - views.Min(v => Area(v, window).Y))
            .Should().BeLessThan(views.Min(v => v.Bounds.Height) / 2, "they stand in one line, whatever the fonts of the platform differ by");
        AssertApart(window, [.. views, Named<Button>(window, "ExportButton"), Named<Button>(window, "ReuseButton")]);
        views.SelectMany(v => v.GetVisualDescendants().OfType<TextBlock>()).Should().HaveCount(7).And.OnlyContain(t => t.IsEffectivelyVisible);
    }

    [AvaloniaTheory]
    [InlineData("de", 900)]
    [InlineData("en", 900)]
    [InlineData("es", 900)]
    [InlineData("fr", 900)]
    [InlineData("it", 900)]
    [InlineData("ja", 900)]
    [InlineData("ko", 900)]
    [InlineData("zh-Hans", 900)]
    [InlineData("de", 1240)]
    public async Task The_tool_bars_of_a_small_window_do_not_overlap(string language, int width)
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync(language, width, 560);
        Modify(document);
        document.Issues.Should().NotBeEmpty();

        AssertApart(
            window,
            Named<Button>(window, "MenuButton"),
            Named<Image>(window, "BrandMark"),
            Named<TextBlock>(window, "BrandName"),
            Named<Button>(window, "NewButton"),
            Named<Button>(window, "OpenButton"),
            Named<Button>(window, "SaveButton"),
            Named<Button>(window, "UndoButton"),
            Named<Button>(window, "RedoButton"),
            Named<Button>(window, "SearchButton"),
            Named<Button>(window, "ThemeButton"),
            Named<Button>(window, "LanguageButton"),
            Named<Button>(window, "AboutButton"));
        AssertApart(
            window,
            Named<ToggleButton>(window, "ErrorsToggle"),
            Named<ToggleButton>(window, "WarningsToggle"),
            Named<TextBox>(window, "ProblemFilterBox"),
            Named<ComboBox>(window, "GroupingBox"));
        AssertApart(
            window,
            Named<TextBlock>(window, "IssueSummary"),
            Named<Button>(window, "ValidateButton"),
            Named<Button>(window, "ExportReportButton"),
            Named<Button>(window, "ValidationOptionsButton"),
            Named<Button>(window, "CollapseProblemsButton"));

        // Inside their own panel, not only inside the window.
        Rect panel = Area(Named<DockPanel>(window, "ProblemPanel"), window);
        Area(Named<ComboBox>(window, "GroupingBox"), window).Right.Should().BeLessThanOrEqualTo(panel.Right);
        Named<Button>(window, "SearchButton").Bounds.Width.Should().BeGreaterThanOrEqualTo(120);
        Named<TextBox>(window, "SearchBox").Bounds.Width.Should().BeGreaterThanOrEqualTo(120);
    }

    // INI_OBJECT_KEY_NOT_SUPPORTED on 0x1F50: the code alone nearly fills the line, so the line number
    // had no room beside it and pushed the finding out of the pane.
    [AvaloniaTheory]
    [InlineData("de", 1240)]
    [InlineData("fr", 1240)]
    [InlineData("de", 900)]
    public async Task A_finding_with_a_long_rule_code_stays_inside_the_details(string language, int width)
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync(
            language, width, 800, Path.Join(AppContext.BaseDirectory, "TestData", "convert-node.dcf"));

        document.GoTo(0x1F50, null).Should().BeTrue();
        Settle();

        TextBlock[] texts = [.. Named<ItemsControl>(window, "EntryFindingList").GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible)];
        texts.Should().Contain(t => t.Name == "EntryFindingLine");
        double edge = Area(Named<ScrollViewer>(window, "InspectorScroll"), window).Right;
        texts.Should().OnlyContain(t => Area(t, window).Right <= edge);
    }

    // The two chips of a new document left the name beside them no width at all.
    [AvaloniaTheory]
    [InlineData("de")]
    [InlineData("fr")]
    public async Task The_name_of_a_new_document_shows_beside_its_chips_in_a_small_window(string language)
    {
        (MainWindow window, _) = await OpenAsync(language, 900, 560, Path.Join(AppContext.BaseDirectory, "TestData", "sample-device.eds"));
        var viewModel = (MainWindowViewModel)window.DataContext!;
        viewModel.CreateDcfCommand.Execute(null);
        viewModel.DcfForm!.NodeIdText = "5";
        viewModel.DcfForm.CreateCommand.Execute(null);
        Settle();

        SelectableTextBlock name = Named<Views.FieldView>(window, "ProductNameField")
            .GetVisualDescendants().OfType<SelectableTextBlock>().Single(t => t.Name == "ValueText");
        Border badge = Named<Border>(window, "UnsavedBadge");

        badge.IsEffectivelyVisible.Should().BeTrue();
        name.Bounds.Width.Should().BeGreaterThanOrEqualTo(100);
        Area(name, window).Intersects(Area(badge, window)).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task A_long_device_name_stays_on_one_line()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync("de", 900, 560);
        EditableFieldViewModel name = document.ProductNameField;
        SelectableTextBlock shown = Named<Views.FieldView>(window, "ProductNameField")
            .GetVisualDescendants().OfType<SelectableTextBlock>().Single(t => t.Name == "ValueText");
        double oneLine = shown.Bounds.Height;

        name.BeginEdit();
        name.EditText = "Proportional Directional Control Valve with Integrated Electronics";
        name.Commit();
        Settle();

        shown.Bounds.Height.Should().Be(oneLine);
        ToolTip.GetTip(shown).Should().Be(name.Text);
    }

    [AvaloniaTheory]
    [InlineData(900, true)]
    [InlineData(1600, false)]
    public async Task A_card_puts_a_value_below_its_label_only_where_the_cards_are_narrow(int width, bool below)
    {
        (MainWindow window, _) = await OpenAsync("fr", width, 800);
        Views.FieldView value = Named<Views.FieldView>(window, "RevisionNumberField");
        TextBlock label = ((Grid)value.Parent!).Children.OfType<TextBlock>().Single();

        (Area(value, window).Y >= Area(label, window).Bottom).Should().Be(below);
    }

    [AvaloniaTheory]
    [InlineData(1240, 800)]
    [InlineData(900, 560)]
    public async Task The_table_beside_the_source_keeps_its_columns_and_scrolls_with_its_header(int width, int height)
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync("de", width, height);
        document.IsTableView = true;
        document.ShowSource = true;
        Settle();

        ListBox rows = Named<ListBox>(window, "ObjectRows");
        Grid header = Named<Grid>(window, "ObjectTableHeader");
        Button name = header.Children.OfType<Button>().ElementAt(2);
        name.Bounds.Width.Should().BeGreaterThanOrEqualTo(140);

        ScrollViewer scroll = (ScrollViewer)rows.Scroll!;
        scroll.Extent.Width.Should().BeGreaterThan(scroll.Viewport.Width, "the table is wider than its pane");
        scroll.Offset = new Vector(120, 0);
        Settle();

        TextBlock firstName = rows.ContainerFromIndex(1)!.GetVisualDescendants().OfType<TextBlock>()
            .First(t => t.Text == ((ObjectEntryViewModel)rows.Items[1]!).Name);
        Area(firstName, window).X.Should().BeApproximately(Area(name, window).X, 0.5);
        Named<ScrollViewer>(window, "ObjectTableHeaderScroll").Offset.X.Should().Be(120);

        rows.SelectedIndex = 2;
        Settle();
        scroll.Offset.X.Should().Be(120, "choosing a row must not move the table sideways");
    }

    // 1240 by 800 is the size the window opens with. A title of several words may wrap, but no word of it
    // is broken, and every column ends in sight (but for Japanese, see below).
    [AvaloniaTheory]
    [InlineData("de")]
    [InlineData("en")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("ja")]
    [InlineData("ko")]
    [InlineData("zh-Hans")]
    public async Task No_header_of_the_table_is_cut_at_the_opening_size(string language)
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync(language, 1240, 800);
        document.IsTableView = true;
        document.ShowSource = false;
        Settle();

        ListBox rows = Named<ListBox>(window, "ObjectRows");
        Grid header = Named<Grid>(window, "ObjectTableHeader");
        Button[] columns = [.. header.Children.OfType<Button>()];
        columns.Should().HaveCount(9);

        // Each column sorted in turn, so that the arrow is beside every title once.
        foreach (Button column in columns)
        {
            column.Command!.Execute(null);
            Settle();

            TextBlock title = column.GetVisualDescendants().OfType<TextBlock>().Single();
            // A title breaks at a space or behind a hyphen only, into two lines at most.
            string[] lines = [.. title.TextLayout.TextLines.Select(
                line => title.Text!.Substring(line.FirstTextSourceIndex, Math.Min(line.Length, title.Text.Length - line.FirstTextSourceIndex)))];
            lines.Length.Should().BeLessThanOrEqualTo(2, title.Text);

            // Chinese, Japanese and Korean text may break between any two characters; which line takes how many
            // depends on the font the system lends for them.
            if (language is not ("ja" or "ko" or "zh-Hans"))
            {
                lines.SkipLast(1).Should().OnlyContain(
                    line => line.EndsWith(' ') || line.EndsWith('-'), $"no word of \"{title.Text}\" is broken");
            }

            title.TextLayout.TextLines.Should().OnlyContain(line => !line.HasCollapsed, title.Text);
            title.TextLayout.TextLines.Max(line => line.Width).Should().BeLessThanOrEqualTo(title.Bounds.Width + 0.5, title.Text);

            StrokeIcon arrow = column.GetVisualDescendants().OfType<StrokeIcon>().Single(i => i.IsEffectivelyVisible);
            Area(arrow, window).Right.Should().BeLessThanOrEqualTo(Area(column, window).Right + 0.5, title.Text);

            // Japanese titles have no space to wrap at, so its table is wider than the pane and scrolls.
            if (language != "ja")
            {
                Area(column, window).Right.Should().BeLessThanOrEqualTo(Area(rows, window).Right + 0.5, title.Text);
            }
        }
    }

    [AvaloniaFact]
    public async Task A_wide_table_of_many_objects_still_creates_only_the_rows_in_sight()
    {
        var text = new StringBuilder(File.ReadAllText(Path.Join(AppContext.BaseDirectory, "TestData", "sample-device.eds"))
            .Split("[MandatoryObjects]")[0]);
        text.Append("[OptionalObjects]\nSupportedObjects=2000\n");
        for (int i = 0; i < 2000; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{i + 1}=0x{0x2000 + i:X4}\n");
        }

        for (int i = 0; i < 2000; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"\n[{0x2000 + i:X4}]\nParameterName=Object {i}\nObjectType=0x7\nDataType=0x0005\nAccessType=rw\nPDOMapping=0\n");
        }

        string path = Path.Join(_directory, "many.eds");
        File.WriteAllText(path, text.ToString());
        (MainWindow window, DocumentViewModel document) = await OpenAsync("en", 900, 560, path);
        document.IsTableView = true;
        Settle();

        ListBox rows = Named<ListBox>(window, "ObjectRows");
        rows.ItemCount.Should().Be(2000);
        rows.GetVisualDescendants().OfType<ListBoxItem>().Count().Should().BeLessThan(60);
    }

    [AvaloniaFact]
    public async Task The_side_panes_give_room_in_a_small_window_and_take_it_back()
    {
        (MainWindow window, _) = await OpenAsync("en", 900, 560);
        Grid grid = Named<Grid>(window, "DocumentGrid");
        grid.ColumnDefinitions[2].ActualWidth.Should().BeGreaterThanOrEqualTo(300);
        Area(Named<Border>(window, "Inspector"), window).Right.Should().BeLessThanOrEqualTo(
            window.ClientSize.Width,
            $"columns {string.Join(", ", grid.ColumnDefinitions.Select(c => c.ActualWidth))} in {grid.Bounds}");

        window.Width = 1400;
        Settle();

        grid.ColumnDefinitions[0].ActualWidth.Should().Be(320);
        grid.ColumnDefinitions[6].ActualWidth.Should().Be(316);
    }
}

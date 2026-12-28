using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>The zoom scales the whole interface, popups included, and leaves nothing out of reach.</summary>
public sealed class ZoomTests : IDisposable
{
    private readonly string _directory =
        Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public ZoomTests() => Directory.CreateDirectory(_directory);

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

    private static string TestFile(string name) => Path.Join(AppContext.BaseDirectory, "TestData", name);

    private async Task<(MainWindow Window, MainWindowViewModel ViewModel)> ShowAsync(
        int percent, double width = 1240, double height = 800, string? file = "sample-node.dcf")
    {
        ServiceProvider services = App
            .ConfigureServices(Application.Current!, () => null, Path.Join(_directory, "settings.json"))
            .BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");
        viewModel.Settings.ZoomPercent = percent;
        var window = new MainWindow { DataContext = viewModel, Width = width, Height = height };
        window.Show();
        if (file is not null)
        {
            await viewModel.OpenFileAsync(TestFile(file));
        }

        Settle();
        return (window, viewModel);
    }

    private static T Named<T>(Window window, string name)
        where T : Control => window.FindControl<T>(name)!;

    private static double ScaleOf(Visual control, Visual window)
    {
        Matrix matrix = control.TransformToVisual(window)!.Value;
        return matrix.M11;
    }

    [AvaloniaTheory]
    [InlineData(50)]
    [InlineData(100)]
    [InlineData(200)]
    public async Task Every_part_of_the_window_has_the_size_of_the_zoom(int percent)
    {
        (MainWindow window, _) = await ShowAsync(percent);
        double scale = percent / 100.0;

        foreach (string name in new[] { "SearchBox", "ObjectDictionary", "Inspector", "StatusText", "ZoomButton" })
        {
            ScaleOf(Named<Control>(window, name), window).Should().BeApproximately(scale, 0.001, name);
        }
    }

    [AvaloniaFact]
    public async Task The_zoom_changes_the_layout_not_only_the_drawing()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await ShowAsync(100);
        Grid shell = Named<Grid>(window, "Shell");
        double width = shell.Bounds.Width;

        viewModel.Settings.ZoomPercent = 150;
        Settle();

        shell.Bounds.Width.Should().BeApproximately(width / 1.5, 1);
        Point edge = Named<Border>(window, "Inspector").TranslatePoint(
            new Point(Named<Border>(window, "Inspector").Bounds.Width, 0), window)!.Value;
        edge.X.Should().BeLessThanOrEqualTo(window.ClientSize.Width + 0.5, "the panes give room");
        Named<ScrollViewer>(window, "ZoomScroll").HorizontalScrollBarVisibility.Should().Be(ScrollBarVisibility.Disabled);
    }

    [AvaloniaFact]
    public async Task The_smallest_window_does_not_scroll_at_the_actual_size()
    {
        (MainWindow window, _) = await ShowAsync(100, 900, 560);

        ScrollViewer scroll = Named<ScrollViewer>(window, "ZoomScroll");
        scroll.Extent.Should().Be(scroll.Viewport);
    }

    [AvaloniaFact]
    public async Task Where_the_zoom_leaves_too_little_room_the_interface_scrolls_and_the_status_line_stays()
    {
        (MainWindow window, _) = await ShowAsync(200);

        ScrollViewer scroll = Named<ScrollViewer>(window, "ZoomScroll");
        scroll.Extent.Width.Should().BeGreaterThan(scroll.Viewport.Width);
        scroll.Extent.Height.Should().BeGreaterThan(scroll.Viewport.Height);
        Button zoom = Named<Button>(window, "ZoomButton");
        Point corner = zoom.TranslatePoint(new Point(zoom.Bounds.Width, zoom.Bounds.Height), window)!.Value;
        corner.X.Should().BeLessThanOrEqualTo(window.ClientSize.Width);
        corner.Y.Should().BeLessThanOrEqualTo(window.ClientSize.Height);
    }

    [AvaloniaFact]
    public async Task The_status_line_shows_the_zoom_and_a_click_shows_the_actual_size()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await ShowAsync(130);
        Button zoom = Named<Button>(window, "ZoomButton");
        zoom.Content.Should().Be("130%");
        ToolTip.GetTip(zoom).Should().Be("Interface size (click for actual size)");

        Point at = zoom.TranslatePoint(new Point(zoom.Bounds.Width / 2, zoom.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle();

        viewModel.Settings.ZoomPercent.Should().Be(100);
        zoom.Content.Should().Be("100%");
    }

    [AvaloniaFact]
    public async Task The_keys_zoom_in_and_out_and_back_also_while_a_text_box_is_typed_in()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await ShowAsync(100);
        TextBox search = Named<TextBox>(window, "SearchBox");
        search.Focus();
        RawInputModifiers command = MainMenu.PlatformCommandModifier() == KeyModifiers.Meta ? RawInputModifiers.Meta : RawInputModifiers.Control;

        void Press(PhysicalKey key, RawInputModifiers modifiers)
        {
            window.KeyPressQwerty(key, modifiers);
            Settle();
        }

        Press(PhysicalKey.Equal, command);
        viewModel.Settings.ZoomPercent.Should().Be(110);
        Press(PhysicalKey.Equal, command | RawInputModifiers.Shift);
        viewModel.Settings.ZoomPercent.Should().Be(120);
        Press(PhysicalKey.NumPadAdd, command);
        viewModel.Settings.ZoomPercent.Should().Be(130);
        Press(PhysicalKey.Minus, command);
        Press(PhysicalKey.NumPadSubtract, command);
        viewModel.Settings.ZoomPercent.Should().Be(110);
        Press(PhysicalKey.Digit0, command);
        viewModel.Settings.ZoomPercent.Should().Be(100);
        Press(PhysicalKey.Equal, command);
        Press(PhysicalKey.NumPad0, command);
        viewModel.Settings.ZoomPercent.Should().Be(100);

        // "+" and "0" without the command key are text.
        Press(PhysicalKey.Equal, RawInputModifiers.Shift);
        window.KeyTextInput("+0");
        Settle();
        viewModel.Settings.ZoomPercent.Should().Be(100);
        search.Text.Should().Contain("+0");
    }

    private static double PopupScale(Control content)
    {
        content.IsEffectivelyVisible.Should().BeTrue();
        return ScaleOf(content, TopLevel.GetTopLevel(content)!);
    }

    [AvaloniaFact]
    public async Task Drop_downs_flyouts_context_menus_and_tooltips_have_the_size_of_the_zoom()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await ShowAsync(150);
        viewModel.ActiveDocument!.GoTo(0x1017, null).Should().BeTrue();
        Settle();

        ComboBox access = Named<ComboBox>(window, "AccessChoice");
        access.IsDropDownOpen = true;
        Settle();
        PopupScale(access.ContainerFromIndex(0)!).Should().BeApproximately(1.5, 0.001);
        access.IsDropDownOpen = false;

        Button theme = Named<Button>(window, "ThemeButton");
        theme.Flyout!.ShowAt(theme);
        Settle();
        ListBox themes = (ListBox)((StackPanel)((Flyout)theme.Flyout).Content!).Children[1];
        PopupScale(themes).Should().BeApproximately(1.5, 0.001);
        theme.Flyout.Hide();

        Control row = Named<TreeView>(window, "ObjectTree").GetVisualDescendants().OfType<Control>()
            .First(c => c.ContextMenu is not null && c.IsEffectivelyVisible);
        row.ContextMenu!.Open(row);
        Settle();
        PopupScale(row.ContextMenu.GetVisualDescendants().OfType<MenuItem>().First()).Should().BeApproximately(1.5, 0.001);
        row.ContextMenu.Close();

        var tip = new TextBlock { Text = "tip" };
        Button about = Named<Button>(window, "AboutButton");
        ToolTip.SetTip(about, tip);
        ToolTip.SetIsOpen(about, true);
        Settle();
        PopupScale(tip).Should().BeApproximately(1.5, 0.001);
    }

    [AvaloniaFact]
    public async Task The_palette_is_zoomed_and_stays_inside_the_window()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await ShowAsync(200);

        viewModel.OpenPaletteCommand.Execute(null);
        Settle();

        Border card = Named<Border>(window, "PaletteCard");
        ScaleOf(card, window).Should().BeApproximately(2, 0.001);
        Point left = card.TranslatePoint(default, window)!.Value;
        Point right = card.TranslatePoint(new Point(card.Bounds.Width, card.Bounds.Height), window)!.Value;
        left.X.Should().BeGreaterThanOrEqualTo(0);
        right.X.Should().BeLessThanOrEqualTo(window.ClientSize.Width);
        right.Y.Should().BeLessThanOrEqualTo(window.ClientSize.Height);
    }

    [AvaloniaTheory]
    [InlineData("TreeSplitter")]
    [InlineData("InspectorSplitter")]
    public async Task A_dragged_edge_follows_the_pointer_under_a_zoom_and_keeps_its_width(string name)
    {
        (MainWindow window, MainWindowViewModel viewModel) = await ShowAsync(150, 1800, 900);
        Control splitter = Named<Control>(window, name);
        Border pane = Named<Border>(window, name == "TreeSplitter" ? "ObjectDictionary" : "Inspector");
        double before = pane.Bounds.Width;

        // 60 pixels on the screen are 40 units of the layout; the inspector's edge widens it to the left.
        double by = name == "TreeSplitter" ? 60 : -60;
        Point at = splitter.TranslatePoint(new Point(2, 100), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseMove(new Point(at.X + by, at.Y));
        window.MouseUp(new Point(at.X + by, at.Y), MouseButton.Left);
        Settle();

        pane.Bounds.Width.Should().BeApproximately(before + 40, 1);
        double dragged = pane.Bounds.Width;

        viewModel.Settings.ZoomPercent = 100;
        Settle();

        pane.Bounds.Width.Should().BeApproximately(dragged, 1, "widths are units of the layout, not pixels");
    }

    [AvaloniaFact]
    public async Task The_source_still_scrolls_to_the_line_of_the_selected_object_and_creates_only_what_shows()
    {
        var text = new StringBuilder(File.ReadAllText(TestFile("sample-device.eds")).Split("[MandatoryObjects]")[0]);
        text.Append("[OptionalObjects]\nSupportedObjects=500\n");
        for (int i = 0; i < 500; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{i + 1}=0x{0x2000 + i:X4}\n");
        }

        for (int i = 0; i < 500; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"\n[{0x2000 + i:X4}]\nParameterName=Object {i}\nObjectType=0x7\nDataType=0x0005\nAccessType=rw\nPDOMapping=0\n");
        }

        string path = Path.Join(_directory, "many.eds");
        File.WriteAllText(path, text.ToString());
        (MainWindow window, MainWindowViewModel viewModel) = await ShowAsync(150, file: null);
        await viewModel.OpenFileAsync(path);
        DocumentViewModel document = viewModel.ActiveDocument!;
        document.ShowSource = true;
        Settle();

        document.GoTo(0x21F0, null).Should().BeTrue();
        Settle();

        ListBox lines = Named<ListBox>(window, "SourceLines");
        int header = document.Source!.HighlightedLines.First - 1;
        Control row = lines.ContainerFromIndex(header)!;
        Point top = row.TranslatePoint(default, lines)!.Value;
        top.Y.Should().BeInRange(0, lines.Bounds.Height - row.Bounds.Height);
        lines.GetVisualDescendants().OfType<ListBoxItem>().Count().Should().BeLessThan(80);
    }

    [AvaloniaFact]
    public void The_question_before_a_conversion_lists_what_is_lost_and_scrolls()
    {
        var dialog = new ConfirmDialog();
        TextBox details = dialog.FindControl<TextBox>("DetailsText")!;
        details.IsVisible.Should().BeFalse("the other questions have no list");

        dialog.SetDetails("Differences", Enumerable.Range(1, 200).Select(i => $"Changed: [2000sub{i:X}] AccessType (rww → rw)"));
        dialog.Show();
        Settle();

        details.Text.Should().StartWith("Changed: [2000sub1] AccessType").And.EndWith("[2000subC8] AccessType (rww → rw)");
        AutomationProperties.GetName(details).Should().Be("Differences");
        details.IsReadOnly.Should().BeTrue();
        details.Bounds.Height.Should().BeLessThanOrEqualTo(240);
        dialog.Close();
    }

    [AvaloniaFact]
    public void The_question_about_unsaved_changes_has_the_size_of_the_zoom()
    {
        var dialog = new ConfirmDialog { ZoomPercent = 150 };
        dialog.Show();
        Settle();

        dialog.Width.Should().Be(660);
        ScaleOf(dialog.FindControl<TextBlock>("MessageText")!, dialog).Should().BeApproximately(1.5, 0.001);
        dialog.Close();
    }
}

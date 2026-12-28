using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Controls;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Tests;

/// <summary>What ADR 0030 promises for every screen: names for a screen reader, the keyboard, contrast in both themes.</summary>
public sealed class AccessibilityTests
{
    private static readonly bool[] LightAndDark = [false, true];
    private static readonly string[] ButtonStates = ["", "PointerOver", "Pressed"];

    public static TheoryData<string> Scenes => [.. AccessibilityScenes.All];

    private static IEnumerable<ControlAutomationPeer> Peers(AutomationPeer peer)
        => peer.GetChildren().SelectMany(Peers).Prepend(peer).OfType<ControlAutomationPeer>();

    private static ControlAutomationPeer Peer(Control control) => (ControlAutomationPeer)ControlAutomationPeer.CreatePeerForElement(control);

    private static string Describe(StyledElement element)
        => string.Join(" in ", element.GetSelfAndLogicalAncestors().OfType<StyledElement>().Take(4).Select(e => $"{e.GetType().Name}#{e.Name}.{string.Join('.', e.Classes)}"));

    // A view model without a ToString of its own would be read out as its type.
    private static bool IsSpeakable(string? text)
        => !string.IsNullOrWhiteSpace(text) && !text.Contains("EdsDcfStudio.Presentation.", StringComparison.Ordinal) && !text.StartsWith("Avalonia.", StringComparison.Ordinal);

    [AvaloniaTheory]
    [MemberData(nameof(Scenes))]
    public async Task Everything_that_can_be_used_has_a_name(string scene)
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync(scene);

        ControlAutomationPeer[] peers = [.. Peers(Peer(scenes.Root)).Where(p => p.IsControlElement() && p.Owner is not (Window or FlyoutPresenter or ScrollViewer))
            .Where(p => p.IsKeyboardFocusable() || p.Owner is ListBoxItem or TreeViewItem or Button or ItemsControl { Focusable: true })];

        peers.Should().NotBeEmpty();
        peers.Where(p => !IsSpeakable(p.GetName())).Select(p => $"'{p.GetName()}' {Describe(p.Owner)}").Distinct().Should().BeEmpty();
        peers.Where(p => p.Owner is ComboBox { SelectedItem: not null } && !IsSpeakable((p as IValueProvider)?.Value))
            .Select(p => Describe(p.Owner)).Should().BeEmpty();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Scenes))]
    public async Task The_tab_key_reaches_every_control(string scene)
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync(scene);
        TopLevel top = TopLevel.GetTopLevel(scenes.Root)!;
        var reached = new HashSet<IInputElement>();

        // It does not end in a text box: while one has the focus, Undo and Redo are offered for its text.
        for (int again = 0; again < 20 || top.FocusManager!.GetFocusedElement() is TextBox;)
        {
            top.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            AccessibilityScenes.Pump();

            // One time round is not enough: leaving an editor closes it, and the way round starts anew.
            again = top.FocusManager!.GetFocusedElement() is { } focused && reached.Add(focused) ? 0 : again + 1;
        }

        if (scene is "palette" or "functions")
        {
            reached.Should().OnlyContain(e => scenes.Window.FindControl<Control>("PaletteOverlay")!.IsVisualAncestorOf((Visual)e));
            return;
        }

        // An open list keeps the keyboard until something is chosen.
        if (scene == "choice")
        {
            reached.Should().AllBeOfType<ComboBoxItem>();
            return;
        }

        // Rows are reached with the arrow keys, and what is in a row has a key of its own.
        scenes.Root.GetVisualDescendants().OfType<Control>()
            .Where(c => c.Focusable && c.IsTabStop && c.IsEffectivelyVisible && c.IsEffectivelyEnabled && !reached.Contains(c))
            .Where(c => c is not (ListBoxItem or TreeViewItem or ScrollViewer or SelectableTextBlock or ListBox or TreeView) && c.FindAncestorOfType<ListBoxItem>() is null)
            .Select(Describe).Distinct().Should().BeEmpty();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Scenes))]
    public async Task Texts_and_icons_have_enough_contrast(string scene)
    {
        foreach (bool dark in LightAndDark)
        {
            using var scenes = new AccessibilityScenes();
            await scenes.ShowAsync(scene, dark);
            Color window = ((ISolidColorBrush)scenes.Window.Background!).Color;

            scenes.Root.GetSelfAndVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.IsEffectivelyEnabled)
                .Select(c => Weak(c, window)).Where(w => w is not null).Distinct().Should().BeEmpty($"this is the {(dark ? "dark" : "light")} theme");
        }
    }

    // What WCAG 2.1 AA asks for: 4.5 for a text, 3 for an icon.
    private static string? Weak(Control control, Color window)
    {
        (IBrush? brush, string? text, double least) = control switch
        {
            TextBlock block => (block.Foreground, block.Text ?? block.Inlines?.Text, 4.5),
            TextPresenter presenter => (presenter.Foreground, presenter.Text, 4.5),
            StrokeIcon => (TextElement.GetForeground(control), "icon", 3.0),
            _ => (null, null, 0),
        };
        if (string.IsNullOrWhiteSpace(text) || Solid(brush) is not { } colour)
        {
            return null;
        }

        Color below = window;
        double opacity = 1;
        foreach (Visual visual in control.GetSelfAndVisualAncestors().Reverse())
        {
            opacity *= visual.Opacity;
            IBrush? background = visual switch
            {
                Border border => border.Background,
                Panel panel => panel.Background,
                ContentPresenter presenter => presenter.Background,
                _ => null,
            };
            below = Solid(background) is { } layer ? Over(layer, below, 1) : below;
        }

        if (opacity <= 0)
        {
            return null;
        }

        double ratio = Ratio(Over(colour, below, opacity), below);
        return ratio >= least ? null : string.Create(CultureInfo.InvariantCulture, $"{ratio:0.00}: {colour} on {below}, '{text}' {Describe(control)}");
    }

    private static Color? Solid(IBrush? brush)
        => brush is ISolidColorBrush solid ? new Color((byte)(solid.Color.A * solid.Opacity), solid.Color.R, solid.Color.G, solid.Color.B) : null;

    private static Color Over(Color top, Color below, double opacity)
    {
        double alpha = top.A / 255.0 * opacity;
        return Color.FromRgb(Mix(top.R, below.R), Mix(top.G, below.G), Mix(top.B, below.B));

        byte Mix(byte a, byte b) => (byte)Math.Round((a * alpha) + (b * (1 - alpha)));
    }

    private static double Ratio(Color a, Color b)
    {
        double first = Luminance(a), second = Luminance(b);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    private static double Luminance(Color colour)
    {
        return (0.2126 * Linear(colour.R)) + (0.7152 * Linear(colour.G)) + (0.0722 * Linear(colour.B));

        static double Linear(byte value)
        {
            double part = value / 255.0;
            return part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
        }
    }

    // The states no scene shows: a pointer over a button, a button held down.
    [AvaloniaTheory]
    [InlineData("AccentButton")]
    [InlineData("ToggleButton")]
    public async Task Buttons_in_the_accent_stay_readable_under_the_pointer(string kind)
    {
        foreach (bool dark in LightAndDark)
        {
            using var scenes = new AccessibilityScenes();
            await scenes.ShowAsync("welcome", dark);
            string on = kind == "ToggleButton" ? "Checked" : "";
            foreach (string state in ButtonStates)
            {
                Color foreground = Resource($"{kind}Foreground{on}{state}"), background = Resource($"{kind}Background{on}{state}");
                Ratio(foreground, background).Should().BeGreaterThanOrEqualTo(4.5, $"of {kind} {state}, dark: {dark}");
            }

            Color Resource(string key)
            {
                scenes.Window.TryFindResource(key, scenes.Window.ActualThemeVariant, out object? value).Should().BeTrue(key);
                return ((ISolidColorBrush)value!).Color;
            }
        }
    }

    [AvaloniaFact]
    public async Task A_selected_row_is_marked_by_more_than_its_colour()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("table");

        scenes.Window.FindControl<ListBox>("ObjectRows")!.GetVisualDescendants().OfType<ListBoxItem>()
            .Select(i => (i.IsSelected, Marked: i.GetVisualDescendants().OfType<ContentPresenter>().First().BoxShadow.Count > 0))
            .Should().OnlyContain(i => i.IsSelected == i.Marked).And.Contain(i => i.IsSelected);
    }

    [AvaloniaFact]
    public async Task A_click_in_the_tree_puts_the_focus_on_the_named_item()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("overview");
        TreeViewItem item = scenes.Window.FindControl<TreeView>("ObjectTree")!.GetVisualDescendants().OfType<TreeViewItem>().ElementAt(1);
        Point at = item.TranslatePoint(new Point(80, 8), scenes.Window)!.Value;

        scenes.Window.MouseDown(at, MouseButton.Left);
        scenes.Window.MouseUp(at, MouseButton.Left);
        AccessibilityScenes.Pump();

        scenes.Window.FocusManager!.GetFocusedElement().Should().Be(item);
        Peer(item).GetName().Should().Be(((ObjectTreeNodeViewModel)item.DataContext!).AccessibleName);
    }

    [AvaloniaFact]
    public async Task Enter_adds_the_missing_object_and_the_keyboard_stays_in_the_list()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("profile");
        DocumentViewModel document = scenes.ViewModel.ActiveDocument!;
        ListBoxItem row = scenes.Window.GetVisualDescendants().OfType<ListBoxItem>()
            .Single(i => i.DataContext is ProfileObjectViewModel { IndexText: "0x6041" });
        row.Focus();

        scenes.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        AccessibilityScenes.Pump();

        document.IsModified.Should().BeTrue();
        document.SelectedEntry!.FullAddress.Should().StartWith("0x6041");
        scenes.Window.FocusManager!.GetFocusedElement().Should().BeOfType<ListBoxItem>()
            .Which.FindAncestorOfType<ProfileView>().Should().NotBeNull();
    }

    [AvaloniaFact]
    public async Task Enter_on_a_heading_shows_its_optional_objects()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("profile");
        ListBox list = scenes.Window.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "ProfileList");
        int before = list.ItemCount;
        ListBoxItem heading = list.GetVisualDescendants().OfType<ListBoxItem>()
            .First(i => i.DataContext is ProfileGroupViewModel { CanExpand: true });
        heading.Focus();

        scenes.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        AccessibilityScenes.Pump();

        list.ItemCount.Should().NotBe(before);
        scenes.Window.FocusManager!.GetFocusedElement().Should().BeOfType<ListBoxItem>()
            .Which.DataContext.Should().BeAssignableTo<ProfileRowViewModel>();
    }

    [AvaloniaFact]
    public async Task What_changes_on_its_own_is_announced()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("palette");

        TextBlock highlighted = scenes.Window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PaletteAnnouncement");
        AutomationProperties.GetLiveSetting(highlighted).Should().Be(AutomationLiveSetting.Assertive);
        highlighted.Text.Should().Be(scenes.ViewModel.Palette.Announcement).And.NotBeNullOrEmpty();
        AutomationProperties.GetLiveSetting(scenes.Window.FindControl<TextBlock>("StatusText")!).Should().Be(AutomationLiveSetting.Polite);
    }

    [AvaloniaFact]
    public async Task A_refused_value_is_read_with_its_box()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("edit");
        FieldView field = scenes.Window.GetVisualDescendants().OfType<FieldView>().Single(f => f.Name == "DefaultValueField");
        TextBox box = field.GetVisualDescendants().OfType<TextBox>().Single();
        string error = scenes.ViewModel.ActiveDocument!.SelectedEntry!.DefaultValueField.ErrorText!;

        error.Should().NotBeNullOrEmpty();
        Peer(box).GetName().Should().Be(field.Label).And.NotBeNullOrEmpty();
        Peer(box).GetHelpText().Should().Be(error);
        AutomationProperties.GetLiveSetting(field.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == error))
            .Should().Be(AutomationLiveSetting.Assertive);
    }

    [AvaloniaFact]
    public async Task The_rail_says_which_view_is_shown()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("folder");

        RadioButton documents = scenes.Window.FindControl<RadioButton>("RailDocumentsButton")!, folder = scenes.Window.FindControl<RadioButton>("RailFolderButton")!;
        (documents.IsChecked, folder.IsChecked).Should().Be((false, true));

        documents.Command!.Execute(documents.CommandParameter);
        AccessibilityScenes.Pump();
        (documents.IsChecked, folder.IsChecked).Should().Be((true, false));
    }

    [AvaloniaFact]
    public async Task A_column_header_and_the_rows_say_the_whole_text_of_their_view_model()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("table");
        DocumentViewModel document = scenes.ViewModel.ActiveDocument!;
        Button name = scenes.Window.GetVisualDescendants().OfType<Button>().Single(b => ReferenceEquals(b.Content, document.Columns[2]));

        document.Columns[2].SortCommand.Execute(null);
        AccessibilityScenes.Pump();
        string ascending = Peer(name).GetName();
        document.Columns[2].SortCommand.Execute(null);
        AccessibilityScenes.Pump();

        ascending.Should().StartWith("Name, ");
        Peer(name).GetName().Should().StartWith("Name, ").And.NotBe(ascending);
        scenes.Window.FindControl<ListBox>("ObjectRows")!.GetVisualDescendants().OfType<ListBoxItem>()
            .Should().NotBeEmpty().And.OnlyContain(i => Peer(i).GetName() == i.DataContext!.ToString());
    }
}

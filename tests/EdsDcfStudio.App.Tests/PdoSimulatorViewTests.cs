using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Tests;

public sealed class PdoSimulatorViewTests : IDisposable
{
    private readonly AccessibilityScenes _scenes = new();

    public void Dispose() => _scenes.Dispose();

    private T Named<T>(string name)
        where T : Control
        => _scenes.Window.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private Button SimulateButton(string pdo)
        => _scenes.Window.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("simulate") && b.DataContext is PdoViewModel p && p.Title == pdo);

    [AvaloniaFact]
    public async Task The_button_of_a_PDO_opens_it_ready_for_a_frame_and_has_the_focus_again_afterwards()
    {
        await _scenes.ShowAsync("pdo");

        SimulateButton("RPDO 1").Focus();
        _scenes.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        AccessibilityScenes.Pump();

        TextBox frame = Named<TextBox>("FrameBox");
        frame.IsFocused.Should().BeTrue();
        Named<ScrollViewer>("PdoScroll").IsEffectivelyVisible.Should().BeFalse();

        // What is typed takes the place of the zeros.
        _scenes.Window.KeyTextInput("0F 00 FE FF FF FF");
        AccessibilityScenes.Pump();
        TextBox[] values = [.. Named<ItemsControl>("ValueRows").GetVisualDescendants().OfType<TextBox>().Where(t => t.IsEffectivelyVisible)];
        values.Select(v => v.Text).Should().Equal("15", "-2");

        values[0].Focus();
        values[0].SelectAll();
        _scenes.Window.KeyTextInput("6");
        AccessibilityScenes.Pump();
        frame.Text.Should().Be("06 00 FE FF FF FF");

        Named<Button>("BackButton").Focus();
        _scenes.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        AccessibilityScenes.Pump();

        Named<ScrollViewer>("PdoScroll").IsEffectivelyVisible.Should().BeTrue();
        SimulateButton("RPDO 1").IsFocused.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task The_focus_stays_where_it_is_when_the_simulator_did_not_have_it_or_its_PDO_is_gone()
    {
        await _scenes.ShowAsync("pdo");
        PdoMapViewModel map = _scenes.ViewModel.ActiveDocument!.Pdos!;

        // Closed from elsewhere.
        SimulateButton("RPDO 1").Command!.Execute(null);
        AccessibilityScenes.Pump();
        _scenes.Window.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && !t.GetVisualAncestors().OfType<PdoSimulatorView>().Any()).Focus().Should().BeTrue();
        map.Simulator!.CloseCommand.Execute(null);
        AccessibilityScenes.Pump();
        SimulateButton("RPDO 1").IsFocused.Should().BeFalse();

        // No PDO is left to go back to.
        SimulateButton("RPDO 1").Command!.Execute(null);
        AccessibilityScenes.Pump();
        Named<TextBox>("FrameBox").IsFocused.Should().BeTrue();
        map.Simulator!.SelectedPdo = null;
        map.Simulator.CloseCommand.Execute(null);
        AccessibilityScenes.Pump();
        _scenes.Window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("simulate")).Should().NotBeEmpty().And.OnlyContain(b => !b.IsFocused);
    }

    [AvaloniaFact]
    public async Task A_PDO_without_a_frame_keeps_the_button_but_it_cannot_be_used()
    {
        await _scenes.ShowAsync("pdo");

        Button button = SimulateButton("RPDO 2");

        button.IsVisible.Should().BeTrue();
        button.IsEffectivelyEnabled.Should().BeFalse();
        ToolTip.GetTip(button).Should().Be("The mapping is switched off: sub-index 0 is 0.");
        ToolTip.GetShowOnDisabled(button).Should().BeTrue();
        SimulateButton("RPDO 1").IsEffectivelyEnabled.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Another_tab_shows_its_own_simulator()
    {
        await _scenes.ShowAsync("simulator");
        MainWindowViewModel main = _scenes.ViewModel;
        DocumentViewModel first = main.ActiveDocument!;
        first.Pdos!.Simulator!.FrameText = "01";
        DocumentViewModel second = main.Documents.First(d => d != first);
        main.ActiveDocument = second;
        second.SimulatePdo();
        second.Pdos!.Simulator!.FrameText = "02";
        AccessibilityScenes.Pump();
        Named<TextBox>("FrameBox").Text.Should().Be("02");

        Named<TextBox>("FrameBox").Focus();
        main.ActiveDocument = first;
        AccessibilityScenes.Pump();

        Named<TextBox>("FrameBox").Text.Should().Be("01");
        Named<ScrollViewer>("PdoScroll").IsEffectivelyVisible.Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData("de", 900)]
    [InlineData("fr", 900)]
    [InlineData("ja", 900)]
    [InlineData("de", 1240)]
    public async Task Nothing_is_cut_off_in_a_narrow_pane(string language, int width)
    {
        await _scenes.ShowAsync("simulator");
        _scenes.ViewModel.Settings.SelectedLanguage = _scenes.ViewModel.Settings.Languages.Single(l => l.Tag == language);
        _scenes.Window.Width = width;
        foreach (bool table in new[] { false, true })
        {
            _scenes.ViewModel.ActiveDocument!.IsTableView = table;
            AccessibilityScenes.Pump();

            ScrollViewer scroll = Named<ScrollViewer>("SimulatorScroll");
            scroll.Bounds.Width.Should().BeGreaterThan(200);
            foreach (Control control in scroll.GetVisualDescendants().OfType<Control>().Where(c => c is Button or TextBox or ComboBox or TextBlock && c.IsEffectivelyVisible && c.TemplatedParent is null))
            {
                double right = control.TranslatePoint(new Point(control.Bounds.Width, 0), scroll)!.Value.X;
                right.Should().BeLessThanOrEqualTo(scroll.Bounds.Width, $"{control.GetType().Name} {control.Name} is inside the pane ({language}, {width}, table: {table})");
            }
        }
    }

    [AvaloniaFact]
    public async Task A_scaled_value_has_a_box_of_its_own()
    {
        await _scenes.ShowAsync("scaling");
        TextBox[] shown = [.. Named<ItemsControl>("ValueRows").GetVisualDescendants().OfType<TextBox>().Where(t => t.IsEffectivelyVisible)];
        shown.Select(t => t.Text).Should().Equal("250", "25.04", "610", "21", "2500", "1");

        shown[3].Focus();
        shown[3].SelectAll();
        _scenes.Window.KeyTextInput("0");
        AccessibilityScenes.Pump();

        shown[2].Text.Should().Be("400");
        Named<TextBox>("FrameBox").Text.Should().Be("FA 00 90 01 C4 09 01 00");
    }
}

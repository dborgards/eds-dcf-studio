using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Tests;

/// <summary>The SRDO view in the window.</summary>
public sealed class SrdoMapViewTests
{
    private static Button[] Blocks(AccessibilityScenes scenes)
        => [.. scenes.Window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("block") && b.IsEffectivelyVisible)];

    [AvaloniaFact]
    public async Task The_inverted_data_stand_below_the_plain_data_in_the_same_place()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("srdo");

        scenes.Window.FindControl<Border>("SrdoPane")!.IsEffectivelyVisible.Should().BeTrue();
        scenes.Window.FindControl<ToggleButton>("SrdosButton")!.IsChecked.Should().BeTrue();
        Button plain = Blocks(scenes).Single(b => AutomationProperties.GetName(b) == "0x6120:00");
        Button inverted = Blocks(scenes).Single(b => AutomationProperties.GetName(b) == "0x6121:00");
        double Left(Button b) => b.TranslatePoint(default, scenes.Window)!.Value.X;
        double Top(Button b) => b.TranslatePoint(default, scenes.Window)!.Value.Y;
        Left(inverted).Should().Be(Left(plain));
        inverted.Bounds.Width.Should().Be(plain.Bounds.Width).And.BeGreaterThan(0);
        Top(inverted).Should().BeGreaterThan(Top(plain));

        inverted.Command!.Execute(null);
        AccessibilityScenes.Pump();

        scenes.ViewModel.ActiveDocument!.SelectedEntry!.FullAddress.Should().Be("0x1381:02");
        inverted.Classes.Should().Contain("selected");
        plain.Classes.Should().Contain("counterpart");
    }

    [AvaloniaFact]
    public async Task The_view_says_that_it_is_no_safety_assessment_and_leads_to_the_comparison()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("srdo");
        SrdoMapView view = scenes.Window.GetVisualDescendants().OfType<SrdoMapView>().Single();
        view.FindControl<Grid>("SrdoScope")!.GetVisualDescendants().OfType<TextBlock>().Single().Text.Should().Contain("not an assessment of functional safety");
        view.FindControl<Button>("ExportSafetyButton")!.IsEffectivelyEnabled.Should().BeTrue();

        view.FindControl<Button>("CompareSafetyButton")!.Command!.Execute(null);
        AccessibilityScenes.Pump();
        await scenes.ViewModel.Compare.Running;
        AccessibilityScenes.Pump();

        scenes.ViewModel.IsShowingCompare.Should().BeTrue();
        CompareView compare = scenes.Window.GetVisualDescendants().OfType<CompareView>().Single();
        ToggleButton toggle = compare.FindControl<ToggleButton>("SafetyToggle")!;
        toggle.IsChecked.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task A_device_without_SRDOs_has_no_button_for_them()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("pdo");

        scenes.Window.FindControl<ToggleButton>("SrdosButton")!.IsVisible.Should().BeFalse();
    }
}

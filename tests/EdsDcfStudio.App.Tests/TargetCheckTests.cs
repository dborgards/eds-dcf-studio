using Avalonia.Controls;
using Avalonia.Headless.XUnit;

namespace EdsDcfStudio.App.Tests;

public sealed class TargetCheckTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_overview_distinguishes_the_parser_from_the_vendor_tool(bool dark)
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("overview", dark);
        var card = scenes.Window.FindControl<Expander>("TargetCheck")!;
        card.IsVisible.Should().BeTrue();
        card.IsExpanded = true;
        AccessibilityScenes.Pump();
        var picker = scenes.Window.FindControl<ComboBox>("ImportTargetPicker")!;
        var document = scenes.ViewModel.ActiveDocument!;
        var advice = scenes.Window.FindControl<SelectableTextBlock>("TargetAdvice")!;
        picker.SelectedItem = document.ImportTargets.Single(t => t.Key == "opensyde");
        AccessibilityScenes.Pump();
        advice.Text.Should().Contain("test files");
        picker.SelectedItem = document.ImportTargets.Single(t => t.Key == "stw-opensyde");
        AccessibilityScenes.Pump();
        advice.Text.Should().Contain("STW-001").And.Contain("Untested");
        document.HasUnsavedChanges.Should().BeFalse();
    }
}

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Views;

namespace EdsDcfStudio.App.Tests;

/// <summary>The list of the places that use an object, and the warnings of a move, in the window.</summary>
public sealed class ReferencesViewTests
{
    private static Button[] Buttons(Control list)
        => [.. list.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible)];

    [AvaloniaFact]
    public async Task The_details_list_where_an_object_is_used_and_a_click_goes_there()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("references");
        scenes.Window.FindControl<StackPanel>("WhereUsed")!.IsVisible.Should().BeTrue();
        ItemsControl list = scenes.Window.FindControl<ItemsControl>("ReferenceList")!;

        // The dynamic channel and the module are places no object holds: they lead to the source text.
        list.GetVisualDescendants().OfType<ObjectReferenceView>().Should().HaveCount(10);
        Buttons(list).Should().HaveCount(10);
        AutomationProperties.GetName(Buttons(list)[0]).Should().Be("0x1381:01, Plain data, SRDO 1 · DefaultValue, → 0x2000:01");

        Buttons(list)[0].Command!.Execute(Buttons(list)[0].CommandParameter);
        AccessibilityScenes.Pump();

        scenes.ViewModel.ActiveDocument!.SelectedEntry!.FullAddress.Should().Be("0x1381:01");
        scenes.Window.FindControl<TextBlock>("NoReferences")!.IsVisible.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task A_place_no_object_holds_shows_its_line_in_the_source_text()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("references");
        Button module = Buttons(scenes.Window.FindControl<ItemsControl>("ReferenceList")!)[^1];

        module.Command!.Execute(module.CommandParameter);
        AccessibilityScenes.Pump();

        scenes.ViewModel.ActiveDocument!.ShowSource.Should().BeTrue();
        scenes.ViewModel.ActiveDocument.Source!.SelectedLine!.Text.Should().Be("1=0x2000");
    }

    [AvaloniaFact]
    public async Task A_move_warns_in_its_form_and_in_a_card_that_can_be_closed()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("references");
        scenes.Window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "FormWarningText")
            .Text.Should().Contain("0x1FD0:01");
        Border card = scenes.Window.FindControl<Border>("LeftBehindCard")!;
        card.IsVisible.Should().BeTrue();
        Buttons(scenes.Window.FindControl<ItemsControl>("LeftBehindList")!).Should().ContainSingle();

        scenes.Window.FindControl<Button>("CloseLeftBehindButton")!.Command!.Execute(null);
        AccessibilityScenes.Pump();

        card.IsVisible.Should().BeFalse();
    }
}

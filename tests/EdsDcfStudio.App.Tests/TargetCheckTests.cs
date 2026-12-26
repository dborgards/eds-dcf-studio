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

    [AvaloniaFact]
    public async Task Current_warnings_navigate_and_follow_language_and_target_changes()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("overview");
        await scenes.ViewModel.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", "safety-encoder.eds"));
        AccessibilityScenes.Pump();
        var doc = scenes.ViewModel.ActiveDocument!;
        doc.SelectedImportTarget = doc.ImportTargets.Single(t => t.Key == "lely");
        doc.ShowTargetCheck = true;
        AccessibilityScenes.Pump();
        doc.TargetFindingHeader.Should().Contain("TC105");
        doc.CanStepTargetFindings.Should().BeTrue();
        string first = doc.TargetFindingAddress;
        doc.NextTargetFindingCommand.Execute(null);
        doc.TargetFindingAddress.Should().NotBe(first);
        string second = doc.TargetFindingAddress;
        scenes.ViewModel.Settings.SelectedLanguage = scenes.ViewModel.Settings.Languages.Single(l => l.Tag == "de");
        AccessibilityScenes.Pump();
        doc.TargetFindingAddress.Should().Be(second);
        doc.TargetFindingText.Should().Contain("Zielversion");
        var link = scenes.Window.FindControl<Button>("TargetLocation")!;
        link.Content.Should().Be(second);
        link.Command!.Execute(null);
        doc.SelectedEntry!.FullAddress.Should().Be(second);
        doc.PreviousTargetFindingCommand.Execute(null);
        doc.TargetFindingAddress.Should().Be(first);
        doc.SelectedImportTarget = doc.ImportTargets.Single(t => t.Key == "cankit");
        doc.TargetFindingAddress.Should().BeEmpty();
        doc.CanStepTargetFindings.Should().BeFalse();
        doc.HasUnsavedChanges.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Editing_and_undo_recompute_the_mapping_diagnostic()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("overview");
        await scenes.ViewModel.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", "safety-encoder.eds"));
        var doc = scenes.ViewModel.ActiveDocument!;
        doc.SelectedImportTarget = doc.ImportTargets.Single(t => t.Key == "cankit");
        doc.ShowTargetCheck = true;
        doc.TargetFindingHeader.Should().BeEmpty();

        doc.GoTo(0x1381, 2);
        var field = doc.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = "0x61210008";
        field.Commit().Should().BeTrue();
        doc.TargetFindingHeader.Should().Contain("TC002");
        doc.TargetFindingAddress.Should().Be("0x1381:02");
        doc.Undo();
        doc.TargetFindingHeader.Should().BeEmpty();
        doc.TargetFindingAddress.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task Changing_the_width_keeps_the_second_warning_selected()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("overview");
        await scenes.ViewModel.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", "safety-encoder.eds"));
        var doc = scenes.ViewModel.ActiveDocument!;
        doc.SelectedImportTarget = doc.ImportTargets.Single(t => t.Key == "cankit");
        doc.ShowTargetCheck = true;

        void ChangeMapping(byte subIndex, string value)
        {
            doc.GoTo(0x1381, subIndex);
            var field = doc.SelectedEntry!.DefaultValueField;
            field.BeginEdit();
            field.EditText = value;
            field.Commit().Should().BeTrue();
        }

        ChangeMapping(2, "0x61210008");
        ChangeMapping(4, "0x61310010");
        doc.NextTargetFindingCommand.Execute(null);
        doc.TargetFindingAddress.Should().Be("0x1381:04");
        doc.TargetFindingText.Should().Contain("8 / 16 bit");

        ChangeMapping(4, "0x61310020");
        doc.TargetFindingAddress.Should().Be("0x1381:04");
        doc.TargetFindingText.Should().Contain("8 / 32 bit");
        doc.Undo();
        doc.TargetFindingAddress.Should().Be("0x1381:04");
        doc.TargetFindingText.Should().Contain("8 / 16 bit");
    }
}

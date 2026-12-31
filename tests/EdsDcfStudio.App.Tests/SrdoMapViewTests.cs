using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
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

    private static Button Entry(AccessibilityScenes scenes, string address)
        => scenes.Window.GetVisualDescendants().OfType<Button>()
            .First(b => b.Classes.Contains("entry") && b.DataContext is SrdoEntryViewModel entry && entry.Address == address);

    private static IEnumerable<string> Mapped(AccessibilityScenes scenes, int number)
        => scenes.ViewModel.ActiveDocument!.Srdos!.Srdos[number - 1].Pairs.SelectMany(p => p.Entries).Select(e => e.Address);

    [AvaloniaFact]
    public async Task Del_removes_the_pair_and_leaves_the_focus_on_the_next_one()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("srdo");
        Entry(scenes, "0x6121:00").Focus();

        scenes.Window.KeyPress(Key.Delete, RawInputModifiers.Shift, PhysicalKey.Delete, null);
        AccessibilityScenes.Pump();
        Mapped(scenes, 1).Should().HaveCount(4, "Shift+Del is another key");
        scenes.Window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        AccessibilityScenes.Pump();

        Mapped(scenes, 1).Should().Equal("0x6130:00", "0x6131:00");
        ((scenes.Window.FocusManager!.GetFocusedElement() as Button)?.DataContext as SrdoEntryViewModel)?.Address.Should().Be("0x6131:00");
        Entry(scenes, "0x6130:00").ContextMenu!.Items.OfType<MenuItem>().Select(i => i.Header).Should().Equal(
            "Move the pair towards the start", "Move the pair towards the end", "Remove the pair from the SRDO");

        scenes.Window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
        AccessibilityScenes.Pump();
        Mapped(scenes, 1).Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task A_node_id_is_chosen_for_a_preview_where_the_file_has_none()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("srdo");
        scenes.Window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "NodeIdPreview").IsVisible.Should().BeFalse("the DCF has a node-ID");

        string path = Path.Join(Directory.CreateTempSubdirectory("srdo-").FullName, "encoder.eds");
        string text = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "TestData", "safety-encoder.eds"), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(
            path,
            text.Replace("0x00000101", "0xFF+2*$NODEID", StringComparison.Ordinal).Replace("0x00000102", "0x100+2*$NODEID", StringComparison.Ordinal),
            TestContext.Current.CancellationToken);
        await scenes.ViewModel.OpenFileAsync(path);
        scenes.ViewModel.ActiveDocument!.ShowSrdos = true;
        AccessibilityScenes.Pump();
        ComboBox box = scenes.Window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "PreviewNodeIdBox");
        box.IsEffectivelyVisible.Should().BeTrue();
        box.SelectedItem.Should().Be("–");

        box.SelectedItem = "28";
        AccessibilityScenes.Pump();
        scenes.Window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("previewtext") && t.IsEffectivelyVisible)
            .Should().ContainSingle().Which.Text.Should().StartWith("Preview: the parameters give 0x");
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }

    [AvaloniaFact]
    public async Task An_object_dropped_on_an_SRDO_is_mapped_with_its_counterpart()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("srdo");
        DocumentViewModel document = scenes.ViewModel.ActiveDocument!;
        document.GoTo(0x6126, 1);
        AccessibilityScenes.Pump();
        using DataTransfer data = ObjectDrag.Data(document.SelectedEntry!);

        Point third = Header(3);
        scenes.Window.DragDrop(third, RawDragEventType.DragEnter, data, DragDropEffects.Link);
        scenes.Window.DragDrop(third, RawDragEventType.DragOver, data, DragDropEffects.Link);
        document.Srdos!.Srdos.Should().NotContain(s => s.IsDropTarget, "SRDO 3 is received");
        Point first = Header(1);
        scenes.Window.DragDrop(first, RawDragEventType.DragEnter, data, DragDropEffects.Link);
        scenes.Window.DragDrop(first, RawDragEventType.DragOver, data, DragDropEffects.Link);
        document.Srdos.Srdos[0].IsDropTarget.Should().BeTrue();
        scenes.Window.DragDrop(first, RawDragEventType.DragLeave, data, DragDropEffects.Link);
        document.Srdos.Srdos[0].IsDropTarget.Should().BeFalse();

        scenes.Window.DragDrop(first, RawDragEventType.DragEnter, data, DragDropEffects.Link);
        scenes.Window.DragDrop(first, RawDragEventType.Drop, data, DragDropEffects.Link);
        AccessibilityScenes.Pump();

        Mapped(scenes, 1).Should().EndWith(["0x6126:01", "0x6127:01"]);

        Point Header(int number)
        {
            TextBlock title = scenes.Window.GetVisualDescendants().OfType<TextBlock>()
                .Single(t => t.Text == $"SRDO {number}" && t.DataContext is SrdoViewModel);
            title.BringIntoView();
            AccessibilityScenes.Pump();
            return title.TranslatePoint(new Point(5, 5), scenes.Window)!.Value;
        }
    }

    [AvaloniaFact]
    public async Task Files_dragged_over_the_view_are_left_to_the_window()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("srdo");
        SrdoMapView view = scenes.Window.GetVisualDescendants().OfType<SrdoMapView>().Single();
        Point middle = view.TranslatePoint(new Point(view.Bounds.Width / 2, view.Bounds.Height / 2), scenes.Window)!.Value;
        using var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText("text"));

        scenes.Window.DragDrop(middle, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        scenes.Window.DragDrop(middle, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        scenes.Window.DragDrop(middle, RawDragEventType.Drop, data, DragDropEffects.Copy);

        scenes.ViewModel.ActiveDocument!.IsModified.Should().BeFalse();

        // An object dropped beside the cards goes nowhere, and Del means something for an entry only.
        scenes.ViewModel.ActiveDocument.GoTo(0x6126, 1);
        AccessibilityScenes.Pump();
        using DataTransfer entry = ObjectDrag.Data(scenes.ViewModel.ActiveDocument.SelectedEntry!);
        Point scope = view.FindControl<Grid>("SrdoScope")!.GetVisualDescendants().OfType<TextBlock>().Single().TranslatePoint(new Point(5, 5), scenes.Window)!.Value;
        scenes.Window.DragDrop(scope, RawDragEventType.DragEnter, entry, DragDropEffects.Link);
        scenes.Window.DragDrop(scope, RawDragEventType.DragOver, entry, DragDropEffects.Link);
        scenes.Window.DragDrop(scope, RawDragEventType.Drop, entry, DragDropEffects.Link);
        view.FindControl<Button>("CompareSafetyButton")!.Focus();
        scenes.Window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        Entry(scenes, "0x6120:00").Focus();
        scenes.Window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, null);
        scenes.ViewModel.ActiveDocument.IsModified.Should().BeFalse();

        // Nor can a pair go from a mapping with half of one.
        scenes.ViewModel.ActiveDocument.GoTo(0x1381, 0);
        ObjectFieldViewModel count = scenes.ViewModel.ActiveDocument.SelectedEntry!.DefaultValueField;
        count.BeginEdit();
        count.EditText = "3";
        count.Commit();
        AccessibilityScenes.Pump();
        Entry(scenes, "0x6120:00").Focus();
        scenes.Window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        AccessibilityScenes.Pump();

        Mapped(scenes, 1).Should().HaveCount(3);
    }

    [AvaloniaFact]
    public async Task An_object_can_be_dragged_while_a_view_that_takes_it_is_shown()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("srdo");
        DocumentViewModel document = scenes.ViewModel.ActiveDocument!;
        document.GoTo(0x6126, 1);
        ObjectEntryViewModel speed = document.SelectedEntry!;
        document.GoTo(0x1000, null);
        AccessibilityScenes.Pump();

        ObjectDrag.IsTaken(document, speed).Should().BeTrue();
        ObjectDrag.IsTaken(document, document.SelectedEntry!).Should().BeFalse();

        // Nothing takes the device type: moving the pointer with the button down starts no drag.
        TextBlock row = scenes.Window.FindControl<TreeView>("ObjectTree")!.GetVisualDescendants().OfType<TextBlock>()
            .First(t => t.IsEffectivelyVisible && t.DataContext is ObjectEntryViewModel { FullAddress: "0x1000" });
        Point at = row.TranslatePoint(new Point(3, 3), scenes.Window)!.Value;
        scenes.Window.MouseDown(at, MouseButton.Left);
        scenes.Window.MouseMove(at + new Point(40, 0));
        scenes.Window.MouseUp(at + new Point(40, 0), MouseButton.Left);

        document.ShowPdos = true;
        ObjectDrag.IsTaken(document, speed).Should().BeFalse("the PDOs are shown now, and it cannot be mapped into one");
        document.ShowPdos = false;
        ObjectDrag.IsTaken(document, speed).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task The_details_offer_the_attributes_and_the_view_the_signature()
    {
        using var scenes = new AccessibilityScenes();
        await scenes.ShowAsync("srdo");
        scenes.ViewModel.ActiveDocument!.GoTo(0x6120, null);
        AccessibilityScenes.Pump();

        scenes.Window.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "SrdoChoice").IsChecked.Should().BeTrue();
        string[] fields = ["InvertedSradField", "ObjectLinksField", "ParamRefdField"];
        foreach (string name in fields)
        {
            scenes.Window.GetVisualDescendants().OfType<FieldView>().Single(f => f.Name == name).IsEffectivelyVisible.Should().BeTrue(name);
        }

        Store().Should().ContainSingle().Which.Command!.Execute(null);
        AccessibilityScenes.Pump();
        Store().Should().BeEmpty();

        IEnumerable<Button> Store() => scenes.Window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("storesignature") && b.IsEffectivelyVisible);
    }
}

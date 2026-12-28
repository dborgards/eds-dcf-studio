using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Services;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>Copying and pasting objects with the keyboard through the clipboard of the window, and the "Find and replace" page.</summary>
public sealed class ClipboardAndReplaceViewTests : IDisposable
{
    private readonly string _settingsDirectory = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;

    public void Dispose() => Directory.Delete(_settingsDirectory, recursive: true);

    private async Task<(MainWindow Window, MainWindowViewModel ViewModel)> OpenAsync(string file)
    {
        MainWindow? window = null;
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => window, Path.Join(_settingsDirectory, "settings.json"))
            .BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");
        window = new MainWindow { DataContext = viewModel, Width = 1240, Height = 800 };
        window.Show();
        await viewModel.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", file));
        AccessibilityScenes.Pump();
        return (window, viewModel);
    }

    private static void Press(MainWindow window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.Control, physical, null);
        AccessibilityScenes.Pump();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ctrl_C_and_Ctrl_V_take_an_object_from_one_file_to_another(bool table)
    {
        (MainWindow window, MainWindowViewModel viewModel) = await OpenAsync("pdo-drive.eds");
        Focus(window, viewModel, 0x6060, table);
        Press(window, Key.C, PhysicalKey.C);
        (await window.Clipboard!.TryGetTextAsync()).Should().Be("0x6060", "other applications get the address");

        await viewModel.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", "sample-device.eds"));
        AccessibilityScenes.Pump();
        Focus(window, viewModel, 0x1017, table);
        Press(window, Key.V, PhysicalKey.V);

        DocumentViewModel document = viewModel.ActiveDocument!;
        document.Document.ObjectDictionary.Objects.Should().ContainKey(0x6060);
        document.SelectedEntry!.FullAddress.Should().Be("0x6060");

        // The keyboard stays on what was pasted, so the same key asks for a place for the next copy.
        Press(window, Key.V, PhysicalKey.V);
        document.StructureForm!.Kind.Should().Be(StructureFormKind.Paste);
        window.FocusManager!.GetFocusedElement().Should().BeOfType<TextBox>().Which.Name.Should().Be("IndexBox");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Multi_selection_in_the_tree_supports_structure_commands_and_copy_paste()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await OpenAsync("sample-device.eds");
        Focus(window, viewModel, 0x6000, table: false);
        DocumentViewModel document = viewModel.ActiveDocument!;
        document.ToggleRow(document.Entries.Single(e => e.FullAddress == "0x6040"));
        AccessibilityScenes.Pump();
        document.SelectedRows.Select(r => r.FullAddress).Should().Equal("0x6000", "0x6040");
        window.FindControl<Button>("SelectionRenameButton")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<Button>("CopyObjectsButton")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<Button>("ReplaceInSelectionButton")!.IsEffectivelyVisible.Should().BeTrue();
        window.GetVisualDescendants().OfType<TreeViewItem>().Single(i => ReferenceEquals(i.DataContext, document.SelectedEntry)).Focus();
        Press(window, Key.C, PhysicalKey.C);
        (await window.Clipboard!.TryGetTextAsync())!.ReplaceLineEndings("\n").Should().Be("0x6000\n0x6040");
        Press(window, Key.V, PhysicalKey.V);

        StructureFormViewModel form = document.StructureForm!;
        form.Kind.Should().Be(StructureFormKind.Paste);
        document.GoTo(0x1017, null);
        document.StructureForm.Should().BeSameAs(form, "paste is about the clipboard, not the current selection");
        form.IndexText = "0x6100";
        form.SubmitCommand.Execute(null);
        AccessibilityScenes.Pump();
        document.Document.ObjectDictionary.Objects.Should().ContainKeys(0x6100, 0x6140);
        viewModel.UndoCommand.Execute(null);
        document.Document.ObjectDictionary.Objects.Should().NotContainKeys(0x6100, 0x6140);
        window.Close();
    }

    private static void Focus(MainWindow window, MainWindowViewModel viewModel, ushort index, bool table)
    {
        DocumentViewModel document = viewModel.ActiveDocument!;
        document.IsTableView = table;
        document.GoTo(index, null);
        AccessibilityScenes.Pump();
        Control row = table
            ? window.FindControl<ListBox>("ObjectRows")!.ContainerFromItem(document.SelectedEntry!)!
            : window.GetVisualDescendants().OfType<TreeViewItem>().Single(i => ReferenceEquals(i.DataContext, document.SelectedEntry));
        row.Focus();
        AccessibilityScenes.Pump();
    }

    [AvaloniaFact]
    public async Task Ctrl_V_in_a_text_box_is_about_its_text()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await OpenAsync("sample-device.eds");
        Focus(window, viewModel, 0x1017, table: false);
        Press(window, Key.C, PhysicalKey.C);
        TextBox search = window.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible);
        search.Focus();

        Press(window, Key.V, PhysicalKey.V);

        search.Text.Should().Be("0x1017");
        viewModel.ActiveDocument!.HasStructureForm.Should().BeFalse();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Without_a_window_there_is_no_clipboard()
    {
        var service = new ClipboardService(() => null);
        await service.SetObjectsAsync("0x1017", "EDS\n");
        (await service.GetObjectsAsync()).Should().BeNull();
    }

    [AvaloniaFact]
    public async Task Ctrl_H_opens_the_page_and_the_button_replaces()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await OpenAsync("sample-node.dcf");
        ReplaceView page = window.FindControl<ReplaceView>("ReplacePanel")!;
        page.IsVisible.Should().BeFalse();

        Press(window, Key.H, PhysicalKey.H);

        page.IsVisible.Should().BeTrue();
        window.FocusManager!.GetFocusedElement().Should().BeSameAs(page.FindControl<TextBox>("FindBox"));
        window.KeyTextInput("word");
        page.FindControl<TextBox>("WithBox")!.Text = "Value";
        AccessibilityScenes.Pump();
        page.FindControl<ItemsControl>("HitList")!.GetVisualDescendants().OfType<CheckBox>().Should().HaveCount(2);
        page.FindControl<TextBlock>("SummaryText")!.Text.Should().Be("Places found: 2");

        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        AccessibilityScenes.Pump();

        page.IsVisible.Should().BeFalse();
        viewModel.ActiveDocument!.Document.ObjectDictionary.Objects[0x6040].ParameterName.Should().Be("Control Value");
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_regular_expression_that_cannot_be_used_is_named_in_the_error_colour()
    {
        (MainWindow window, MainWindowViewModel viewModel) = await OpenAsync("sample-node.dcf");
        viewModel.ReplaceCommand.Execute(null);
        ReplaceView page = window.FindControl<ReplaceView>("ReplacePanel")!;
        page.FindControl<CheckBox>("PatternBox")!.IsChecked = true;
        TextBlock summary = page.FindControl<TextBlock>("SummaryText")!;
        page.FindControl<TextBox>("FindBox")!.Text = "word";
        AccessibilityScenes.Pump();
        window.TryFindResource("StudioErrorBrush", window.ActualThemeVariant, out object? error).Should().BeTrue();
        summary.Foreground.Should().NotBe(error);

        page.FindControl<TextBox>("FindBox")!.Text = "(word";
        AccessibilityScenes.Pump();

        summary.Foreground.Should().Be(error);
        window.Close();
    }

    [AvaloniaFact]
    public void The_shortcut_on_macOS_leaves_Cmd_H_to_the_system()
        => MainMenu.ReplaceGesture(KeyModifiers.Meta).Should().Be(new KeyGesture(Key.F, KeyModifiers.Meta | KeyModifiers.Alt));
}

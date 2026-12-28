using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.Services;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>Selecting several rows of the object table with mouse and keyboard, and the inspector's card for them.</summary>
public sealed class MultiSelectionViewTests : IDisposable
{
    private readonly string _settingsDirectory =
        Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    private readonly Copied _clipboard = new();

    // Remembers what was copied: the headless window has no clipboard of its own to ask.
    private sealed class Copied : IClipboardService
    {
        public string? Text { get; private set; }

        public Task SetTextAsync(string text)
        {
            Text = text;
            return Task.CompletedTask;
        }

        public Task SetObjectsAsync(string text, string objects)
        {
            Text = text;
            return Task.CompletedTask;
        }

        public Task<string?> GetObjectsAsync() => Task.FromResult<string?>(null);
    }

    public void Dispose()
    {
        if (Directory.Exists(_settingsDirectory))
        {
            Directory.Delete(_settingsDirectory, recursive: true);
        }
    }

    private async Task<(MainWindow Window, DocumentViewModel Document, ListBox Rows)> OpenTableAsync(string file = "sample-device.eds")
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_settingsDirectory, "settings.json"))
            .AddSingleton<IClipboardService>(_clipboard)
            .BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");
        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        await viewModel.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", file));
        viewModel.ActiveDocument!.IsTableView = true;
        Dispatcher.UIThread.RunJobs();
        return (window, viewModel.ActiveDocument, window.FindControl<ListBox>("ObjectRows")!);
    }

    private static void Click(MainWindow window, ListBox rows, string address, RawInputModifiers modifiers = RawInputModifiers.None, MouseButton button = MouseButton.Left)
    {
        var document = (DocumentViewModel)rows.DataContext!;
        Control row = rows.ContainerFromItem(document.Rows.Single(r => r.FullAddress == address))!;
        Point at = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, button, modifiers);
        window.MouseUp(at, button, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Press(MainWindow window, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static string[] Selected(DocumentViewModel document) => [.. document.SelectedRows.Select(r => r.FullAddress)];

    private static string[] Highlighted(ListBox rows)
        => [.. rows.SelectedItems!.Cast<ObjectEntryViewModel>().Select(r => r.FullAddress).Order(StringComparer.Ordinal)];

    private static bool Shown(MainWindow window, string name) => window.FindControl<Control>(name)!.IsEffectivelyVisible;

    [AvaloniaFact]
    public async Task Shift_and_Ctrl_clicks_select_several_rows_and_the_card_takes_the_place_of_the_details()
    {
        (MainWindow window, DocumentViewModel document, ListBox rows) = await OpenTableAsync();

        Click(window, rows, "0x6000");
        Shown(window, "DetailCard").Should().BeTrue();
        Shown(window, "SelectionCard").Should().BeFalse();

        Click(window, rows, "0x6040", RawInputModifiers.Control);

        Selected(document).Should().Equal("0x6000", "0x6040");
        document.SelectedEntry!.FullAddress.Should().Be("0x6040");
        Shown(window, "SelectionCard").Should().BeTrue();
        Shown(window, "DetailCard").Should().BeFalse();
        window.FindControl<TextBlock>("SelectionHeading")!.Text.Should().Be("2 objects selected");

        Click(window, rows, "0x2000", RawInputModifiers.Control);
        Click(window, rows, "0x2000", RawInputModifiers.Control);
        Selected(document).Should().Equal("0x6000", "0x6040");

        Click(window, rows, "0x1000");
        Click(window, rows, "0x1018", RawInputModifiers.Shift);
        Selected(document).Should().Equal("0x1000", "0x1001", "0x1017", "0x1018");
        document.SelectedEntry!.FullAddress.Should().Be("0x1018", "the row clicked last");

        Click(window, rows, "0x2000");
        Selected(document).Should().Equal("0x2000");
        Shown(window, "DetailCard").Should().BeTrue();
        Shown(window, "SelectionCard").Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task A_Ctrl_click_on_the_only_selected_row_leaves_it_marked()
    {
        (MainWindow window, DocumentViewModel document, ListBox rows) = await OpenTableAsync();
        Click(window, rows, "0x6000");

        Click(window, rows, "0x6000", RawInputModifiers.Control);

        Selected(document).Should().Equal("0x6000");
        Highlighted(rows).Should().Equal("0x6000");
    }

    [AvaloniaFact]
    public async Task Shift_arrows_and_Ctrl_A_select_in_the_table()
    {
        (MainWindow window, DocumentViewModel document, ListBox rows) = await OpenTableAsync();
        Click(window, rows, "0x1000");

        Press(window, Key.Down, PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        Press(window, Key.Down, PhysicalKey.ArrowDown, RawInputModifiers.Shift);

        Selected(document).Should().Equal("0x1000", "0x1001", "0x1017");
        document.SelectedEntry!.FullAddress.Should().Be("0x1017");

        Press(window, Key.Up, PhysicalKey.ArrowUp, RawInputModifiers.Shift);
        Selected(document).Should().Equal("0x1000", "0x1001");
        document.SelectedEntry!.FullAddress.Should().Be("0x1001", "the row the selection ends on");

        Press(window, Key.A, PhysicalKey.A, RawInputModifiers.Control);

        document.SelectedRows.Should().Equal(document.Rows);
        Highlighted(rows).Should().HaveCount(document.Rows.Count);
    }

    [AvaloniaFact]
    public async Task Sorting_filtering_and_the_tree_keep_the_list_and_the_view_model_in_step()
    {
        (MainWindow window, DocumentViewModel document, ListBox rows) = await OpenTableAsync();
        Click(window, rows, "0x1017");
        Click(window, rows, "0x6040", RawInputModifiers.Control);

        document.SortBy(ObjectTableColumn.Name);
        Dispatcher.UIThread.RunJobs();

        Selected(document).Should().Equal("0x6040", "0x1017");
        Highlighted(rows).Should().Equal("0x1017", "0x6040");

        document.SearchText = "Control";
        Dispatcher.UIThread.RunJobs();

        Selected(document).Should().Equal("0x6040");
        Highlighted(rows).Should().Equal("0x6040");

        document.SearchText = string.Empty;
        document.SelectRows(document.Rows.Take(3));
        Dispatcher.UIThread.RunJobs();
        Highlighted(rows).Should().HaveCount(3);

        document.IsTableView = false;
        Dispatcher.UIThread.RunJobs();
        document.IsTableView = true;
        Dispatcher.UIThread.RunJobs();

        Highlighted(rows).Should().BeEquivalentTo(Selected(document)).And.HaveCount(3);
    }

    [AvaloniaFact]
    public async Task The_card_shows_mixed_values_and_changes_all_rows()
    {
        (MainWindow window, DocumentViewModel document, ListBox rows) = await OpenTableAsync();
        Click(window, rows, "0x1017");
        Click(window, rows, "0x6040", RawInputModifiers.Control);
        CheckBox pdo = window.FindControl<CheckBox>("SelectionPdoChoice")!;
        ComboBox access = window.FindControl<ComboBox>("SelectionAccessChoice")!;

        pdo.IsChecked.Should().BeNull();
        access.SelectedItem.Should().BeNull();

        ClickOn(window, pdo);

        pdo.IsChecked.Should().BeTrue("a mixed box switches all rows on");
        document.SelectedRows.Should().OnlyContain(r => r.PdoMapping);

        ClickOn(window, pdo);
        pdo.IsChecked.Should().BeFalse();
        document.SelectedRows.Should().OnlyContain(r => !r.PdoMapping);

        access.SelectedItem = "const";
        Dispatcher.UIThread.RunJobs();

        document.SelectedRows.Should().OnlyContain(r => r.Access == "const");
        document.History.Position.Should().Be(3);
        Selected(document).Should().Equal("0x1017", "0x6040");

        document.Undo();
        Dispatcher.UIThread.RunJobs();
        access.SelectedItem.Should().BeNull();
        Highlighted(rows).Should().Equal("0x1017", "0x6040");
    }

    [AvaloniaFact]
    public async Task A_limit_is_typed_for_all_rows_and_removed_again()
    {
        (MainWindow window, DocumentViewModel document, ListBox rows) = await OpenTableAsync();
        Click(window, rows, "0x1017");
        Click(window, rows, "0x6040", RawInputModifiers.Control);
        FieldView limit = window.FindControl<FieldView>("SelectionHighLimitField")!;
        Shown(window, "SelectionDefaultEditors").Should().BeTrue();
        Shown(window, "SelectionValueEditors").Should().BeFalse("a device type has no configured values");

        ClickOn(window, limit.FindControl<Button>("EditButton")!);
        window.KeyTextInput("1500");
        Press(window, Key.Enter, PhysicalKey.Enter);
        document.SelectedRows.Should().HaveCount(2).And.OnlyContain(r => r.HighLimit == "1500");

        ClickOn(window, window.FindControl<Button>("SelectionRemoveLimitsButton")!);
        document.SelectedRows.Should().OnlyContain(r => string.IsNullOrEmpty(r.HighLimit));
        document.History.Position.Should().Be(2);
    }

    [AvaloniaFact]
    public async Task A_refused_change_leaves_the_check_box_as_the_rows_are()
    {
        (MainWindow window, DocumentViewModel document, ListBox rows) = await OpenTableAsync();
        Click(window, rows, "0x1017");
        Click(window, rows, "0x6040", RawInputModifiers.Control);
        CheckBox pdo = window.FindControl<CheckBox>("SelectionPdoChoice")!;
        ObjectFieldViewModel field = document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = "70000";

        ClickOn(window, pdo);

        document.History.CanUndo.Should().BeFalse();
        pdo.IsChecked.Should().BeNull();
    }

    [AvaloniaFact]
    public async Task The_configured_value_of_a_DCF_is_typed_once_for_all_rows()
    {
        (MainWindow window, DocumentViewModel document, ListBox rows) = await OpenTableAsync("sample-node.dcf");
        Click(window, rows, "0x2000");
        Click(window, rows, "0x6000", RawInputModifiers.Control);
        FieldView value = window.FindControl<FieldView>("SelectionValueField")!;
        Shown(window, "SelectionValueEditors").Should().BeTrue();
        Shown(window, "SelectionOutsideLimits").Should().BeFalse();

        ClickOn(window, value.FindControl<Button>("EditButton")!);
        value.FindControl<TextBox>("EditBox")!.IsFocused.Should().BeTrue();
        window.KeyTextInput("1500");
        Press(window, Key.Enter, PhysicalKey.Enter);

        document.SelectedRows.Should().HaveCount(2).And.OnlyContain(r => r.Value == "1500");
        Shown(window, "SelectionOutsideLimits").Should().BeTrue();
        Shown(window, "SelectionUnexpectedValues").Should().BeTrue();

        ClickOn(window, window.FindControl<Button>("SelectionUseDefaultsButton")!);
        document.SelectedRows.Select(r => r.Value).Should().Equal("0", "1500");

        ClickOn(window, window.FindControl<Button>("SelectionRemoveValuesButton")!);
        document.SelectedRows.Should().OnlyContain(r => !r.HasConfiguredValue);
    }

    [AvaloniaFact]
    public async Task An_EDS_offers_no_configured_value()
    {
        (MainWindow window, _, ListBox rows) = await OpenTableAsync();
        Click(window, rows, "0x1017");
        Click(window, rows, "0x6040", RawInputModifiers.Control);

        Shown(window, "SelectionCard").Should().BeTrue();
        Shown(window, "SelectionValueEditors").Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Ctrl_C_copies_the_addresses_of_the_selected_rows_F2_asks_for_their_names_and_Delete_removes_them()
    {
        (MainWindow window, DocumentViewModel document, ListBox rows) = await OpenTableAsync();
        Click(window, rows, "0x1017");
        Click(window, rows, "0x6040", RawInputModifiers.Control);
        int count = document.Rows.Count;

        Press(window, Key.C, PhysicalKey.C, RawInputModifiers.Control);
        Press(window, Key.F2, PhysicalKey.F2);
        document.StructureForm!.Kind.Should().Be(StructureFormKind.Rename);
        window.GetVisualDescendants().OfType<StructureFormView>().Single().FindControl<TextBox>("NameBox")!.IsFocused.Should().BeTrue();
        Press(window, Key.Escape, PhysicalKey.Escape);
        rows.ContainerFromItem(document.SelectedEntry!)!.Focus();
        Press(window, Key.Delete, PhysicalKey.Delete);

        document.Rows.Should().HaveCount(count - 2);
        document.IsEditingValue.Should().BeFalse();
        _clipboard.Text.Should().Be(string.Join(Environment.NewLine, "0x1017", "0x6040"));
    }

    [AvaloniaFact]
    public async Task A_right_click_keeps_the_selection_on_a_selected_row_and_replaces_it_elsewhere()
    {
        (MainWindow window, DocumentViewModel document, ListBox rows) = await OpenTableAsync();
        Click(window, rows, "0x1017");
        Click(window, rows, "0x6040", RawInputModifiers.Control);

        Click(window, rows, "0x1017", button: MouseButton.Right);

        Selected(document).Should().Equal("0x1017", "0x6040");
        document.SelectedRows[0].CanRemove.Should().BeTrue();
        Press(window, Key.Escape, PhysicalKey.Escape);

        Click(window, rows, "0x2000", button: MouseButton.Right);

        Selected(document).Should().Equal("0x2000");
        document.SelectedEntry!.CanRemove.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Delete_does_nothing_to_a_row_the_search_has_hidden()
    {
        (MainWindow window, DocumentViewModel document, ListBox rows) = await OpenTableAsync();
        Click(window, rows, "0x1018:01");

        document.SearchText = "Product Code";
        Dispatcher.UIThread.RunJobs();
        rows.Focus();
        Press(window, Key.Delete, PhysicalKey.Delete);
        Press(window, Key.F2, PhysicalKey.F2);

        document.SelectedEntry.Should().BeNull();
        Highlighted(rows).Should().BeEmpty();
        Shown(window, "DetailCard").Should().BeFalse();
        Shown(window, "DetailEmpty").Should().BeTrue();
        document.IsEditingValue.Should().BeFalse();
        document.History.CanUndo.Should().BeFalse();
        document.Entries.Should().Contain(e => e.FullAddress == "0x1018:01");
    }

    [AvaloniaFact]
    public async Task Folding_the_selected_sub_object_away_in_the_tree_leaves_nothing_to_delete()
    {
        (MainWindow window, DocumentViewModel document, _) = await OpenTableAsync();
        document.IsTableView = false;
        document.GoTo(0x1018, 0x01);
        Dispatcher.UIThread.RunJobs();
        TreeView tree = window.FindControl<TreeView>("ObjectTree")!;
        ObjectEntryViewModel identity = document.SelectedEntry!.Parent!;

        identity.IsExpanded = false;
        Dispatcher.UIThread.RunJobs();
        tree.Focus();
        Press(window, Key.Delete, PhysicalKey.Delete);

        document.SelectedEntry.Should().BeNull();
        tree.SelectedItem.Should().BeNull();
        document.History.CanUndo.Should().BeFalse();
    }

    private static void ClickOn(MainWindow window, Control control)
    {
        Point at = control.TranslatePoint(new Point(8, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}

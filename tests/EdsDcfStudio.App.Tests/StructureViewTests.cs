using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>The form for new objects and the keys that remove them.</summary>
public sealed class StructureViewTests : IDisposable
{
    private readonly string _settingsDirectory =
        Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_settingsDirectory))
        {
            Directory.Delete(_settingsDirectory, recursive: true);
        }
    }

    private async Task<(MainWindow Window, DocumentViewModel Document)> OpenAsync(string file = "sample-device.eds")
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_settingsDirectory, "settings.json"))
            .BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");
        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        await viewModel.OpenFileAsync(Path.Join(AppContext.BaseDirectory, "TestData", file));
        Dispatcher.UIThread.RunJobs();
        return (window, viewModel.ActiveDocument!);
    }

    private static void Press(Window window, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static Button AddButton(Window window) => window.FindControl<Button>("AddObjectButton")!;

    private static StructureFormView Form(Window window)
        => window.FindControl<ContentControl>("StructureFormHost")!.GetVisualDescendants().OfType<StructureFormView>().Single();

    private static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        button.Command!.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();
    }

    private static void SelectWithFocus(Window window, DocumentViewModel document, ushort index)
    {
        document.GoTo(index, null).Should().BeTrue();
        Dispatcher.UIThread.RunJobs();
        Control row = document.IsTableView
            ? window.FindControl<ListBox>("ObjectRows")!.ContainerFromItem(document.SelectedEntry!)!
            : window.FindControl<TreeView>("ObjectTree")!.TreeContainerFromItem(document.SelectedEntry!)!;
        row.Focus().Should().BeTrue();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task The_form_adds_an_object_and_Delete_removes_it_again()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        AddButton(window).IsEffectivelyVisible.Should().BeTrue();

        Click(AddButton(window));

        StructureFormView form = Form(window);
        TextBox index = form.FindControl<TextBox>("IndexBox")!;
        index.IsEffectivelyVisible.Should().BeTrue();
        index.IsFocused.Should().BeTrue("typing starts at once");
        index.Text = "1017";
        form.FindControl<TextBox>("NameBox")!.Text = "Speed";
        Press(window, Key.Enter, PhysicalKey.Enter);
        form.FindControl<TextBlock>("FormError")!.Text.Should().Be("There is an object at this index already.");

        index.Text = "0x2001";
        Press(window, Key.Enter, PhysicalKey.Enter);

        document.SelectedEntry!.FullAddress.Should().Be("0x2001");
        window.FindControl<ContentControl>("StructureFormHost")!.IsEffectivelyVisible.Should().BeFalse();

        SelectWithFocus(window, document, 0x2001);
        Press(window, Key.Delete, PhysicalKey.Delete);

        document.Entries.Should().NotContain(e => e.Index == 0x2001);
        document.History.Position.Should().Be(2);
        ((Control)window.FocusManager!.GetFocusedElement()!).DataContext.Should().BeSameAs(document.SelectedEntry, "the keys keep working");

        Press(window, Key.Delete, PhysicalKey.Delete);
        document.History.Position.Should().Be(3);
    }

    [AvaloniaFact]
    public async Task A_colon_in_the_index_turns_the_form_into_one_for_a_sub_object()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        Click(AddButton(window));
        StructureFormView form = Form(window);
        TextBox index = form.FindControl<TextBox>("IndexBox")!;
        ComboBox objectType = form.FindControl<ComboBox>("ObjectTypeBox")!;
        ComboBox dataType = form.FindControl<ComboBox>("DataTypeBox")!;
        index.PlaceholderText.Should().Be("0x2000 or 0x2000:01");

        index.Text = "1018:05";
        Dispatcher.UIThread.RunJobs();

        objectType.IsEffectivelyVisible.Should().BeFalse();
        dataType.IsEffectivelyVisible.Should().BeTrue();
        dataType.SelectedItem.Should().Be("UNSIGNED32");

        form.FindControl<TextBox>("NameBox")!.Text = "Extra";
        Press(window, Key.Enter, PhysicalKey.Enter);

        document.SelectedEntry!.FullAddress.Should().Be("0x1018:05");
    }

    [AvaloniaFact]
    public async Task The_form_says_in_words_which_sub_object_will_be_added()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        Click(AddButton(window));
        StructureFormView form = Form(window);
        TextBox index = form.FindControl<TextBox>("IndexBox")!;
        TextBlock target = form.FindControl<TextBlock>("SubObjectTarget")!;
        target.IsEffectivelyVisible.Should().BeFalse();

        index.Text = "1018:12";
        Dispatcher.UIThread.RunJobs();

        string name = document.Entries.Single(e => e.Index == 0x1018 && !e.IsSubObject).Name;
        target.IsEffectivelyVisible.Should().BeTrue();
        target.Text.Should().Be($"Sub-object 0x1018:12 (sub-index 18 decimal) of {name}");
        form.FindControl<TextBlock>("FormTitle")!.Text.Should().Be("Add sub-object to 0x1018");
    }

    [AvaloniaFact]
    public async Task The_data_type_box_shows_and_locks_the_type_of_the_array_that_is_typed()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        document.BeginAddObject();
        document.StructureForm!.IndexText = "6100";
        document.StructureForm.Name = "Speeds";
        document.StructureForm.SelectedObjectType = "ARRAY";
        document.StructureForm.SubmitCommand.Execute(null);
        document.BeginAddObject();
        document.StructureForm!.IndexText = "6100:01";
        document.StructureForm.Name = "Speed";
        document.StructureForm.SelectedDataType = "INTEGER16";
        document.StructureForm.SubmitCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Click(AddButton(window));
        StructureFormView form = Form(window);
        TextBox index = form.FindControl<TextBox>("IndexBox")!;
        ComboBox dataType = form.FindControl<ComboBox>("DataTypeBox")!;

        index.Text = "6100:02";
        Dispatcher.UIThread.RunJobs();

        dataType.IsEffectivelyEnabled.Should().BeFalse();
        dataType.SelectedItem.Should().Be("INTEGER16");

        index.Text = "1018:05";
        Dispatcher.UIThread.RunJobs();

        dataType.IsEffectivelyEnabled.Should().BeTrue();
        dataType.SelectedItem.Should().Be("UNSIGNED32");
    }

    [AvaloniaFact]
    public async Task The_data_type_box_keeps_its_selection_while_the_types_of_the_file_come_and_go()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        foreach ((string at, string name, string type) in new[] { ("40", "Angle", "DEFTYPE"), ("60", "Sample", "DEFSTRUCT") })
        {
            document.BeginAddObject();
            (document.StructureForm!.IndexText, document.StructureForm.Name, document.StructureForm.SelectedObjectType) = (at, name, type);
            document.StructureForm.SubmitCommand.Execute(null);
        }

        Dispatcher.UIThread.RunJobs();
        Click(AddButton(window));
        StructureFormView form = Form(window);
        TextBox index = form.FindControl<TextBox>("IndexBox")!;
        ComboBox dataType = form.FindControl<ComboBox>("DataTypeBox")!;
        dataType.SelectedItem = "REAL32";

        index.Text = "60:1";
        Dispatcher.UIThread.RunJobs();
        dataType.SelectedItem.Should().Be("REAL32");
        dataType.Items.Should().Contain("0x0040 Angle");

        dataType.SelectedItem = "0x0040 Angle";
        index.Text = "60:12";
        Dispatcher.UIThread.RunJobs();
        dataType.SelectedItem.Should().Be("0x0040 Angle");

        index.Text = "1018:05";
        Dispatcher.UIThread.RunJobs();
        dataType.SelectedItem.Should().Be("UNSIGNED32");
        dataType.Items.Should().NotContain("0x0040 Angle");
    }

    [AvaloniaFact]
    public async Task Escape_closes_the_form()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        Click(AddButton(window));

        Press(window, Key.Escape, PhysicalKey.Escape);

        document.StructureForm.Should().BeNull();
        document.History.CanUndo.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Delete_in_the_table_removes_the_row_and_in_a_text_box_only_text()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        document.IsTableView = true;
        Dispatcher.UIThread.RunJobs();
        SelectWithFocus(window, document, 0x1017);

        Press(window, Key.Delete, PhysicalKey.Delete);

        document.Entries.Should().NotContain(e => e.Index == 0x1017);
        window.FindControl<TextBox>("SearchBox")!.Focus();
        Press(window, Key.Delete, PhysicalKey.Delete);
        document.History.Position.Should().Be(1);
    }

    [AvaloniaFact]
    public async Task Command_Backspace_removes_only_where_the_menu_owns_the_shortcuts()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        SelectWithFocus(window, document, 0x1017);

        Press(window, Key.Back, PhysicalKey.Backspace, RawInputModifiers.Meta);
        document.History.CanUndo.Should().BeFalse();

        window.MenuOwnsShortcuts = true;
        Press(window, Key.Back, PhysicalKey.Backspace, RawInputModifiers.Meta);

        document.Entries.Should().NotContain(e => e.Index == 0x1017);
    }

    [AvaloniaFact]
    public async Task An_XDD_has_the_button_and_Delete_removes_the_object()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync("roundtrip/lf.xdd");
        AddButton(window).IsEffectivelyVisible.Should().BeTrue();
        SelectWithFocus(window, document, 0x1017);

        Press(window, Key.Delete, PhysicalKey.Delete);

        document.Entries.Should().NotContain(e => e.Index == 0x1017);
    }

    [AvaloniaFact]
    public async Task The_context_menu_moves_an_object_through_the_form()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        document.GoTo(0x1017, null).Should().BeTrue();
        Dispatcher.UIThread.RunJobs();
        Control row = window.FindControl<TreeView>("ObjectTree")!.TreeContainerFromItem(document.SelectedEntry!)!;
        StackPanel content = row.GetVisualDescendants().OfType<StackPanel>().First(p => p.ContextMenu is not null);
        content.ContextMenu!.Open(content);
        Dispatcher.UIThread.RunJobs();
        content.ContextMenu.Items.OfType<MenuItem>().Where(i => i.IsVisible).Select(i => i.Header as string)
            .Should().ContainInOrder("Duplicate…", "Move…", "Remove");

        content.ContextMenu.Items.OfType<MenuItem>().Single(i => i.Header as string == "Move…").Command!.Execute(null);
        content.ContextMenu.Close();
        Dispatcher.UIThread.RunJobs();

        StructureFormView form = Form(window);
        form.FindControl<TextBlock>("IndexLabel")!.Text.Should().Be("New index");
        form.FindControl<Button>("FormSubmitButton")!.Content.Should().Be("Move");
        TextBox index = form.FindControl<TextBox>("IndexBox")!;
        index.IsFocused.Should().BeTrue();
        index.Text = "2017";
        Press(window, Key.Enter, PhysicalKey.Enter);

        document.SelectedEntry!.FullAddress.Should().Be("0x2017");
        document.Entries.Should().NotContain(e => e.Index == 0x1017);
    }

    [AvaloniaFact]
    public async Task The_context_menu_offers_what_the_entry_allows_for_a_sub_object()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        document.GoTo(0x1018, 1).Should().BeTrue();
        Dispatcher.UIThread.RunJobs();
        document.SelectedEntry!.CanMove.Should().BeTrue();
        Control row = window.FindControl<TreeView>("ObjectTree")!.GetVisualDescendants().OfType<TreeViewItem>()
            .Single(i => ReferenceEquals(i.DataContext, document.SelectedEntry));
        StackPanel content = row.GetVisualDescendants().OfType<StackPanel>().First(p => p.ContextMenu is not null);

        content.ContextMenu!.Open(content);
        Dispatcher.UIThread.RunJobs();

        content.ContextMenu.Items.OfType<MenuItem>().Where(i => i.IsVisible).Select(i => i.Header as string)
            .Should().ContainInOrder("Duplicate…", "Move…", "Remove");
    }

    [AvaloniaFact]
    public async Task The_context_menu_of_a_row_offers_what_the_entry_allows()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync();
        document.GoTo(0x1018, null).Should().BeTrue();
        Dispatcher.UIThread.RunJobs();
        Control row = window.FindControl<TreeView>("ObjectTree")!.TreeContainerFromItem(document.SelectedEntry!)!;
        StackPanel content = row.GetVisualDescendants().OfType<StackPanel>().First(p => p.ContextMenu is not null);

        content.ContextMenu!.Open(content);
        Dispatcher.UIThread.RunJobs();

        content.ContextMenu.Items.OfType<MenuItem>().Where(i => i.IsVisible).Select(i => i.Header as string)
            .Should().ContainInOrder("Add sub-object…", "Duplicate…", "Remove");
        content.ContextMenu.Items.OfType<MenuItem>().Where(i => i.IsVisible).Select(i => i.Header as string)
            .Should().NotContain("Move…", "1018h is mandatory");
        MenuItem remove = content.ContextMenu.Items.OfType<MenuItem>().Single(i => i.Header as string == "Remove");
        remove.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        document.Entries.Should().NotContain(e => e.Index == 0x1018);
    }

    // 0x1003 of the file is stored with CompactSubObj.
    [AvaloniaFact]
    public async Task A_compact_object_says_so_and_its_context_menu_and_the_Edit_menu_expand_it()
    {
        (MainWindow window, DocumentViewModel document) = await OpenAsync("convert-node.dcf");
        document.GoTo(0x1003, null).Should().BeTrue();
        Dispatcher.UIThread.RunJobs();
        TextBlock note = window.FindControl<TextBlock>("CompactNote")!;
        note.IsEffectivelyVisible.Should().BeTrue();
        note.Text.Should().Contain("one section per sub-object");
        Control row = window.FindControl<TreeView>("ObjectTree")!.TreeContainerFromItem(document.SelectedEntry!)!;
        StackPanel content = row.GetVisualDescendants().OfType<StackPanel>().First(p => p.ContextMenu is not null);
        content.ContextMenu!.Open(content);
        Dispatcher.UIThread.RunJobs();
        MenuItem expand = content.ContextMenu.Items.OfType<MenuItem>().Single(i => i.Header as string == "Expand into single sub-objects");
        expand.IsVisible.Should().BeTrue();

        expand.Command!.Execute(null);
        content.ContextMenu.Close();
        Dispatcher.UIThread.RunJobs();

        document.Document.ObjectDictionary.Objects[0x1003].CompactSubObj.Should().BeNull();
        document.SelectedEntry!.FullAddress.Should().Be("0x1003");
        window.FindControl<TextBlock>("CompactNote")!.IsEffectivelyVisible.Should().BeFalse();
        MainWindowViewModel viewModel = (MainWindowViewModel)window.DataContext!;
        viewModel.ExpandObjectCommand.CanExecute(null).Should().BeFalse();
        viewModel.UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        viewModel.ExpandObjectCommand.CanExecute(null).Should().BeTrue();
    }
}

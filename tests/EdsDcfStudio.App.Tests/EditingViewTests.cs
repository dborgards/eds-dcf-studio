using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Controls;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.Services;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Ellipse = Avalonia.Controls.Shapes.Ellipse;

namespace EdsDcfStudio.App.Tests;

/// <summary>Editing in the details panel, the tab's mark, the shortcuts and the guard when the window closes.</summary>
public sealed class EditingViewTests : IDisposable
{
    private readonly string _settingsDirectory =
        Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    private readonly Answering _confirmation = new();

    public void Dispose()
    {
        if (Directory.Exists(_settingsDirectory))
        {
            Directory.Delete(_settingsDirectory, recursive: true);
        }
    }

    // Answers the question before unsaved changes are lost, and remembers what it was asked.
    private sealed class Answering : IConfirmationService
    {
        public bool Answer { get; set; } = true;

        public List<string> Asked { get; } = [];

        public Task<UnsavedAnswer> ConfirmCloseUnsavedAsync(string fileName, bool canSave)
        {
            Asked.Add(fileName);
            return Task.FromResult(Answer ? UnsavedAnswer.Discard : UnsavedAnswer.KeepOpen);
        }

        public Task<bool> OfferSaveAsAfterConflictAsync(string fileName) => Task.FromResult(false);

        public Task<byte?> AskNodeIdAsync(string fileName) => Task.FromResult<byte?>(null);

        public Task<bool> ConfirmConversionAsync(string fileName, string formatName, IReadOnlyList<string> differences) => Task.FromResult(Answer);
    }

    private (MainWindow Window, MainWindowViewModel ViewModel) ShowWindow()
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_settingsDirectory, "settings.json"))
            .AddSingleton<IConfirmationService>(_confirmation)
            .BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");

        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, viewModel);
    }

    private static string TestFile(string fileName) => Path.Join(AppContext.BaseDirectory, "TestData", fileName);

    private async Task<(MainWindow Window, MainWindowViewModel ViewModel, ObjectEntryViewModel Entry)> OpenAndSelectAsync(string file = "sample-device.eds", ushort index = 0x1017)
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile(file));
        viewModel.ActiveDocument!.GoTo(index, null).Should().BeTrue();
        Dispatcher.UIThread.RunJobs();
        return (window, viewModel, viewModel.ActiveDocument.SelectedEntry!);
    }

    // The button is always there; whether it can be pressed follows the command.
    private static void AssertSaveButton(Window window, bool enabled)
    {
        Button save = window.FindControl<Button>("SaveButton")!;
        save.IsEffectivelyVisible.Should().BeTrue();
        save.IsEffectivelyEnabled.Should().Be(enabled);
    }

    [AvaloniaFact]
    public async Task Saving_greys_the_save_button_out_again()
    {
        Directory.CreateDirectory(_settingsDirectory);
        string path = Path.Join(_settingsDirectory, "save.eds");
        File.Copy(TestFile("sample-device.eds"), path);
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(path);
        DocumentViewModel document = viewModel.ActiveDocument!;
        document.GoTo(0x1017, null).Should().BeTrue();
        Dispatcher.UIThread.RunJobs();
        AssertSaveButton(window, enabled: false);

        document.SelectedEntry!.DefaultValueField.BeginEdit();
        Dispatcher.UIThread.RunJobs();
        AssertSaveButton(window, enabled: true);

        document.SelectedEntry.DefaultValueField.EditText = "5";
        await viewModel.SaveCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        AssertSaveButton(window, enabled: false);
    }

    private static void Press(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, key switch
        {
            Key.Enter => PhysicalKey.Enter,
            Key.Escape => PhysicalKey.Escape,
            Key.Z => PhysicalKey.Z,
            Key.Y => PhysicalKey.Y,
            Key.F2 => PhysicalKey.F2,
            _ => PhysicalKey.None,
        }, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static FieldView Field(Window window, string name) => window.FindControl<FieldView>(name)!;

    private static void Change(ObjectFieldViewModel field, string text)
    {
        field.BeginEdit();
        field.EditText = text;
        field.Commit().Should().BeTrue();
        Dispatcher.UIThread.RunJobs();
    }

    // The mark "New" of the rows of the problems panel that are in sight.
    private static IEnumerable<Border> NewMarks(Window window)
        => window.FindControl<ListBox>("IssueList")!.GetVisualDescendants().OfType<Border>()
            .Where(b => b.Classes.Contains("newfinding") && b.IsEffectivelyVisible);

    [AvaloniaFact]
    public async Task A_configured_value_shows_the_range_of_its_limits_and_warns_about_one_outside()
    {
        (MainWindow window, _, ObjectEntryViewModel entry) = await OpenAndSelectAsync("sample-node.dcf", 0x2000);
        FieldView field = Field(window, "ValueField");
        TextBlock range = window.FindControl<TextBlock>("ConfiguredRange")!;
        range.IsEffectivelyVisible.Should().BeTrue();
        range.Text.Should().Be("Allowed by the limits: -1000\u00A0…\u00A01000");

        entry.ValueField.BeginEdit();
        Dispatcher.UIThread.RunJobs();
        field.FindControl<TextBox>("EditBox")!.Text = "5000";
        field.FindControl<TextBox>("EditBox")!.Focus();
        Press(window, Key.Enter);

        entry.ValueField.IsEditing.Should().BeFalse("the value is taken");
        entry.ValueField.Text.Should().Be("5000");
        range.Text.Should().Be("Outside the limits: -1000\u00A0…\u00A01000");
        range.Classes.Should().Contain("warning");
        window.FindControl<StrokeIcon>("ConfiguredRangeWarning")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<StackPanel>("EntryFindings")!.IsVisible.Should().BeTrue("VAL004 is listed for the object");
    }

    [AvaloniaFact]
    public async Task A_configured_value_of_a_read_only_entry_gets_a_hint()
    {
        (MainWindow window, _, ObjectEntryViewModel entry) = await OpenAndSelectAsync("sample-node.dcf", 0x6000);
        TextBlock hint = window.FindControl<TextBlock>("ConfiguredAccessHint")!;
        hint.IsEffectivelyVisible.Should().BeFalse();

        Change(entry.ValueField, "1");

        hint.IsEffectivelyVisible.Should().BeTrue();
        hint.Text.Should().Contain("ro");
    }

    [AvaloniaFact]
    public async Task A_finding_of_the_unsaved_changes_is_marked_in_the_list_and_on_its_card()
    {
        // A copy, because the test saves it.
        Directory.CreateDirectory(_settingsDirectory);
        string path = Path.Join(_settingsDirectory, "sample-device.eds");
        File.Copy(TestFile("sample-device.eds"), path);
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(path);
        DocumentViewModel document = viewModel.ActiveDocument!;
        document.GoTo(0x2000, null).Should().BeTrue();
        Dispatcher.UIThread.RunJobs();

        Change(document.SelectedEntry!.DefaultValueField, "2000");
        document.ChooseIssue(document.Issues.Single());
        Dispatcher.UIThread.RunJobs();

        NewMarks(window).Should().ContainSingle();
        window.FindControl<StackPanel>("FindingNewMark")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<TextBlock>("IssueSummary")!.Text.Should().EndWith("new since the last save: 1");

        await viewModel.SaveCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        document.ChooseIssue(document.Issues.Single());
        Dispatcher.UIThread.RunJobs();

        NewMarks(window).Should().BeEmpty();
        window.FindControl<StackPanel>("FindingNewMark")!.IsEffectivelyVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task The_panel_says_when_the_changes_cannot_be_written()
    {
        (MainWindow window, _, ObjectEntryViewModel entry) = await OpenAndSelectAsync();
        TextBlock notice = window.FindControl<TextBlock>("SaveNotice")!;
        notice.IsEffectivelyVisible.Should().BeFalse();

        Change(entry.NameField, "Heart\u0001beat");

        notice.IsEffectivelyVisible.Should().BeTrue();
        notice.Text.Should().StartWith("These changes cannot be saved as they are: ");
    }

    private static void Begin(FieldView field)
    {
        field.FindControl<Button>("EditButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    private static List<FieldView> CardFields(Window window)
        => [.. window.FindControl<ItemsControl>("SectionCards")!.GetVisualDescendants().OfType<FieldView>().Where(f => f.IsEffectivelyVisible)];

    [AvaloniaFact]
    public async Task The_file_card_edits_in_place_and_keeps_the_focus_on_the_pencil()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        Dispatcher.UIThread.RunJobs();
        FieldView field = CardFields(window).Single(f => f.DataContext is FileFieldViewModel { Field: FileField.Description });

        Begin(field);
        TextBox box = field.FindControl<TextBox>("EditBox")!;
        box.IsFocused.Should().BeTrue();
        box.Text = "Edited in the card";
        Press(window, Key.Enter);

        viewModel.ActiveDocument!.Document.FileInfo.Description.Should().Be("Edited in the card");
        CardFields(window).Should().Contain(field, "the card was not rebuilt");
        field.FindControl<SelectableTextBlock>("ValueText")!.Text.Should().Be("Edited in the card");
        field.FindControl<Button>("EditButton")!.IsFocused.Should().BeTrue();
        CardFields(window).Where(f => f.DataContext is FileFieldViewModel).Should().HaveCount(5);
    }

    private static readonly string[] DeviceCardFields = ["ProductNameField", "VendorNameField", "RevisionNumberField", "OrderCodeField"];

    private static bool HasPencil(FieldView field) => field.FindControl<Button>("EditButton")!.IsEffectivelyVisible;

    [AvaloniaFact]
    public async Task The_device_card_and_the_device_details_have_editors_for_an_EDS()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        Dispatcher.UIThread.RunJobs();

        DeviceCardFields.Should().OnlyContain(name => HasPencil(Field(window, name)));
        Field(window, "ProductNameField").FindControl<SelectableTextBlock>("ValueText")!.FontSize.Should().Be(20, "the styles of FieldView reach it");
        ItemsControl cards = window.FindControl<ItemsControl>("SectionCards")!;
        cards.GetVisualDescendants().OfType<CheckBox>().Where(c => c.IsEffectivelyVisible).Should().HaveCount(4);
        ToggleButton rate = cards.GetVisualDescendants().OfType<ToggleButton>().Single(t => t.IsEffectivelyVisible && t.Content as string == "800 kbit/s");
        rate.IsChecked.Should().BeFalse();

        rate.IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        viewModel.ActiveDocument!.Document.DeviceInfo.SupportedBaudRates.BaudRate800.Should().BeTrue();
        viewModel.ActiveDocument.Undo();
        Dispatcher.UIThread.RunJobs();
        rate.IsChecked.Should().BeFalse("the same control shows the model again");

        FieldView name = Field(window, "ProductNameField");
        Begin(name);
        name.FindControl<TextBox>("EditBox")!.Text = "Edited at the head";
        Press(window, Key.Enter);

        viewModel.ActiveDocument.Document.DeviceInfo.ProductName.Should().Be("Edited at the head");
        name.FindControl<SelectableTextBlock>("ValueText")!.Text.Should().Be("Edited at the head");
    }

    [AvaloniaFact]
    public async Task The_device_card_of_an_XDD_has_editors_for_what_XML_keeps()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("roundtrip/lf.xdd"));
        Dispatcher.UIThread.RunJobs();

        DeviceCardFields.Where(name => HasPencil(Field(window, name))).Should().BeEquivalentTo("ProductNameField", "VendorNameField");
    }

    [AvaloniaFact]
    public async Task The_cards_of_an_XDD_have_fields()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("roundtrip/lf.xdd"));
        Dispatcher.UIThread.RunJobs();

        CardFields(window).Should().NotBeEmpty();
    }

    [AvaloniaFact]
    public async Task The_pencil_opens_a_text_box_with_the_value_and_Enter_applies_it()
    {
        (MainWindow window, MainWindowViewModel viewModel, ObjectEntryViewModel entry) = await OpenAndSelectAsync();
        FieldView field = Field(window, "DefaultValueField");
        TextBox box = field.FindControl<TextBox>("EditBox")!;
        field.FindControl<Grid>("ShowPanel")!.IsEffectivelyVisible.Should().BeTrue();
        box.IsEffectivelyVisible.Should().BeFalse();
        field.FindControl<Button>("EditButton")!.IsEffectivelyVisible.Should().BeTrue();

        Begin(field);

        box.IsEffectivelyVisible.Should().BeTrue();
        box.Text.Should().Be("0");
        box.IsFocused.Should().BeTrue("typing starts at once");
        field.FindControl<Grid>("ShowPanel")!.IsEffectivelyVisible.Should().BeFalse();

        box.Text = "0x1F4";
        Press(window, Key.Enter);

        box.IsEffectivelyVisible.Should().BeFalse();
        entry.DefaultValue.Should().Be("0x1F4");
        field.FindControl<SelectableTextBlock>("ValueText")!.Text.Should().Be("0x1F4");
        field.FindControl<SelectableTextBlock>("OtherText")!.Text.Should().Be("500");
        viewModel.ActiveDocument!.IsModified.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Leaving_the_text_box_applies_valid_text_and_keeps_invalid_text_with_its_message()
    {
        (MainWindow window, _, ObjectEntryViewModel entry) = await OpenAndSelectAsync();
        FieldView field = Field(window, "DefaultValueField");
        TextBox box = field.FindControl<TextBox>("EditBox")!;
        Begin(field);

        box.Text = "70000";
        Field(window, "NameField").FindControl<Button>("EditButton")!.Focus();
        Dispatcher.UIThread.RunJobs();

        entry.DefaultValueField.IsEditing.Should().BeTrue("a click on Save must still find the text");
        entry.DefaultValueField.HasError.Should().BeTrue();
        entry.DefaultValue.Should().Be("0");

        box.Focus();
        box.Text = "12";
        Field(window, "NameField").FindControl<Button>("EditButton")!.Focus();
        Dispatcher.UIThread.RunJobs();

        entry.DefaultValueField.IsEditing.Should().BeFalse();
        entry.DefaultValue.Should().Be("12");
    }

    [AvaloniaFact]
    public async Task Escape_cancels_and_a_text_the_type_does_not_allow_stays_open_with_a_message()
    {
        (MainWindow window, _, ObjectEntryViewModel entry) = await OpenAndSelectAsync();
        FieldView field = Field(window, "DefaultValueField");
        TextBox box = field.FindControl<TextBox>("EditBox")!;
        TextBlock error = field.FindControl<TextBlock>("ErrorLabel")!;
        Begin(field);

        box.Text = "70000";
        Press(window, Key.Enter);

        box.IsEffectivelyVisible.Should().BeTrue("the text box stays open");
        error.IsEffectivelyVisible.Should().BeTrue();
        error.Text.Should().Be("The value does not fit the data type. Allowed: 0 … 65535.");
        entry.DefaultValue.Should().Be("0");

        Press(window, Key.Escape);

        box.IsEffectivelyVisible.Should().BeFalse();
        error.IsEffectivelyVisible.Should().BeFalse();
        entry.DefaultValue.Should().Be("0");
        field.FindControl<SelectableTextBlock>("ValueText")!.Text.Should().Be("0");
    }

    [AvaloniaFact]
    public async Task Enter_on_the_pencil_and_F2_start_editing()
    {
        (MainWindow window, MainWindowViewModel viewModel, ObjectEntryViewModel entry) = await OpenAndSelectAsync();
        FieldView field = Field(window, "LowLimitField");

        // Enter on the focused edit button.
        Button button = field.FindControl<Button>("EditButton")!;
        button.Focus();
        Press(window, Key.Enter);
        entry.LowLimitField.IsEditing.Should().BeTrue();
        Press(window, Key.Escape);

        // F2 with the focus in the tree: the selected object's default value.
        window.FindControl<TreeView>("ObjectTree")!.Focus();
        Press(window, Key.F2);

        entry.DefaultValueField.IsEditing.Should().BeTrue();
        Field(window, "DefaultValueField").FindControl<TextBox>("EditBox")!.IsFocused.Should().BeTrue();
        viewModel.ActiveDocument!.History.CanUndo.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task The_name_the_access_type_and_the_pdo_mapping_are_edited_in_the_same_panel()
    {
        (MainWindow window, _, ObjectEntryViewModel entry) = await OpenAndSelectAsync();
        window.FindControl<WrapPanel>("FlagEditors")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<Border>("AccessChip")!.IsEffectivelyVisible.Should().BeFalse("the choice box takes its place");

        FieldView name = Field(window, "NameField");
        Begin(name);
        name.FindControl<TextBox>("EditBox")!.Text = "Heartbeat";
        Press(window, Key.Enter);
        entry.Name.Should().Be("Heartbeat");
        name.FindControl<SelectableTextBlock>("ValueText")!.Text.Should().Be("Heartbeat");
        window.FindControl<TreeView>("ObjectTree")!.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)
            .Should().Contain("Heartbeat").And.NotContain("Producer Heartbeat Time", "the tree shows the new name");

        ComboBox access = window.FindControl<ComboBox>("AccessChoice")!;
        access.SelectedItem.Should().Be("rw");
        access.SelectedItem = "ro";
        Dispatcher.UIThread.RunJobs();
        entry.Access.Should().Be("ro");

        CheckBox pdo = window.FindControl<CheckBox>("PdoChoice")!;
        pdo.IsChecked.Should().BeFalse();
        pdo.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        entry.PdoMapping.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task The_table_row_shows_the_edited_values()
    {
        (MainWindow window, MainWindowViewModel viewModel, ObjectEntryViewModel entry) = await OpenAndSelectAsync();
        viewModel.ActiveDocument!.IsTableView = true;
        Dispatcher.UIThread.RunJobs();

        entry.DefaultValueField.BeginEdit();
        entry.DefaultValueField.EditText = "0x1F4";
        entry.DefaultValueField.Commit();
        Dispatcher.UIThread.RunJobs();

        window.FindControl<ListBox>("ObjectRows")!.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)
            .Should().Contain("0x1F4");
    }

    [AvaloniaFact]
    public async Task An_opened_xdd_can_be_edited_in_the_panel()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("roundtrip/crlf.xdd"));
        viewModel.ActiveDocument!.GoTo(viewModel.ActiveDocument.Entries.First(e => !e.IsSubObject && e.Children.Count == 0)).Should().BeTrue();
        Dispatcher.UIThread.RunJobs();

        window.FindControl<WrapPanel>("FlagEditors")!.IsEffectivelyVisible.Should().BeTrue();
        AssertSaveButton(window, enabled: false);

        Press(window, Key.F2);

        viewModel.ActiveDocument.SelectedEntry!.IsEditing.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task A_change_of_an_XDC_enables_saving()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("roundtrip/crlf.xdc"));
        Dispatcher.UIThread.RunJobs();
        viewModel.ActiveDocument!.GoTo(0x1017, null).Should().BeTrue();
        ObjectFieldViewModel value = viewModel.ActiveDocument.SelectedEntry!.ValueField;

        value.BeginEdit();
        value.EditText = "700";
        value.Commit().Should().BeTrue();
        Dispatcher.UIThread.RunJobs();

        AssertSaveButton(window, enabled: true);
    }

    [AvaloniaFact]
    public async Task The_tab_shows_a_mark_while_the_document_has_unsaved_changes()
    {
        (MainWindow window, MainWindowViewModel viewModel, ObjectEntryViewModel entry) = await OpenAndSelectAsync();
        Ellipse[] Marks() => [.. window.FindControl<ListBox>("DocumentTabs")!.GetVisualDescendants().OfType<Ellipse>().Where(e => e.Name == "ModifiedDot")];
        Marks().Should().ContainSingle().Which.IsEffectivelyVisible.Should().BeFalse();
        AssertSaveButton(window, enabled: false);

        entry.DefaultValueField.BeginEdit();
        entry.DefaultValueField.EditText = "5";
        entry.DefaultValueField.Commit();
        Dispatcher.UIThread.RunJobs();

        Marks().Single().IsEffectivelyVisible.Should().BeTrue();
        AssertSaveButton(window, enabled: true);
        window.Title.Should().Be("● sample-device.eds – EdsDcf Studio");

        viewModel.ActiveDocument!.Undo();
        Dispatcher.UIThread.RunJobs();

        Marks().Single().IsEffectivelyVisible.Should().BeFalse("back at what is on disk");
        AssertSaveButton(window, enabled: false);
        window.Title.Should().Be("sample-device.eds – EdsDcf Studio");
    }

    [AvaloniaFact]
    public async Task A_new_document_keeps_its_own_mark()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        viewModel.NewCommand.Execute(null);
        viewModel.NewDevice.VendorName = "Test Vendor";
        viewModel.NewDevice.CreateCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        viewModel.ActiveDocument!.GoTo(0x1000, null);
        viewModel.ActiveDocument.SelectedEntry!.NameField.BeginEdit();
        viewModel.ActiveDocument.SelectedEntry.NameField.EditText = "Device type";
        viewModel.ActiveDocument.SelectedEntry.NameField.Commit();
        Dispatcher.UIThread.RunJobs();

        window.FindControl<Border>("UnsavedBadge")!.IsVisible.Should().BeTrue();
        window.FindControl<ListBox>("DocumentTabs")!.GetVisualDescendants().OfType<Ellipse>().Where(e => e.Name == "ModifiedDot")
            .Should().OnlyContain(e => !e.IsEffectivelyVisible, "one mark is enough");
        await Task.CompletedTask;
    }

    [AvaloniaFact]
    public async Task Ctrl_Z_undoes_and_Ctrl_Y_and_Ctrl_Shift_Z_redo()
    {
        (MainWindow window, MainWindowViewModel viewModel, ObjectEntryViewModel entry) = await OpenAndSelectAsync();
        entry.DefaultValueField.BeginEdit();
        entry.DefaultValueField.EditText = "5";
        entry.DefaultValueField.Commit();
        Dispatcher.UIThread.RunJobs();
        window.FindControl<Button>("UndoButton")!.Command!.CanExecute(null).Should().BeTrue();
        window.FindControl<Button>("RedoButton")!.Command!.CanExecute(null).Should().BeFalse();

        Press(window, Key.Z, RawInputModifiers.Control);

        entry.DefaultValue.Should().Be("0");
        viewModel.ActiveDocument!.IsModified.Should().BeFalse();
        window.FindControl<Button>("RedoButton")!.Command!.CanExecute(null).Should().BeTrue();

        Press(window, Key.Y, RawInputModifiers.Control);
        entry.DefaultValue.Should().Be("5");

        Press(window, Key.Z, RawInputModifiers.Control);
        entry.DefaultValue.Should().Be("0");

        Press(window, Key.Z, RawInputModifiers.Control | RawInputModifiers.Shift);
        entry.DefaultValue.Should().Be("5");
    }

    [AvaloniaFact]
    public async Task While_a_text_box_has_the_focus_its_own_undo_wins_and_the_document_is_left_alone()
    {
        (MainWindow window, MainWindowViewModel viewModel, ObjectEntryViewModel entry) = await OpenAndSelectAsync();
        entry.DefaultValueField.BeginEdit();
        entry.DefaultValueField.EditText = "5";
        entry.DefaultValueField.Commit();
        Dispatcher.UIThread.RunJobs();
        TextBox search = window.FindControl<TextBox>("SearchBox")!;
        search.Focus();
        Dispatcher.UIThread.RunJobs();
        window.FocusManager!.GetFocusedElement().Should().BeSameAs(search);

        Press(window, Key.Z, RawInputModifiers.Control);

        viewModel.ActiveDocument!.History.CanUndo.Should().BeTrue("the search box has the focus");
        entry.DefaultValue.Should().Be("5");

        // Through the command as well (palette and menu entries run it): the hook sees the same focus.
        viewModel.UndoCommand.Execute(null);
        entry.DefaultValue.Should().Be("5");

        Field(window, "LowLimitField").FindControl<Button>("EditButton")!.Focus();
        Dispatcher.UIThread.RunJobs();
        window.FocusManager!.GetFocusedElement().Should().NotBeSameAs(search);
        Press(window, Key.Z, RawInputModifiers.Control);
        entry.DefaultValue.Should().Be("0");
    }

    [AvaloniaFact]
    public async Task Typing_in_the_edit_box_is_not_taken_over_by_the_documents_undo()
    {
        (MainWindow window, MainWindowViewModel viewModel, ObjectEntryViewModel entry) = await OpenAndSelectAsync();
        entry.NameField.BeginEdit();
        entry.NameField.EditText = "Heartbeat";
        entry.NameField.Commit();
        Dispatcher.UIThread.RunJobs();
        FieldView field = Field(window, "DefaultValueField");
        Begin(field);
        TextBox box = field.FindControl<TextBox>("EditBox")!;

        Press(window, Key.Z, RawInputModifiers.Control);

        viewModel.ActiveDocument!.History.CanUndo.Should().BeTrue();
        entry.Name.Should().Be("Heartbeat");
        box.IsEffectivelyVisible.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Closing_the_window_with_unsaved_changes_asks_and_a_no_keeps_the_window()
    {
        (MainWindow window, MainWindowViewModel viewModel, ObjectEntryViewModel entry) = await OpenAndSelectAsync();
        entry.DefaultValueField.BeginEdit();
        entry.DefaultValueField.EditText = "5";
        entry.DefaultValueField.Commit();
        _confirmation.Answer = false;

        window.Close();
        Dispatcher.UIThread.RunJobs();

        _confirmation.Asked.Should().Equal("sample-device.eds");
        window.IsVisible.Should().BeTrue();
        viewModel.Documents.Should().HaveCount(1);

        _confirmation.Answer = true;
        window.Close();
        Dispatcher.UIThread.RunJobs();

        _confirmation.Asked.Should().HaveCount(2);
        window.IsVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Closing_the_window_asks_about_an_object_that_is_being_typed()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        viewModel.ActiveDocument!.BeginAddObject();
        viewModel.ActiveDocument.StructureForm!.Name = "Pressure feedback";
        _confirmation.Answer = false;

        window.Close();
        Dispatcher.UIThread.RunJobs();

        _confirmation.Asked.Should().Equal("sample-device.eds");
        window.IsVisible.Should().BeTrue();
        viewModel.ActiveDocument.StructureForm!.Name.Should().Be("Pressure feedback");
    }

    [AvaloniaFact]
    public async Task A_window_a_test_leaves_open_is_closed_even_with_unsaved_changes()
    {
        (MainWindow window, _, ObjectEntryViewModel entry) = await OpenAndSelectAsync();
        entry.DefaultValueField.BeginEdit();
        entry.DefaultValueField.EditText = "5";
        entry.DefaultValueField.Commit();
        _confirmation.Answer = false;

        CloseWindowsAttribute.CloseAll();

        _confirmation.Asked.Should().BeEmpty();
        window.IsVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Closing_the_window_without_changes_asks_nothing()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));

        window.Close();
        Dispatcher.UIThread.RunJobs();

        _confirmation.Asked.Should().BeEmpty();
        window.IsVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task A_selection_in_a_value_does_not_stay_on_the_text_that_replaces_it()
    {
        (MainWindow window, MainWindowViewModel viewModel, ObjectEntryViewModel entry) = await OpenAndSelectAsync();
        FieldView field = Field(window, "DefaultValueField");
        SelectableTextBlock value = field.FindControl<SelectableTextBlock>("ValueText")!;

        // What a double click on the value does on its way to opening the editor.
        value.SelectAll();
        value.SelectedText.Should().NotBeEmpty();
        Begin(field);
        value.SelectedText.Should().BeEmpty("the editor has taken the value's place");
        entry.DefaultValueField.EditText = "0x1234";
        entry.DefaultValueField.Commit().Should().BeTrue();
        Dispatcher.UIThread.RunJobs();

        value.Text.Should().Be("0x1234");
        value.SelectedText.Should().BeEmpty();

        // A selection made for copying does not move on to the next object either.
        value.SelectAll();
        viewModel.ActiveDocument!.GoTo(0x1000, null).Should().BeTrue();
        Dispatcher.UIThread.RunJobs();

        value.Text.Should().NotBe("0x1234");
        value.SelectedText.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task Selected_text_is_drawn_in_the_colours_made_for_it()
    {
        (MainWindow window, _, _) = await OpenAndSelectAsync();
        SelectableTextBlock value = Field(window, "DefaultValueField").FindControl<SelectableTextBlock>("ValueText")!;

        window.TryFindResource("StudioAccentBrush", window.ActualThemeVariant, out object? accent).Should().BeTrue();
        window.TryFindResource("StudioOnAccentBrush", window.ActualThemeVariant, out object? onAccent).Should().BeTrue();
        value.SelectionBrush.Should().BeSameAs(accent);
        value.SelectionForegroundBrush.Should().BeSameAs(onAccent);
    }

    [AvaloniaFact]
    public async Task Selected_text_in_a_text_box_is_drawn_in_the_colours_made_for_it()
    {
        (MainWindow window, _, _) = await OpenAndSelectAsync();
        Begin(Field(window, "DefaultValueField"));
        Dispatcher.UIThread.RunJobs();

        window.TryFindResource("StudioAccentBrush", window.ActualThemeVariant, out object? accent).Should().BeTrue();
        window.TryFindResource("StudioOnAccentBrush", window.ActualThemeVariant, out object? onAccent).Should().BeTrue();
        TextBox[] boxes = [.. window.GetVisualDescendants().OfType<TextBox>()];
        boxes.Select(box => box.Name).Should().Contain(["EditBox", "SearchBox"]);
        boxes.Should().AllSatisfy(box =>
        {
            box.SelectionBrush.Should().BeSameAs(accent, "{0} marks text with the accent", box.Name);
            box.SelectionForegroundBrush.Should().BeSameAs(onAccent, "{0} writes marked text in the colour for the accent", box.Name);
        });
    }
}

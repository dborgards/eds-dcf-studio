using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace EdsDcfStudio.App.Tests;

public sealed class MainMenuTests : IDisposable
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

    private (MainWindowViewModel ViewModel, ILocalizer Localizer) Create()
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_settingsDirectory, "settings.json"))
            .BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");
        return (viewModel, services.GetRequiredService<ILocalizer>());
    }

    private static string TestFile(string fileName) => Path.Join(AppContext.BaseDirectory, "TestData", fileName);

    private static NativeMenuItem Top(MainMenu menu, string header)
        => menu.Menu.Items.OfType<NativeMenuItem>().Single(i => i.Header == header);

    private static NativeMenuItem Item(NativeMenuItem parent, string header)
        => parent.Menu!.Items.OfType<NativeMenuItem>().Single(i => i.Header == header);

    // What the platform's menu does when the user chooses an entry; Avalonia offers it through an
    // explicit interface implementation only.
    private static void Click(NativeMenuItem item)
        => typeof(NativeMenuItem).Assembly.GetType("Avalonia.Controls.INativeMenuItemExporterEventsImplBridge")!
            .GetMethod("RaiseClicked")!.Invoke(item, null);

    private static MainMenu Build(MainWindowViewModel viewModel, ILocalizer localizer)
        => new(viewModel, localizer, KeyModifiers.Meta);

    [AvaloniaFact]
    public void The_menu_has_File_Edit_View_and_Go_with_their_entries()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        MainMenu menu = Build(viewModel, localizer);

        menu.Menu.Items.OfType<NativeMenuItem>().Select(i => i.Header).Should().Equal("File", "Edit", "View", "Go");
        Top(menu, "Edit").Menu!.Items.OfType<NativeMenuItem>().Select(i => i.Header).Should().Equal("Undo", "Redo", "-", "Edit Value", "-", "Copy objects", "Paste objects", "Find and replace…", "-", "Add object…", "Add sub-object…", "Insert objects…", "Save selection as object group…", "Duplicate…", "Move…", "Expand into single sub-objects", "Remove");
        Top(menu, "File").Menu!.Items.Select(i => i is NativeMenuItemSeparator ? "-" : ((NativeMenuItem)i).Header)
            .Should().Equal("New…", "New from this device…", "Open for review…", "Open…", "Open Recent", "-", "Save", "Save As…", "-", "Compare with another file…", "Compare PDOs with DBC file…", "Create DCF…", "Migrate configuration to another version…", "Convert…", "-", "Export", "-", "Close document");
        Item(Top(menu, "File"), "Export").Menu!.Items.Select(i => i is NativeMenuItemSeparator ? "-" : ((NativeMenuItem)i).Header)
            .Should().Equal("Export report…", "Export object dictionary…", "Export PDO table…", "Export PDOs as DBC…", "Export safety parameters…", "Export conversion report…", "Device report…", "Supplier acceptance report…", "CAN-ID table…", "Device archive (JSON)…", "-", "Export folder report…", "Export network as DBC…", "Export comparison report…", "Export migration report…", "Export migration overview…");
        Top(menu, "View").Menu!.Items.Select(i => i is NativeMenuItemSeparator ? "-" : ((NativeMenuItem)i).Header)
            .Should().Equal("Documents", "Folder validation", "Compare", "Migration", "-", "Tree", "Table", "-", "Overview", "PDOs", "SRDOs", "CAN-IDs", "Profile", "Node-IDs", "Target systems", "Source", "-", "Search objects and functions", "Filter the object list", "-", "Zoom in", "Zoom out", "Actual size", "-", "Theme", "Language");
        Top(menu, "Go").Menu!.Items.Select(i => i is NativeMenuItemSeparator ? "-" : ((NativeMenuItem)i).Header)
            .Should().Equal("Next Issue", "Previous Issue", "-", "Validate", "Validate folder…");
    }

    [AvaloniaFact]
    public async Task The_SRDO_entry_is_there_for_a_device_that_has_them()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        MainMenu menu = Build(viewModel, localizer);
        NativeMenuItem srdos = Item(Top(menu, "View"), "SRDOs");
        Click(srdos);
        (srdos.IsEnabled, srdos.IsChecked).Should().Be((false, false));

        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        srdos.IsEnabled.Should().BeFalse();

        await viewModel.OpenFileAsync(TestFile("safety-encoder.eds"));
        (srdos.IsEnabled, srdos.IsChecked).Should().Be((true, false));
        Click(srdos);
        viewModel.ActiveDocument!.ShowSrdos.Should().BeTrue();
        srdos.IsChecked.Should().BeTrue();
    }

    [AvaloniaFact]
    public void The_zoom_entries_run_the_zoom_commands_and_follow_the_range()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        NativeMenuItem view = Top(Build(viewModel, localizer), "View");
        NativeMenuItem larger = Item(view, "Zoom in");
        NativeMenuItem smaller = Item(view, "Zoom out");
        NativeMenuItem actual = Item(view, "Actual size");

        larger.Command.Should().BeSameAs(viewModel.Settings.ZoomInCommand);
        smaller.Command.Should().BeSameAs(viewModel.Settings.ZoomOutCommand);
        actual.Command.Should().BeSameAs(viewModel.Settings.ResetZoomCommand);
        larger.Gesture.Should().Be(new KeyGesture(Key.OemPlus, KeyModifiers.Meta));
        smaller.Gesture.Should().Be(new KeyGesture(Key.OemMinus, KeyModifiers.Meta));
        actual.Gesture.Should().Be(new KeyGesture(Key.D0, KeyModifiers.Meta));

        viewModel.Settings.ZoomPercent = 200;

        larger.Command!.CanExecute(null).Should().BeFalse();
        smaller.Command!.CanExecute(null).Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task The_convert_entry_names_the_counterpart_of_the_document_in_front()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        MainMenu menu = Build(viewModel, localizer);
        NativeMenuItem file = Top(menu, "File");

        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        Item(file, "Convert to XDD…").Command.Should().BeSameAs(viewModel.ConvertFormatCommand);

        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        Item(file, "Convert to XDC…").Command.Should().NotBeNull();
    }

    [AvaloniaFact]
    public void Entries_run_the_commands_of_the_view_model_with_the_shortcuts_of_the_window()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        MainMenu menu = Build(viewModel, localizer);
        NativeMenuItem file = Top(menu, "File");
        NativeMenuItem view = Top(menu, "View");
        NativeMenuItem go = Top(menu, "Go");

        Item(file, "New…").Command.Should().BeSameAs(viewModel.NewCommand);
        Item(file, "New from this device…").Command.Should().BeSameAs(viewModel.NewFromDeviceCommand);
        Item(file, "Open…").Command.Should().BeSameAs(viewModel.OpenCommand);
        Item(file, "Open for review…").Command.Should().BeSameAs(viewModel.OpenReviewCommand);
        Item(file, "Save").Command.Should().BeSameAs(viewModel.SaveCommand);
        Item(file, "Save As…").Command.Should().BeSameAs(viewModel.SaveAsCommand);
        Item(file, "Create DCF…").Command.Should().BeSameAs(viewModel.CreateDcfCommand);
        Item(file, "Convert…").Command.Should().BeSameAs(viewModel.ConvertFormatCommand);
        Item(Item(file, "Export"), "Export report…").Command.Should().BeSameAs(viewModel.ExportReportCommand);
        Item(file, "Close document").Command.Should().BeSameAs(viewModel.CloseDocumentCommand);
        Item(view, "Search objects and functions").Command.Should().BeSameAs(viewModel.OpenPaletteCommand);
        Item(view, "Filter the object list").Command.Should().BeSameAs(viewModel.FocusSearchCommand);
        Item(go, "Next Issue").Command.Should().BeSameAs(viewModel.NextFindingCommand);
        Item(go, "Previous Issue").Command.Should().BeSameAs(viewModel.PreviousFindingCommand);
        Item(go, "Validate").Command.Should().BeSameAs(viewModel.ValidateCommand);

        Item(file, "New…").Gesture.Should().Be(new KeyGesture(Key.N, KeyModifiers.Meta));
        Item(file, "Open…").Gesture.Should().Be(new KeyGesture(Key.O, KeyModifiers.Meta));
        Item(file, "Save").Gesture.Should().Be(new KeyGesture(Key.S, KeyModifiers.Meta));
        Item(file, "Save As…").Gesture.Should().Be(new KeyGesture(Key.S, KeyModifiers.Meta | KeyModifiers.Shift));
        Item(file, "Close document").Gesture.Should().Be(new KeyGesture(Key.W, KeyModifiers.Meta));
        Item(view, "Search objects and functions").Gesture.Should().Be(new KeyGesture(Key.K, KeyModifiers.Meta));
        Item(view, "Filter the object list").Gesture.Should().Be(new KeyGesture(Key.F, KeyModifiers.Meta));
        Item(go, "Next Issue").Gesture.Should().Be(new KeyGesture(Key.F8));
        Item(go, "Previous Issue").Gesture.Should().Be(new KeyGesture(Key.F8, KeyModifiers.Shift));
    }

    [AvaloniaFact]
    public void The_folder_entries_run_the_commands_for_folders()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        MainMenu menu = Build(viewModel, localizer);

        Item(Item(Top(menu, "File"), "Export"), "Export folder report…").Command.Should().BeSameAs(viewModel.ExportFolderReportCommand);
        Item(Item(Top(menu, "File"), "Export"), "Export comparison report…").Command.Should().BeSameAs(viewModel.ExportCompareReportCommand);
        Item(Item(Top(menu, "File"), "Export"), "Export migration report…").Command.Should().BeSameAs(viewModel.ExportMigrationReportCommand);
        Item(Top(menu, "File"), "Migrate configuration to another version…").Command.Should().BeSameAs(viewModel.MigrateDcfCommand);
        Item(Top(menu, "Go"), "Validate folder…").Command.Should().BeSameAs(viewModel.ValidateFolderCommand);
        Item(Item(Top(menu, "File"), "Export"), "Export folder report…").Command!.CanExecute(null).Should().BeFalse("there is no summary yet");
    }

    [AvaloniaFact]
    public void The_view_entries_switch_the_view_with_Cmd_1_to_Cmd_4()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        MainMenu menu = Build(viewModel, localizer);
        NativeMenuItem view = Top(menu, "View");
        NativeMenuItem documents = Item(view, "Documents");
        NativeMenuItem folder = Item(view, "Folder validation");

        documents.Command.Should().BeSameAs(viewModel.SwitchViewCommand);
        folder.Command.Should().BeSameAs(viewModel.SwitchViewCommand);
        documents.CommandParameter.Should().Be(ShellView.Documents);
        folder.CommandParameter.Should().Be(ShellView.Folder);
        Item(view, "Compare").Command.Should().BeSameAs(viewModel.SwitchViewCommand);
        Item(view, "Compare").CommandParameter.Should().Be(ShellView.Compare);
        Item(view, "Compare").Gesture.Should().Be(new KeyGesture(Key.D3, KeyModifiers.Meta));
        Item(view, "Migration").CommandParameter.Should().Be(ShellView.Migration);
        Item(view, "Migration").Gesture.Should().Be(new KeyGesture(Key.D4, KeyModifiers.Meta));
        documents.Gesture.Should().Be(new KeyGesture(Key.D1, KeyModifiers.Meta));
        folder.Gesture.Should().Be(new KeyGesture(Key.D2, KeyModifiers.Meta));

        folder.Command!.Execute(folder.CommandParameter);

        viewModel.ActiveView.Should().Be(ShellView.Folder);

        documents.Command!.Execute(documents.CommandParameter);

        viewModel.ActiveView.Should().Be(ShellView.Documents);
    }

    [AvaloniaFact]
    public async Task An_entry_can_run_when_its_command_can()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        MainMenu menu = Build(viewModel, localizer);
        NativeMenuItem save = Item(Top(menu, "File"), "Save");
        NativeMenuItem validate = Item(Top(menu, "Go"), "Validate");

        save.Command!.CanExecute(null).Should().BeFalse();
        validate.Command!.CanExecute(null).Should().BeFalse();

        // A command is the only thing that decides: the menu adds no state of its own.
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));

        validate.Command.CanExecute(null).Should().BeTrue();
        save.Command.CanExecute(null).Should().BeFalse("a file that was opened and not changed has nothing to save");
    }

    [AvaloniaFact]
    public async Task Create_DCF_is_enabled_for_an_EDS_and_not_for_a_DCF()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        MainMenu menu = Build(viewModel, localizer);
        NativeMenuItem create = Item(Top(menu, "File"), "Create DCF…");
        create.Command!.CanExecute(null).Should().BeFalse();

        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        Dispatcher.UIThread.RunJobs();
        create.IsEnabled.Should().BeTrue();

        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        Dispatcher.UIThread.RunJobs();
        create.IsEnabled.Should().BeFalse();
    }

    [AvaloniaFact]
    public void Save_is_disabled_while_the_New_page_covers_an_unsaved_document()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        MainMenu menu = Build(viewModel, localizer);
        NativeMenuItem save = Item(Top(menu, "File"), "Save");
        viewModel.NewCommand.Execute(null);
        viewModel.NewDevice.VendorName = "Test Vendor";
        viewModel.NewDevice.CreateCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        save.IsEnabled.Should().BeTrue();

        viewModel.NewCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        save.IsEnabled.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Tree_and_table_switch_the_document_in_front()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        MainMenu menu = Build(viewModel, localizer);
        NativeMenuItem view = Top(menu, "View");
        NativeMenuItem tree = Item(view, "Tree");
        NativeMenuItem table = Item(view, "Table");

        tree.IsEnabled.Should().BeFalse("no document is open");
        table.IsEnabled.Should().BeFalse();

        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));

        tree.IsEnabled.Should().BeTrue();
        tree.IsChecked.Should().BeTrue();
        table.IsChecked.Should().BeFalse();

        Click(table);
        viewModel.ActiveDocument!.IsTableView.Should().BeTrue();
        table.IsChecked.Should().BeTrue();
        tree.IsChecked.Should().BeFalse();

        // Switched elsewhere (palette, toolbar): the menu follows.
        viewModel.ActiveDocument.IsTableView = false;
        tree.IsChecked.Should().BeTrue();
        table.IsChecked.Should().BeFalse();

        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        viewModel.ActiveDocument.IsTableView = true;
        viewModel.SelectedTab = viewModel.Documents[0];
        table.IsChecked.Should().BeFalse("the first document is shown as a tree");
    }

    [AvaloniaFact]
    public async Task The_views_are_radio_entries_bound_to_the_state_of_the_document_in_front()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        MainMenu menu = Build(viewModel, localizer);
        NativeMenuItem source = Item(Top(menu, "View"), "Source");

        source.ToggleType.Should().Be(MenuItemToggleType.Radio);
        source.IsEnabled.Should().BeFalse("no document is open");

        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        source.IsEnabled.Should().BeTrue();
        source.IsChecked.Should().BeFalse();

        Click(source);
        viewModel.ActiveDocument!.ShowSource.Should().BeTrue();
        source.IsChecked.Should().BeTrue();

        // Switched elsewhere (toolbar, palette): the menu follows.
        viewModel.ActiveDocument.ShowSource = false;
        source.IsChecked.Should().BeFalse();

        // It is the state of one document, not of the window.
        viewModel.ActiveDocument.ShowSource = true;
        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        source.IsChecked.Should().BeFalse();
        viewModel.SelectedTab = viewModel.Documents[0];
        source.IsChecked.Should().BeTrue();

        localizer.SetLanguage("de");
        source.Header.Should().Be("Quelltext");
    }

    [AvaloniaFact]
    public void Theme_and_language_are_chosen_from_the_View_menu()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        MainMenu menu = Build(viewModel, localizer);
        NativeMenuItem themes = Item(Top(menu, "View"), "Theme");
        NativeMenuItem languages = Item(Top(menu, "View"), "Language");

        themes.Menu!.Items.OfType<NativeMenuItem>().Select(i => i.Header).Should().Equal("System", "Light", "Dark");
        languages.Menu!.Items.Should().HaveCount(viewModel.Settings.Languages.Count);
        Item(languages, "English").IsChecked.Should().BeTrue();

        Click(Item(themes, "Dark"));
        viewModel.Settings.SelectedTheme.Preference.Should().Be(EdsDcfStudio.Core.Settings.ThemePreference.Dark);
        Item(themes, "Dark").IsChecked.Should().BeTrue();
        Item(themes, "System").IsChecked.Should().BeFalse();

        Click(Item(languages, "Deutsch"));
        viewModel.Settings.SelectedLanguage.Tag.Should().Be("de");
        NativeMenuItem german = Item(Top(menu, "Ansicht"), "Sprache");
        Item(german, "Deutsch").IsChecked.Should().BeTrue();
        Item(german, "English").IsChecked.Should().BeFalse();
        Item(german, "Systemstandard").Should().NotBeNull();

        // A choice made elsewhere (toolbar, palette) shows in the menu too.
        viewModel.Settings.SelectedTheme = viewModel.Settings.Themes[1];
        Item(Item(Top(menu, "Ansicht"), "Design"), "Hell").IsChecked.Should().BeTrue();
    }

    [AvaloniaFact]
    public void Help_opens_the_About_panel_when_there_is_one()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        int shown = 0;
        var menu = new MainMenu(viewModel, localizer, KeyModifiers.Meta, () => shown++);

        menu.Menu.Items.OfType<NativeMenuItem>().Select(i => i.Header).Should().Equal("File", "Edit", "View", "Go", "Help");
        NativeMenuItem manual = Item(Top(menu, "Help"), "Manual");
        manual.Command.Should().BeSameAs(viewModel.About.OpenManualCommand);
        manual.Gesture.Should().Be(new KeyGesture(Key.F1));
        Click(Item(Top(menu, "Help"), "About EdsDcf Studio"));

        shown.Should().Be(1);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Help_leads_to_new_versions_unless_a_store_updates_the_application(bool fromStore)
    {
        IServiceCollection services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_settingsDirectory, "settings.json"));
        if (fromStore)
        {
            services.RemoveAll<IReleasePageService>();
        }

        MainWindowViewModel viewModel = services.BuildServiceProvider().GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");
        var menu = new MainMenu(viewModel, Localizer.Current, KeyModifiers.Meta, () => { });

        string?[] entries = [.. Top(menu, "Help").Menu!.Items.OfType<NativeMenuItem>().Where(i => i is not NativeMenuItemSeparator).Select(i => i.Header)];

        entries.Should().Equal(fromStore ? ["Manual", "About EdsDcf Studio"] : ["Manual", "Look for a new version", "About EdsDcf Studio"]);
    }

    [AvaloniaFact]
    public void Headers_follow_the_language()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        MainMenu menu = Build(viewModel, localizer);

        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "de");

        menu.Menu.Items.OfType<NativeMenuItem>().Select(i => i.Header).Should().Equal("Datei", "Bearbeiten", "Ansicht", "Gehe zu");
        Item(Top(menu, "Datei"), "Zuletzt geöffnet").Should().NotBeNull();
        Item(Top(menu, "Datei"), "Neu…").Should().NotBeNull();
        Item(Top(menu, "Gehe zu"), "Nächstes Problem").Should().NotBeNull();
    }

    [AvaloniaFact]
    public async Task Open_Recent_lists_the_recent_files_and_is_disabled_while_there_are_none()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        MainMenu menu = Build(viewModel, localizer);
        NativeMenuItem recent = Item(Top(menu, "File"), "Open Recent");

        recent.IsEnabled.Should().BeFalse();
        recent.Menu!.Items.Should().BeEmpty();

        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));

        recent.IsEnabled.Should().BeTrue();
        recent.Menu.Items.OfType<NativeMenuItem>().Select(i => i.Header).Should().Equal("sample-node.dcf", "sample-device.eds");
        recent.Menu.Items.OfType<NativeMenuItem>().Select(i => i.CommandParameter)
            .Should().Equal(viewModel.RecentFiles.Cast<object>());
        recent.Menu.Items.OfType<NativeMenuItem>().Should().OnlyContain(i => ReferenceEquals(i.Command, viewModel.OpenRecentCommand));
    }

    [AvaloniaFact]
    public void The_menu_is_the_menu_bar_on_macOS_and_owns_the_shortcuts_there_and_a_button_elsewhere()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        var other = new MainWindow { DataContext = viewModel };
        var mac = new MainWindow { DataContext = viewModel };

        MainMenu.Attach(other, viewModel, localizer, isMacOS: false);
        MainMenu attached = MainMenu.Attach(mac, viewModel, localizer, isMacOS: true);

        NativeMenu.GetMenu(other).Should().BeNull();
        other.MenuOwnsShortcuts.Should().BeFalse();
        NativeMenu.GetMenu(mac).Should().BeSameAs(attached.Menu);
        mac.MenuOwnsShortcuts.Should().BeTrue();
        other.FindControl<Button>("MenuButton")!.IsVisible.Should().BeTrue();
        mac.FindControl<Button>("MenuButton")!.IsVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task The_menu_button_opens_the_same_entries_in_the_state_they_have_then()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        var window = new MainWindow { DataContext = viewModel };
        MainMenu.Attach(window, viewModel, localizer, isMacOS: false);
        window.Show();
        string file = Path.Join(_settingsDirectory, "my_node.dcf");
        Directory.CreateDirectory(_settingsDirectory);
        File.Copy(TestFile("sample-node.dcf"), file);
        await viewModel.OpenFileAsync(file);
        Button button = window.FindControl<Button>("MenuButton")!;

        MenuItem[] Open()
        {
            button.Flyout!.Hide();
            button.Flyout.ShowAt(button);
            Dispatcher.UIThread.RunJobs();
            return [.. ((MenuFlyout)button.Flyout).Items.OfType<MenuItem>()];
        }

        static MenuItem Child(MenuItem parent, string header) => parent.Items.OfType<MenuItem>().Single(i => (string?)i.Header == header);

        MenuItem[] top = Open();
        top.Select(i => i.Header).Should().Equal("File", "Edit", "View", "Go", "Help");
        MenuItem save = Child(top[0], "Save");
        (save.Command, save.InputGesture!.Key, save.IsEnabled).Should().Be((viewModel.SaveCommand, Key.S, false));
        Child(Child(top[0], "Open Recent"), "my__node.dcf").Command.Should().BeSameAs(viewModel.OpenRecentCommand);
        ToolTip.GetTip(Child(Child(top[0], "Open Recent"), "my__node.dcf")).Should().Be(viewModel.RecentFiles[0].FilePath, "two files can have the same name");
        top[0].Items.OfType<Separator>().Should().NotBeEmpty();
        Child(top[2], "SRDOs").IsEnabled.Should().BeFalse("the file has none");
        Child(top[2], "Overview").IsChecked.Should().BeTrue();

        Child(top[2], "Table").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        viewModel.ActiveDocument!.IsTableView.Should().BeTrue();
        Child(Open()[2], "Table").IsChecked.Should().BeTrue();
        window.Close();
    }

    [AvaloniaFact]
    public void The_window_binds_the_shortcuts_unless_the_menu_owns_them()
    {
        (MainWindowViewModel viewModel, _) = Create();
        var window = new MainWindow { DataContext = viewModel };
        Dispatcher.UIThread.RunJobs();

        KeyGesture[] gestures = [.. window.KeyBindings.Select(b => b.Gesture)];
        gestures.Should().HaveCount(26);
        gestures.Should().Contain(new KeyGesture(Key.F8)).And.Contain(new KeyGesture(Key.F8, KeyModifiers.Shift));
        gestures.Select(g => g.Key).Should().BeEquivalentTo([Key.N, Key.O, Key.S, Key.S, Key.W, Key.Z, Key.Y, Key.Z, Key.F2, Key.K, Key.F, Key.H, Key.D1, Key.D2, Key.D3, Key.D4, Key.F8, Key.F8, Key.F1,
            Key.OemPlus, Key.OemPlus, Key.Add, Key.OemMinus, Key.Subtract, Key.D0, Key.NumPad0]);

        window.MenuOwnsShortcuts = true;
        window.KeyBindings.Should().BeEmpty("the menu's key equivalents carry every one of them, F8 included");

        window.MenuOwnsShortcuts = false;
        window.KeyBindings.Should().HaveCount(26);
    }

    // The menu of macOS says "=" for "Zoom in". A German keyboard has a key that says "+" by itself, and an
    // American one says "+" with Shift: neither press matches the menu, so the window takes it.
    [AvaloniaTheory]
    [InlineData(Key.OemCloseBrackets, false)]
    [InlineData(Key.OemPlus, true)]
    public void Where_the_menu_owns_the_shortcuts_a_plus_the_menu_does_not_match_still_zooms_in(Key key, bool shift)
    {
        (MainWindowViewModel viewModel, _) = Create();
        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        KeyModifiers command = MainMenu.PlatformCommandModifier();
        KeyModifiers modifiers = shift ? command | KeyModifiers.Shift : command;

        window.MenuOwnsShortcuts = true;

        window.KeyPress(key, (RawInputModifiers)modifiers, PhysicalKey.None, "+");
        viewModel.Settings.ZoomPercent.Should().Be(110);

        window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, "+");
        window.KeyPress(key, (RawInputModifiers)modifiers, PhysicalKey.None, "=");
        viewModel.Settings.ZoomPercent.Should().Be(110, "a plus without the modifier is typing, and \"=\" is the menu's");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Undo_and_Redo_run_the_commands_with_the_shortcuts_and_say_what_they_take_back()
    {
        (MainWindowViewModel viewModel, ILocalizer localizer) = Create();
        MainMenu menu = Build(viewModel, localizer);
        NativeMenuItem undo = Item(Top(menu, "Edit"), "Undo");
        NativeMenuItem redo = Item(Top(menu, "Edit"), "Redo");

        undo.Command.Should().BeSameAs(viewModel.UndoCommand);
        redo.Command.Should().BeSameAs(viewModel.RedoCommand);
        undo.Gesture.Should().Be(new KeyGesture(Key.Z, KeyModifiers.Meta));
        redo.Gesture.Should().Be(new KeyGesture(Key.Z, KeyModifiers.Meta | KeyModifiers.Shift));
        undo.Command!.CanExecute(null).Should().BeFalse("no document is open");

        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        viewModel.ActiveDocument!.GoTo(0x1017, null);
        viewModel.ActiveDocument.SelectedEntry!.DefaultValueField.BeginEdit();
        viewModel.ActiveDocument.SelectedEntry.DefaultValueField.EditText = "500";
        viewModel.ActiveDocument.SelectedEntry.DefaultValueField.Commit();

        undo.Command.CanExecute(null).Should().BeTrue();
        undo.Header.Should().Be("Undo: Change DefaultValue of 0x1017");
        redo.Command!.CanExecute(null).Should().BeFalse();

        undo.Command.Execute(null);

        redo.Command.CanExecute(null).Should().BeTrue();
        redo.Header.Should().Be("Redo: Change DefaultValue of 0x1017");
        undo.Header.Should().Be("Undo");

        localizer.SetLanguage("de");
        undo.Header.Should().Be("Rückgängig");
        redo.Header.Should().Be("Wiederholen: DefaultValue von 0x1017 ändern");
    }
}

using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Views;

/// <summary>
/// The main window's native menu: the menu bar on macOS, where every application has one. It
/// offers what the window's key bindings and the command palette offer already, bound to the same
/// commands of <see cref="MainWindowViewModel"/>, so that an entry is enabled exactly when its
/// command can run. Texts come from the <see cref="ILocalizer"/> and follow the language.
/// </summary>
/// <remarks>
/// Building the menu works on every platform, which keeps it testable; <see cref="Attach"/>
/// decides whether the window shows it. Where the menu is shown, its key equivalents own the
/// shortcuts: the window must not bind the same gestures a second time.
/// </remarks>
internal sealed class MainMenu
{
    private readonly MainWindowViewModel _viewModel;
    private readonly ILocalizer _localizer;
    private readonly KeyModifiers _command;
    private readonly List<(NativeMenuItem Item, Func<ILocalizer, string> Header)> _headers = [];
    private readonly NativeMenuItem _openRecent;
    private readonly NativeMenuItem _tree;
    private readonly NativeMenuItem _table;
    private readonly NativeMenuItem _source;
    private readonly NativeMenuItem _pdos;
    private readonly NativeMenuItem _srdos;
    private readonly NativeMenuItem _profile;
    private readonly NativeMenuItem _nodeIds;
    private readonly List<(NativeMenuItem Item, ThemeOptionViewModel Option)> _themes = [];
    private readonly List<(NativeMenuItem Item, LanguageOptionViewModel Option)> _languages = [];
    private DocumentViewModel? _observedDocument;

    /// <summary>Builds the menu for <paramref name="viewModel"/>.</summary>
    /// <param name="viewModel">The view model whose commands the entries run.</param>
    /// <param name="localizer">Supplies the headers and tells when to look them up again.</param>
    /// <param name="commandModifier">The platform's command key, for the entries' key equivalents.</param>
    /// <param name="showAbout">Opens the About panel; without it the Help menu is left out.</param>
    public MainMenu(MainWindowViewModel viewModel, ILocalizer localizer, KeyModifiers commandModifier, Action? showAbout = null)
    {
        _viewModel = viewModel;
        _localizer = localizer;
        _command = commandModifier;

        _openRecent = new NativeMenuItem { Menu = [] };
        _tree = new NativeMenuItem { ToggleType = MenuItemToggleType.Radio };
        _tree.Click += (_, _) => SetTableView(false);
        _table = new NativeMenuItem { ToggleType = MenuItemToggleType.Radio };
        _table.Click += (_, _) => SetTableView(true);
        _source = new NativeMenuItem { ToggleType = MenuItemToggleType.CheckBox };
        _source.Click += (_, _) => ToggleSource();
        _pdos = new NativeMenuItem { ToggleType = MenuItemToggleType.CheckBox };
        _pdos.Click += (_, _) => TogglePdos();
        _srdos = new NativeMenuItem { ToggleType = MenuItemToggleType.CheckBox };
        _srdos.Click += (_, _) => ToggleSrdos();
        _profile = new NativeMenuItem { ToggleType = MenuItemToggleType.CheckBox };
        _profile.Click += (_, _) => ToggleProfile();
        _nodeIds = new NativeMenuItem { ToggleType = MenuItemToggleType.CheckBox };
        _nodeIds.Click += (_, _) => ToggleNodeIds();

        Menu =
        [
            Submenu("Menu_File",
                Entry("Action_New", viewModel.NewCommand, new KeyGesture(Key.N, _command)),
                Entry("Action_NewFromDevice", viewModel.NewFromDeviceCommand),
                Entry("Review_Open", viewModel.OpenReviewCommand),
                Entry("Action_Open", viewModel.OpenCommand, new KeyGesture(Key.O, _command)),
                Titled(_openRecent, "Menu_OpenRecent"),
                new NativeMenuItemSeparator(),
                Entry("Action_Save", viewModel.SaveCommand, new KeyGesture(Key.S, _command)),
                Entry("Action_SaveAs", viewModel.SaveAsCommand, new KeyGesture(Key.S, _command | KeyModifiers.Shift)),
                Entry("Action_CreateDcf", viewModel.CreateDcfCommand),
                Entry("Action_MigrateDcf", viewModel.MigrateDcfCommand),
                Dynamic(viewModel.ConvertFormatCommand, null, () => viewModel.ConvertText),
                Entry("Action_ExportReport", viewModel.ExportReportCommand),
                Entry("Palette_ExportDictionary", viewModel.ExportDictionaryCommand),
                Entry("Palette_ExportPdoTable", viewModel.ExportPdoTableCommand),
                Entry("Palette_ExportSafetyReport", viewModel.ExportSafetyReportCommand),
                Entry("Palette_ExportConversionReport", viewModel.ExportConversionReportCommand),
                Entry("Palette_ExportFolderReport", viewModel.ExportFolderReportCommand),
                Entry("Palette_ExportCompareReport", viewModel.ExportCompareReportCommand),
                Entry("Palette_ExportMigrationReport", viewModel.ExportMigrationReportCommand),
                Entry("Palette_ExportMigrationOverview", viewModel.ExportMigrationOverviewCommand),
                Entry("Palette_CloseDocument", viewModel.CloseDocumentCommand, new KeyGesture(Key.W, _command))),
            Submenu("Menu_Edit",
                Dynamic(viewModel.UndoCommand, new KeyGesture(Key.Z, _command), () => viewModel.UndoText),
                Dynamic(viewModel.RedoCommand, new KeyGesture(Key.Z, _command | KeyModifiers.Shift), () => viewModel.RedoText),
                new NativeMenuItemSeparator(),
                Entry("Action_EditValue", viewModel.EditSelectedCommand, new KeyGesture(Key.F2)),
                new NativeMenuItemSeparator(),
                // No key equivalents for these two: they would take ⌘C and ⌘V away from the text boxes. The tree and table handle them.
                Entry("Action_CopyObjects", viewModel.CopyObjectsCommand),
                Entry("Action_PasteObjects", viewModel.PasteObjectsCommand),
                Entry("Action_Replace", viewModel.ReplaceCommand, ReplaceGesture(_command)),
                new NativeMenuItemSeparator(),
                Entry("Action_AddObject", viewModel.AddObjectCommand),
                Entry("Action_AddSubObject", viewModel.AddSubObjectCommand),
                Entry("Action_InsertObjects", viewModel.InsertObjectsCommand),
                Entry("Action_SaveObjectGroup", viewModel.SaveObjectGroupCommand),
                Entry("Action_Duplicate", viewModel.DuplicateObjectCommand),
                Entry("Action_Move", viewModel.MoveEntryCommand),
                Entry("Action_ExpandObject", viewModel.ExpandObjectCommand),

                // No key equivalent: ⌘⌫ belongs to the text box that has the focus. The tree and table handle it.
                Entry("Action_Remove", viewModel.RemoveEntryCommand)),
            Submenu("Menu_View",
                Entry("Rail_Documents", viewModel.SwitchViewCommand, new KeyGesture(Key.D1, _command), ShellView.Documents),
                Entry("Rail_Folder", viewModel.SwitchViewCommand, new KeyGesture(Key.D2, _command), ShellView.Folder),
                Entry("Rail_Compare", viewModel.SwitchViewCommand, new KeyGesture(Key.D3, _command), ShellView.Compare),
                Entry("Rail_Migrate", viewModel.SwitchViewCommand, new KeyGesture(Key.D4, _command), ShellView.Migration),
                new NativeMenuItemSeparator(),
                Titled(_tree, "View_Tree"),
                Titled(_table, "View_Table"),
                new NativeMenuItemSeparator(),
                Titled(_source, "View_Source"),
                Titled(_pdos, "View_Pdos"),
                Titled(_srdos, "View_Srdos"),
                Titled(_profile, "View_Profile"),
                Titled(_nodeIds, "View_NodeIds"),
                new NativeMenuItemSeparator(),
                Entry("Palette_Title", viewModel.OpenPaletteCommand, new KeyGesture(Key.K, _command)),
                Entry("Menu_Search", viewModel.FocusSearchCommand, new KeyGesture(Key.F, _command)),
                new NativeMenuItemSeparator(),
                Entry("Zoom_In", viewModel.Settings.ZoomInCommand, new KeyGesture(Key.OemPlus, _command)),
                Entry("Zoom_Out", viewModel.Settings.ZoomOutCommand, new KeyGesture(Key.OemMinus, _command)),
                Entry("Zoom_Reset", viewModel.Settings.ResetZoomCommand, new KeyGesture(Key.D0, _command)),
                new NativeMenuItemSeparator(),
                Submenu("Settings_Theme", [.. viewModel.Settings.Themes.Select(ThemeEntry)]),
                Submenu("Settings_Language", [.. viewModel.Settings.Languages.Select(LanguageEntry)])),
            Submenu("Menu_Go",
                Entry("Menu_NextFinding", viewModel.NextFindingCommand, new KeyGesture(Key.F8)),
                Entry("Menu_PreviousFinding", viewModel.PreviousFindingCommand, new KeyGesture(Key.F8, KeyModifiers.Shift)),
                new NativeMenuItemSeparator(),
                Entry("Action_Validate", viewModel.ValidateCommand),
                Entry("Action_ValidateFolder", viewModel.ValidateFolderCommand)),
        ];

        if (showAbout is not null)
        {
            var about = new NativeMenuItem();
            about.Click += (_, _) => showAbout();
            Menu.Items.Add(Submenu(
                "Menu_Help",
                Entry("Action_OpenManual", viewModel.About.OpenManualCommand, new KeyGesture(Key.F1)),
                new NativeMenuItemSeparator(),
                Titled(about, "Menu_About")));
        }

        RebuildRecentFiles();
        RefreshViewChoice();
        RefreshSettingsChoice();
        Relocalize();

        viewModel.RecentFiles.CollectionChanged += OnRecentFilesChanged;
        viewModel.PropertyChanged += OnViewModelChanged;
        viewModel.Settings.PropertyChanged += (_, _) => RefreshSettingsChoice();
        localizer.LanguageChanged += (_, _) => Relocalize();
    }

    /// <summary>The menu bar: File, Edit, View, Go and, when there is an About panel to open, Help.</summary>
    public NativeMenu Menu { get; }

    /// <summary>The modifier of the platform's shortcuts: Ctrl on Windows and Linux, Cmd on macOS.</summary>
    public static KeyModifiers PlatformCommandModifier()
        => Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control;

    /// <summary>The shortcut of "Find and replace": Ctrl+H, and ⌥⌘F on macOS, where ⌘H hides the application.</summary>
    public static KeyGesture ReplaceGesture(KeyModifiers command)
        => command == KeyModifiers.Meta ? new KeyGesture(Key.F, command | KeyModifiers.Alt) : new KeyGesture(Key.H, command);

    /// <summary>
    /// Gives <paramref name="window"/> the menu where a window menu belongs: on macOS. Elsewhere
    /// nothing changes, and the window keeps its own key bindings.
    /// </summary>
    /// <param name="window">The main window, whose data context is <paramref name="viewModel"/>.</param>
    /// <param name="viewModel">The view model the menu runs commands of.</param>
    /// <param name="localizer">The localizer of the application.</param>
    /// <param name="isMacOS">Whether the application runs on macOS; <see cref="OperatingSystem.IsMacOS"/> in production.</param>
    /// <returns>The menu that was attached, or <see langword="null"/> when none was.</returns>
    public static MainMenu? Attach(MainWindow window, MainWindowViewModel viewModel, ILocalizer localizer, bool isMacOS)
    {
        if (!isMacOS)
        {
            return null;
        }

        var menu = new MainMenu(viewModel, localizer, PlatformCommandModifier(), window.ShowAbout);
        NativeMenu.SetMenu(window, menu.Menu);

        // The menu's key equivalents handle these gestures now; a window binding would run the
        // command a second time.
        window.MenuOwnsShortcuts = true;
        return menu;
    }

    private NativeMenuItem Submenu(string titleKey, params NativeMenuItemBase[] items)
    {
        var menu = new NativeMenu();
        foreach (NativeMenuItemBase item in items)
        {
            menu.Items.Add(item);
        }

        return Titled(new NativeMenuItem { Menu = menu }, titleKey);
    }

    private NativeMenuItem Entry(string headerKey, System.Windows.Input.ICommand command, KeyGesture? gesture = null, object? parameter = null)
        => Titled(new NativeMenuItem { Command = command, CommandParameter = parameter, Gesture = gesture }, headerKey);

    // An entry whose header comes from the view model ("Undo: Change DefaultValue of 0x1017", "Convert to XDD…").
    private NativeMenuItem Dynamic(System.Windows.Input.ICommand command, KeyGesture? gesture, Func<string> header)
    {
        var item = new NativeMenuItem { Command = command, Gesture = gesture };
        _headers.Add((item, _ => header()));
        return item;
    }

    private NativeMenuItem Titled(NativeMenuItem item, string headerKey)
    {
        _headers.Add((item, l => l[headerKey]));
        return item;
    }

    private NativeMenuItem ThemeEntry(ThemeOptionViewModel option)
    {
        var item = new NativeMenuItem { ToggleType = MenuItemToggleType.Radio };
        item.Click += (_, _) =>
        {
            _viewModel.Settings.SelectedTheme = option;
            RefreshSettingsChoice();
        };
        _themes.Add((item, option));
        return Titled(item, option.DisplayNameKey);
    }

    // A language is named in itself and never translated; only "System default" follows the language.
    private NativeMenuItem LanguageEntry(LanguageOptionViewModel option)
    {
        var item = new NativeMenuItem { ToggleType = MenuItemToggleType.Radio };
        item.Click += (_, _) =>
        {
            _viewModel.Settings.SelectedLanguage = option;
            RefreshSettingsChoice();
        };
        _languages.Add((item, option));
        _headers.Add((item, l => option.Tag is null ? l["Language_System"] : option.DisplayName));
        return item;
    }

    private void RefreshSettingsChoice()
    {
        foreach ((NativeMenuItem item, ThemeOptionViewModel option) in _themes)
        {
            item.IsChecked = ReferenceEquals(option, _viewModel.Settings.SelectedTheme);
        }

        foreach ((NativeMenuItem item, LanguageOptionViewModel option) in _languages)
        {
            item.IsChecked = ReferenceEquals(option, _viewModel.Settings.SelectedLanguage);
        }
    }

    private void Relocalize()
    {
        foreach ((NativeMenuItem item, Func<ILocalizer, string> header) in _headers)
        {
            item.Header = header(_localizer);
        }
    }

    private void RebuildRecentFiles()
    {
        NativeMenu menu = _openRecent.Menu!;
        menu.Items.Clear();
        foreach (RecentFileViewModel file in _viewModel.RecentFiles)
        {
            menu.Items.Add(new NativeMenuItem
            {
                Header = file.FileName,
                ToolTip = file.FilePath,
                Command = _viewModel.OpenRecentCommand,
                CommandParameter = file,
            });
        }

        _openRecent.IsEnabled = menu.Items.Count > 0;
    }

    private void OnRecentFilesChanged(object? sender, NotifyCollectionChangedEventArgs e) => RebuildRecentFiles();

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainWindowViewModel.ActiveDocument) or nameof(MainWindowViewModel.ShowDocument))
        {
            RefreshViewChoice();
        }
        else if (e.PropertyName is nameof(MainWindowViewModel.UndoText) or nameof(MainWindowViewModel.RedoText) or nameof(MainWindowViewModel.ConvertText))
        {
            Relocalize();
        }
    }

    // Tree, table and source are properties of the document in front; there is no command for
    // them, the entries set those properties as the toolbar's switches do.
    private void RefreshViewChoice()
    {
        if (!ReferenceEquals(_observedDocument, _viewModel.ActiveDocument))
        {
            if (_observedDocument is not null)
            {
                _observedDocument.PropertyChanged -= OnDocumentChanged;
            }

            _observedDocument = _viewModel.ActiveDocument;
            if (_observedDocument is not null)
            {
                _observedDocument.PropertyChanged += OnDocumentChanged;
            }
        }

        bool enabled = _viewModel.ShowDocument && _observedDocument is not null;
        _tree.IsEnabled = enabled;
        _table.IsEnabled = enabled;
        _source.IsEnabled = enabled;
        _source.IsChecked = enabled && _observedDocument!.ShowSource;
        _pdos.IsEnabled = enabled;
        _pdos.IsChecked = enabled && _observedDocument!.ShowPdos;
        _srdos.IsEnabled = enabled && _observedDocument!.OffersSrdos;
        _srdos.IsChecked = enabled && _observedDocument!.ShowSrdos;
        _profile.IsEnabled = enabled;
        _profile.IsChecked = enabled && _observedDocument!.ShowProfile;
        _nodeIds.IsEnabled = enabled;
        _nodeIds.IsChecked = enabled && _observedDocument!.ShowNodeIds;
        _tree.IsChecked = enabled && !_observedDocument!.IsTableView;
        _table.IsChecked = enabled && _observedDocument!.IsTableView;
    }

    private void OnDocumentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DocumentViewModel.IsTableView) or nameof(DocumentViewModel.ShowSource)
            or nameof(DocumentViewModel.ShowPdos) or nameof(DocumentViewModel.ShowProfile) or nameof(DocumentViewModel.ShowNodeIds)
            or nameof(DocumentViewModel.OffersSrdos))
        {
            RefreshViewChoice();
        }
    }

    private void ToggleSource()
    {
        if (_viewModel is { ShowDocument: true, ActiveDocument: { } document })
        {
            document.ShowSource = !document.ShowSource;
        }

        RefreshViewChoice();
    }

    private void TogglePdos()
    {
        if (_viewModel is { ShowDocument: true, ActiveDocument: { } document })
        {
            document.ShowPdos = !document.ShowPdos;
        }

        RefreshViewChoice();
    }

    private void ToggleSrdos()
    {
        // Enabled only while a document shows that has the view.
        if (_srdos.IsEnabled)
        {
            _observedDocument!.ShowSrdos = !_observedDocument.ShowSrdos;
        }

        RefreshViewChoice();
    }

    private void ToggleProfile()
    {
        if (_viewModel is { ShowDocument: true, ActiveDocument: { } document })
        {
            document.ShowProfile = !document.ShowProfile;
        }

        RefreshViewChoice();
    }

    private void ToggleNodeIds()
    {
        if (_viewModel is { ShowDocument: true, ActiveDocument: { } document })
        {
            document.ShowNodeIds = !document.ShowNodeIds;
        }

        RefreshViewChoice();
    }

    private void SetTableView(bool table)
    {
        if (_viewModel is { ShowDocument: true, ActiveDocument: { } document })
        {
            document.IsTableView = table;
        }

        RefreshViewChoice();
    }
}

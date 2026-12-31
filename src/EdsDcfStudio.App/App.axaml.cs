using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.App.Services;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Core.Diagnostics;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Files;
using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App;

public sealed partial class App : Application
{
    private readonly NativeMenuItem _aboutMenuItem = new();

    // The window menu (macOS only); kept here so that it lives as long as the application.
    private MainMenu? _mainMenu;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

        // macOS puts the application's own menu items at the top of the application menu. Without
        // any, Avalonia fills in "About Avalonia". Other platforms have no such menu and ignore it.
        var menu = new NativeMenu();
        menu.Items.Add(_aboutMenuItem);
        NativeMenu.SetMenu(this, menu);
    }

    /// <summary>Labels the application menu's About entry and lets it open the About panel.</summary>
    internal void ConfigureApplicationMenu(ILocalizer localizer, Action showAbout)
    {
        _aboutMenuItem.Command = new RelayCommand(showAbout);
        _aboutMenuItem.Header = localizer["Menu_About"];
        localizer.LanguageChanged += (_, _) => _aboutMenuItem.Header = localizer["Menu_About"];
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // The Mac App Store variant reaches files outside its container only as the user allows them.
            if (MacSecurityScope.IsSandboxed)
            {
                FileGrants.Current = new FileGrants(Path.GetDirectoryName(JsonSettingsStore.DefaultFilePath)!, new MacSecurityScope());
            }

            ServiceProvider services = ConfigureServices(this, () => desktop.MainWindow, JsonSettingsStore.DefaultFilePath)
                .BuildServiceProvider();
            desktop.Exit += (_, _) => services.Dispose();

            MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
            var mainWindow = new MainWindow { DataContext = viewModel };
            desktop.MainWindow = mainWindow;
            var localizer = services.GetRequiredService<ILocalizer>();
            ConfigureApplicationMenu(localizer, mainWindow.ShowAbout);
            _mainMenu = MainMenu.Attach(mainWindow, viewModel, localizer, OperatingSystem.IsMacOS());

            // The last session comes back first; files passed on the command line ("Open with",
            // file associations on Windows and Linux) are opened after it, the last one in front.
            // "--diff LEFT RIGHT" compares two files instead, for example as a git difftool.
            _ = viewModel.StartAsync(StartupArguments.Parse(desktop.Args ?? []));

            // macOS hands Finder's "open with" and double clicks over as an event, not as arguments.
            if (this.TryGetFeature<IActivatableLifetime>() is { } activatable)
            {
                activatable.Activated += (_, e) => OnActivated(e, viewModel);
            }

            desktop.Exit += (_, _) => viewModel.SaveSession();
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Opens the files of a file activation (macOS: Finder's open-documents event). The view model
    /// queues them behind the session restore and behind an earlier activation.
    /// </summary>
    private static void OnActivated(ActivatedEventArgs e, MainWindowViewModel viewModel)
    {
        if (e is FileActivatedEventArgs { Files: { Count: > 0 } files })
        {
            _ = viewModel.OpenFilesAsync([.. files.Select(file => file.TryGetLocalPath()).OfType<string>()]);
        }
    }

    /// <summary>The running build, for the About panel and a crash report.</summary>
    internal static AppInfo ReadInfo() => AppInfo.FromAssembly(typeof(App).Assembly, uiFramework: typeof(Application).Assembly);

    /// <summary>The composition root: every service the application consists of is wired here.</summary>
    /// <param name="application">The running application, for theme switching.</param>
    /// <param name="mainWindow">Returns the main window, for dialogs; it does not exist yet when this runs.</param>
    /// <param name="settingsFilePath">Where the user's preferences are kept.</param>
    internal static IServiceCollection ConfigureServices(Application application, Func<TopLevel?> mainWindow, string settingsFilePath)
    {
        // XAML reads Localizer.Current, everything else gets the same instance injected.
        var localizer = new Localizer();
        Localizer.Current = localizer;

        var services = new ServiceCollection();
        if (!StoreInstallation.IsCurrent)
        {
            services.AddSingleton<IReleasePageService>(new ReleasePageService(() => mainWindow()?.Launcher));
        }

        return services
            .AddSingleton<ILocalizer>(localizer)
            .AddSingleton<ISettingsStore>(new JsonSettingsStore(settingsFilePath))
            .AddSingleton<IThemeService>(new ThemeService(application))
            .AddSingleton<IFilePickerService>(new FilePickerService(mainWindow, localizer))
            .AddSingleton<IConfirmationService>(new ConfirmationService(mainWindow, localizer))
            .AddSingleton<IClipboardService>(new ClipboardService(mainWindow))
            .AddSingleton<IReportPdf, ReportPdf>()
            .AddSingleton<IManualService>(new ManualService(mainWindow, AppContext.BaseDirectory))
            .AddSingleton<IDeviceDocumentService, DeviceDocumentService>()
            .AddSingleton(ReadInfo())
            .AddSingleton(CrashReportFile.Beside(settingsFilePath))
            .AddSingleton<SettingsViewModel>()
            .AddSingleton<AboutViewModel>()
            .AddSingleton<MainWindowViewModel>();
    }
}

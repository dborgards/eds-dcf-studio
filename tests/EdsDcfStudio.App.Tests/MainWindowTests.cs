using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using EdsDcfStudio.App.Controls;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

public sealed class MainWindowTests : IDisposable
{
    private readonly string _settingsDirectory =
        Path.Combine(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    private string SettingsFile => Path.Combine(_settingsDirectory, "settings.json");

    public void Dispose()
    {
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        if (Directory.Exists(_settingsDirectory))
        {
            Directory.Delete(_settingsDirectory, recursive: true);
        }
    }

    private (MainWindow Window, MainWindowViewModel ViewModel) ShowWindow()
    {
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, SettingsFile).BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");

        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, viewModel);
    }

    private static string TestFile(string fileName) => Path.Combine(AppContext.BaseDirectory, "TestData", fileName);

    private static string? Text(Window window, string name) => window.FindControl<TextBlock>(name)!.Text;

    [AvaloniaFact]
    public void Without_a_document_the_window_offers_to_create_or_open_one()
    {
        (MainWindow window, _) = ShowWindow();

        window.Title.Should().Be("EdsDcf Studio");
        window.Icon.Should().NotBeNull();
        window.FindControl<Image>("BrandMark")!.Source.Should().NotBeNull();
        window.FindControl<Grid>("WelcomePanel")!.IsVisible.Should().BeTrue();
        window.FindControl<Button>("WelcomeNewButton")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<Button>("WelcomeOpenButton")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<TextBox>("SearchBox")!.IsVisible.Should().BeFalse();
        window.FindControl<Button>("SaveButton")!.IsVisible.Should().BeFalse();
        Text(window, "OpenButtonText").Should().Be("Open…");
    }

    [AvaloniaFact]
    public async Task An_opened_file_fills_the_tree_and_the_detail_pane_follows_the_selection()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();

        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        Dispatcher.UIThread.RunJobs();

        window.Title.Should().Be("sample-device.eds – EdsDcf Studio");
        window.FindControl<Grid>("WelcomePanel")!.IsVisible.Should().BeFalse();
        TreeView tree = window.FindControl<TreeView>("ObjectTree")!;
        tree.ItemCount.Should().Be(3);
        window.FindControl<Border>("DetailCard")!.IsVisible.Should().BeFalse();
        window.FindControl<Border>("UnsavedBadge")!.IsVisible.Should().BeFalse();

        tree.SelectedItem = viewModel.Areas[1].Children[0];
        Dispatcher.UIThread.RunJobs();

        viewModel.SelectedEntry!.Name.Should().Be("Valve Setpoint");
        window.FindControl<Border>("DetailCard")!.IsVisible.Should().BeTrue();
        Text(window, "StatusText").Should().Be("sample-device.eds · 7 objects");
    }

    [AvaloniaFact]
    public void New_leads_through_the_specification_page_to_an_unsaved_device()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        NewDeviceView page = window.FindControl<NewDeviceView>("NewDevicePanel")!;
        page.IsVisible.Should().BeFalse();

        window.FindControl<Button>("NewButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        page.IsVisible.Should().BeTrue();
        window.FindControl<Grid>("WelcomePanel")!.IsVisible.Should().BeFalse();
        ListBox templates = page.FindControl<ListBox>("TemplateList")!;
        templates.ItemCount.Should().Be(4);

        templates.SelectedIndex = 3;
        page.FindControl<TextBox>("ProductNameBox")!.Text = "Valve PV-16";
        page.FindControl<Button>("CreateButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        page.IsVisible.Should().BeFalse();
        window.FindControl<Grid>("DocumentPanel")!.IsVisible.Should().BeTrue();
        window.FindControl<Border>("UnsavedBadge")!.IsVisible.Should().BeTrue();
        window.FindControl<Button>("SaveButton")!.IsVisible.Should().BeTrue();
        viewModel.Document!.DeviceInfo.ProductName.Should().Be("Valve PV-16");
        viewModel.Document.ObjectDictionary.Objects.Should().ContainKey(0x6300, "the CiA 408 template was chosen");
    }

    [AvaloniaFact]
    public void The_language_is_chosen_from_a_menu_of_flags_and_switches_at_run_time()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        Button button = window.FindControl<Button>("LanguageButton")!;
        LanguageFlag flag = button.Content.Should().BeOfType<LanguageFlag>().Subject;
        flag.Language.Should().Be("en");

        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "de");
        Dispatcher.UIThread.RunJobs();

        flag.Language.Should().Be("de");
        Text(window, "OpenButtonText").Should().Be("Öffnen…");
        window.FindControl<TextBox>("SearchBox")!.PlaceholderText.Should().Be("Nach Index oder Name suchen");
        Text(window, "StatusText").Should().Be("Bereit");

        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "ja");
        Dispatcher.UIThread.RunJobs();

        Text(window, "OpenButtonText").Should().Be("開く…");

        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages[0];
        Dispatcher.UIThread.RunJobs();

        flag.Language.Should().BeNull("the system entry shows a globe, not a flag");
    }

    [AvaloniaFact]
    public void The_theme_follows_the_system_until_one_is_chosen_and_switches_at_run_time()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        StrokeIcon icon = window.FindControl<Button>("ThemeButton")!.Content.Should().BeOfType<StrokeIcon>().Subject;

        Application.Current!.RequestedThemeVariant.Should().Be(ThemeVariant.Default);
        viewModel.Settings.SelectedTheme.Preference.Should().Be(ThemePreference.System);
        var systemIcon = icon.Data;
        systemIcon.Should().NotBeNull("the button shows the icon of the current choice");

        viewModel.Settings.SelectedTheme = viewModel.Settings.Themes.Single(t => t.Preference == ThemePreference.Dark);
        Dispatcher.UIThread.RunJobs();

        Application.Current.RequestedThemeVariant.Should().Be(ThemeVariant.Dark);
        window.ActualThemeVariant.Should().Be(ThemeVariant.Dark);
        icon.Data.Should().NotBeNull().And.NotBeSameAs(systemIcon);

        viewModel.Settings.SelectedTheme = viewModel.Settings.Themes.Single(t => t.Preference == ThemePreference.Light);
        Dispatcher.UIThread.RunJobs();

        window.ActualThemeVariant.Should().Be(ThemeVariant.Light);
    }

    [AvaloniaFact]
    public void A_chosen_language_and_theme_are_still_in_place_after_a_restart()
    {
        (MainWindow first, MainWindowViewModel viewModel) = ShowWindow();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "it");
        viewModel.Settings.SelectedTheme = viewModel.Settings.Themes.Single(t => t.Preference == ThemePreference.Dark);
        first.Close();

        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, SettingsFile).BuildServiceProvider();
        var second = new MainWindow { DataContext = services.GetRequiredService<MainWindowViewModel>() };
        second.Show();
        Dispatcher.UIThread.RunJobs();

        Text(second, "OpenButtonText").Should().Be("Apri…");
        Application.Current!.RequestedThemeVariant.Should().Be(ThemeVariant.Dark);
    }

    [AvaloniaFact]
    public void The_about_panel_shows_the_running_build()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();

        var about = new AboutView { DataContext = viewModel.About };
        var host = new Window { Content = about };
        host.Show();
        Dispatcher.UIThread.RunJobs();

        about.FindControl<SelectableTextBlock>("VersionText")!.Text.Should().Be(viewModel.About.Version).And.NotBeNullOrWhiteSpace();
        about.FindControl<SelectableTextBlock>("CommitText")!.Text.Should().NotBeNullOrWhiteSpace();
        about.FindControl<HyperlinkButton>("SponsorLink")!.NavigateUri.Should().Be(new Uri("https://github.com/sponsors/dborgards"));
        viewModel.About.UiFrameworkVersion.Should().MatchRegex(@"^\d+\.\d+", "the Avalonia version is reported");
        Text(window, "VersionLabel").Should().Be(viewModel.About.Version, "the status bar shows the version at a glance");
    }

    [AvaloniaFact]
    public void The_application_menu_names_the_application_and_opens_the_about_panel()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        var app = (App)Application.Current!;
        app.ConfigureApplicationMenu(Presentation.Localization.Localizer.Current!, window.ShowAbout);

        NativeMenuItem about = NativeMenu.GetMenu(app)!.Items.OfType<NativeMenuItem>().Single();
        about.Header.Should().Be("About EdsDcf Studio");

        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "de");
        about.Header.Should().Be("Über EdsDcf Studio");

        about.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        window.FindControl<Button>("AboutButton")!.Flyout!.IsOpen.Should().BeTrue();
    }
}

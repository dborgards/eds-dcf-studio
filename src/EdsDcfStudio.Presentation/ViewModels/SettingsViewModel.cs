using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>An entry of the language selector.</summary>
public sealed partial class LanguageOptionViewModel : ObservableObject
{
    public LanguageOptionViewModel(string? tag, string displayName)
    {
        Tag = tag;
        DisplayName = displayName;
    }

    /// <summary>The language tag, or <see langword="null"/> for "follow the operating system".</summary>
    public string? Tag { get; }

    /// <summary>
    /// The language's own name; for the system entry, "System default" in the current UI language.
    /// </summary>
    [ObservableProperty]
    public partial string DisplayName { get; set; }
}

/// <summary>An entry of the theme selector.</summary>
public sealed partial class ThemeOptionViewModel : ObservableObject
{
    public ThemeOptionViewModel(ThemePreference preference, string displayName)
    {
        Preference = preference;
        DisplayName = displayName;
    }

    public ThemePreference Preference { get; }

    /// <summary>The theme's name in the current UI language.</summary>
    [ObservableProperty]
    public partial string DisplayName { get; set; }

    /// <summary>The resource key of the theme's name.</summary>
    public string DisplayNameKey => $"Theme_{Preference}";
}

/// <summary>
/// Language, theme and what the validation reports. A change takes effect immediately and is stored, so it is still in place
/// after a restart. Both default to following the operating system.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsStore _store;
    private readonly ILocalizer _localizer;
    private readonly IThemeService _themeService;
    private AppSettings _settings;

    public SettingsViewModel(ISettingsStore store, ILocalizer localizer, IThemeService themeService)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(themeService);

        _store = store;
        _localizer = localizer;
        _themeService = themeService;
        _settings = store.Load();

        // Apply what was stored before any text is looked up.
        _localizer.SetLanguage(_settings.Language);
        _themeService.Apply(_settings.Theme);

        Languages =
        [
            new LanguageOptionViewModel(null, _localizer["Language_System"]),
            .. AppLanguages.All.Select(l => new LanguageOptionViewModel(l.Tag, l.NativeName)),
        ];
        Themes = [.. Enum.GetValues<ThemePreference>().Select(t => new ThemeOptionViewModel(t, string.Empty))];
        RefreshDisplayNames();

        SelectedLanguage = _localizer.FollowsSystem
            ? Languages[0]
            : Languages.First(l => l.Tag == _localizer.Language.Tag);
        SelectedTheme = Themes.First(t => t.Preference == _settings.Theme);
        CheckDeviceProfile = _settings.CheckDeviceProfile;
        ShowReaderDiagnostics = _settings.ShowReaderDiagnostics;
        ProblemsCollapsed = _settings.ProblemsCollapsed;

        _localizer.LanguageChanged += (_, _) => RefreshDisplayNames();
    }

    /// <summary>"System default" followed by every shipped language.</summary>
    public IReadOnlyList<LanguageOptionViewModel> Languages { get; }

    /// <summary>System, Light, Dark.</summary>
    public IReadOnlyList<ThemeOptionViewModel> Themes { get; }

    [ObservableProperty]
    public partial LanguageOptionViewModel SelectedLanguage { get; set; }

    [ObservableProperty]
    public partial ThemeOptionViewModel SelectedTheme { get; set; }

    /// <summary>Whether the device profile a file declares (CiA 401, 408) is checked. On by default.</summary>
    [ObservableProperty]
    public partial bool CheckDeviceProfile { get; set; }

    /// <summary>Whether what the reader tolerated in a file's text is listed as findings. On by default.</summary>
    [ObservableProperty]
    public partial bool ShowReaderDiagnostics { get; set; }

    /// <summary>
    /// Whether the problems panel shows only its header. It applies to every document and is
    /// remembered, so a small screen stays the way it was arranged.
    /// </summary>
    [ObservableProperty]
    public partial bool ProblemsCollapsed { get; set; }

    /// <summary>What the two validation settings ask the raw-text validation to report.</summary>
    public SourceValidationOptions ValidationOptions => new(CheckDeviceProfile, ShowReaderDiagnostics);

    /// <summary>Raised after <see cref="ValidationOptions"/> changed and was stored, so that open documents validate again.</summary>
    public event EventHandler? ValidationOptionsChanged;

    partial void OnCheckDeviceProfileChanged(bool value)
    {
        if (value != _settings.CheckDeviceProfile)
        {
            PersistValidation();
        }
    }

    partial void OnShowReaderDiagnosticsChanged(bool value)
    {
        if (value != _settings.ShowReaderDiagnostics)
        {
            PersistValidation();
        }
    }

    partial void OnProblemsCollapsedChanged(bool value)
    {
        if (value != _settings.ProblemsCollapsed)
        {
            Persist(_settings with { ProblemsCollapsed = value });
        }
    }

    /// <summary>Folds the problems panel down to its header, or opens it again.</summary>
    [RelayCommand]
    private void ToggleProblems() => ProblemsCollapsed = !ProblemsCollapsed;

    private void PersistValidation()
    {
        Persist(_settings with { CheckDeviceProfile = CheckDeviceProfile, ShowReaderDiagnostics = ShowReaderDiagnostics });
        ValidationOptionsChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnSelectedLanguageChanged(LanguageOptionViewModel value)
    {
        // A selector that is being rebuilt reports null for a moment; that is not a choice.
        if (value is null || value.Tag == _settings.Language)
        {
            return;
        }

        _localizer.SetLanguage(value.Tag);
        Persist(_settings with { Language = value.Tag });
    }

    partial void OnSelectedThemeChanged(ThemeOptionViewModel value)
    {
        if (value is null || value.Preference == _settings.Theme)
        {
            return;
        }

        _themeService.Apply(value.Preference);
        Persist(_settings with { Theme = value.Preference });
    }

    private void Persist(AppSettings settings)
    {
        // Other parts of the application keep their own values in the same store (the recent
        // files); read what is stored and change only these.
        _settings = _store.Load() with
        {
            Language = settings.Language,
            Theme = settings.Theme,
            CheckDeviceProfile = settings.CheckDeviceProfile,
            ShowReaderDiagnostics = settings.ShowReaderDiagnostics,
            ProblemsCollapsed = settings.ProblemsCollapsed,
        };
        _store.Save(_settings);
    }

    private void RefreshDisplayNames()
    {
        Languages[0].DisplayName = _localizer["Language_System"];
        foreach (ThemeOptionViewModel theme in Themes)
        {
            theme.DisplayName = _localizer[theme.DisplayNameKey];
        }
    }
}

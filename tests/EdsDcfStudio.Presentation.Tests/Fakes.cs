using System.Globalization;
using EdsDcfStudio.Core.Diagnostics;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests;

internal sealed class InMemorySettingsStore(AppSettings? initial = null) : ISettingsStore
{
    public AppSettings Current { get; private set; } = initial ?? new AppSettings();

    public int Saves { get; private set; }

    public AppSettings Load() => Current;

    public void Save(AppSettings settings)
    {
        Current = settings;
        Saves++;
    }
}

internal sealed class RecordingThemeService : IThemeService
{
    public List<ThemePreference> Applied { get; } = [];

    public void Apply(ThemePreference preference) => Applied.Add(preference);
}

internal sealed class StubFilePicker(string? openPath = null, string? savePath = null) : IFilePickerService
{
    public string? SuggestedFileName { get; private set; }

    public Task<string?> PickDeviceDescriptionAsync() => Task.FromResult(openPath);

    public Task<string?> PickSaveLocationAsync(string suggestedFileName)
    {
        SuggestedFileName = suggestedFileName;
        return Task.FromResult(savePath);
    }
}

/// <summary>Builds view models on real services, with the platform-bound ones replaced.</summary>
internal sealed class Harness
{
    public static readonly AppInfo Info = new("0.4.0", "3f2c1a9d8e7b6a5f", ".NET 10.0.1", "TestOS 1.0", "Arm64", "1.18.0", "12.2.2");

    public Harness(
        string systemCulture = "en-US",
        AppSettings? stored = null,
        string? pickedFile = null,
        string? saveTo = null,
        AppInfo? info = null)
    {
        Localizer = new Localizer(CultureInfo.GetCultureInfo(systemCulture));
        Store = new InMemorySettingsStore(stored);
        Theme = new RecordingThemeService();
        FilePicker = new StubFilePicker(pickedFile, saveTo);
        Settings = new SettingsViewModel(Store, Localizer, Theme);
        About = new AboutViewModel(info ?? Info, Localizer);
        Main = new MainWindowViewModel(new DeviceDocumentService(), FilePicker, Localizer, Settings, About);
    }

    public StubFilePicker FilePicker { get; }

    public AboutViewModel About { get; }

    public Localizer Localizer { get; }

    public InMemorySettingsStore Store { get; }

    public RecordingThemeService Theme { get; }

    public SettingsViewModel Settings { get; }

    public MainWindowViewModel Main { get; }

    public static string TestFile(string fileName) => Path.Combine(AppContext.BaseDirectory, "TestData", fileName);
}

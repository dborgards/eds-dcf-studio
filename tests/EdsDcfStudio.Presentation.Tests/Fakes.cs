using System.Globalization;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Diagnostics;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;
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

internal sealed class StubFilePicker(string? openPath = null, string? savePath = null, string? reportPath = null, string? folderPath = null) : IFilePickerService
{
    public int FolderPicks { get; private set; }

    public Task<string?> PickFolderAsync()
    {
        FolderPicks++;
        return Task.FromResult(folderPath);
    }

    public string? SuggestedReportName { get; private set; }

    public Task<string?> PickReportLocationAsync(string suggestedFileName)
    {
        SuggestedReportName = suggestedFileName;
        return Task.FromResult(reportPath);
    }

    public string? SuggestedFileName { get; private set; }

    public Task<string?> PickDeviceDescriptionAsync() => Task.FromResult(openPath);

    /// <summary>Runs while the save dialog is "open", for what the user does in the meantime.</summary>
    public Action? WhilePickingSaveLocation { get; set; }

    public Task<string?> PickSaveLocationAsync(string suggestedFileName)
    {
        SuggestedFileName = suggestedFileName;
        WhilePickingSaveLocation?.Invoke();
        return Task.FromResult(savePath);
    }
}

/// <summary>Answers the question before an unsaved document is closed, and counts how often it was asked.</summary>
internal sealed class StubConfirmation : IConfirmationService
{
    public bool Answer { get; set; } = true;

    public List<string> Asked { get; } = [];

    public Task<bool> ConfirmCloseUnsavedAsync(string fileName)
    {
        Asked.Add(fileName);
        return Task.FromResult(Answer);
    }
}

/// <summary>Remembers what was copied instead of touching the system clipboard.</summary>
internal sealed class FakeClipboard : IClipboardService
{
    public List<string> Copied { get; } = [];

    public string? Last => Copied.Count == 0 ? null : Copied[^1];

    public Task SetTextAsync(string text)
    {
        Copied.Add(text);
        return Task.CompletedTask;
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
        AppInfo? info = null,
        string? reportTo = null,
        TimeProvider? time = null,
        string? folder = null,
        IDeviceDocumentService? documents = null,
        IProjectRulesLoader? rulesLoader = null)
    {
        Localizer = new Localizer(CultureInfo.GetCultureInfo(systemCulture));
        Store = new InMemorySettingsStore(stored);
        Theme = new RecordingThemeService();
        FilePicker = new StubFilePicker(pickedFile, saveTo, reportTo, folder);
        Settings = new SettingsViewModel(Store, Localizer, Theme);
        About = new AboutViewModel(info ?? Info, Localizer);
        Confirmation = new StubConfirmation();
        Clipboard = new FakeClipboard();
        Main = new MainWindowViewModel(documents ?? new DeviceDocumentService(), FilePicker, Confirmation, Clipboard, Store, Localizer, Settings, About, time, rulesLoader);
    }

    public StubFilePicker FilePicker { get; }

    public StubConfirmation Confirmation { get; }

    public FakeClipboard Clipboard { get; }

    public AboutViewModel About { get; }

    public Localizer Localizer { get; }

    public InMemorySettingsStore Store { get; }

    public RecordingThemeService Theme { get; }

    public SettingsViewModel Settings { get; }

    public MainWindowViewModel Main { get; }

    /// <summary>The document in front; fails the test when there is none.</summary>
    public DocumentViewModel Document => Main.ActiveDocument ?? throw new InvalidOperationException("No document is open.");

    public static string TestFile(string fileName) => Path.Join(AppContext.BaseDirectory, "TestData", fileName);
}

// The real document service with a hook before each file is opened, so that a test decides when
// an open goes on (a gate) or what happens at the n-th file, instead of leaving it to timing.
internal sealed class HookedDocuments(Func<int, string, CancellationToken, Task>? beforeOpen = null) : IDeviceDocumentService
{
    private readonly DeviceDocumentService _inner = new();
    private int _opens;

    public int Opens => _opens;

    public async Task<DeviceDocument> OpenAsync(string filePath, CancellationToken cancellationToken = default)
    {
        int number = Interlocked.Increment(ref _opens);
        if (beforeOpen is not null)
        {
            await beforeOpen(number, filePath, cancellationToken);
        }

        return await _inner.OpenAsync(filePath, cancellationToken);
    }

    public DeviceDocument CreateFromTemplate(DeviceTemplate template, NewDeviceOptions options) => _inner.CreateFromTemplate(template, options);

    public Task<DeviceDocument> SaveAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default) => _inner.SaveAsync(document, filePath, cancellationToken);

    public IReadOnlyList<ValidationIssue> Validate(DeviceDocument document) => _inner.Validate(document);

    public string? GetSourceText(DeviceDocument document) => _inner.GetSourceText(document);

    public IReadOnlyList<IniValidationIssue> ValidateSource(DeviceDocument document, string sourceText, SourceValidationOptions? options = null)
        => _inner.ValidateSource(document, sourceText, options);
}

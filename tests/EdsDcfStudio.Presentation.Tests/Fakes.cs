using System.Globalization;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Diagnostics;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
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

    /// <summary>Where the dialog for a folder to allow started.</summary>
    public string? FolderToAllowStart { get; private set; }

    public Task<string?> PickFolderToAllowAsync(string? startFolder)
    {
        FolderToAllowStart = startFolder;
        return Task.FromResult(folderPath);
    }

    /// <summary>The configurations the user chooses to migrate together.</summary>
    public IReadOnlyList<string> ConfigurationPaths { get; set; } = [];

    public Task<IReadOnlyList<string>> PickConfigurationsAsync() => Task.FromResult(ConfigurationPaths);

    /// <summary>The DBC file the user chooses to compare with.</summary>
    public string? DbcPath { get; set; }

    public Task<string?> PickDbcAsync() => Task.FromResult(DbcPath);

    /// <summary>The file with migration rules the user chooses to read.</summary>
    public string? RulesPath { get; set; }

    public Task<string?> PickMigrationRulesAsync() => Task.FromResult(RulesPath);

    /// <summary>Where the user wants the migration rules written; <see langword="null"/> cancels.</summary>
    public string? RulesLocation { get; set; }

    public string? SuggestedRulesPath { get; private set; }

    public Task<string?> PickMigrationRulesLocationAsync(string suggestedPath)
    {
        SuggestedRulesPath = suggestedPath;
        return Task.FromResult(RulesLocation);
    }

    public string? SuggestedReportName { get; private set; }

    /// <summary>The formats the last report could be written in.</summary>
    public IReadOnlyList<ReportFormat> OfferedReportFormats { get; private set; } = [];

    public Task<string?> PickReportLocationAsync(string suggestedFileName, IReadOnlyList<ReportFormat> formats)
    {
        OfferedReportFormats = formats;
        SuggestedReportName = suggestedFileName;
        return Task.FromResult(reportPath);
    }

    /// <summary>The file of PDO test cases the user chooses, to open and to save.</summary>
    public string? PdoTestsPath { get; set; }

    public string? SuggestedPdoTestsPath { get; private set; }

    public Task<string?> PickPdoTestsAsync() => Task.FromResult(PdoTestsPath);

    public Task<string?> PickPdoTestsLocationAsync(string suggestedPath)
    {
        SuggestedPdoTestsPath = suggestedPath;
        return Task.FromResult(PdoTestsPath);
    }

    public string? SuggestedFileName { get; private set; }

    /// <summary>The file the user chooses from now on.</summary>
    public string? OpenPath { get; set; } = openPath;

    public Task<string?> PickDeviceDescriptionAsync() => Task.FromResult(OpenPath);

    /// <summary>What the save dialog answers.</summary>
    public string? SavePath { get; set; } = savePath;

    /// <summary>Runs while the save dialog is "open", for what the user does in the meantime.</summary>
    public Action? WhilePickingSaveLocation { get; set; }

    public DeviceDescriptionFormat? SuggestedFormat { get; private set; }

    public bool SuggestedCounterpart { get; private set; }

    public Task<string?> PickSaveLocationAsync(string suggestedFileName, DeviceDescriptionFormat? format = null, bool orCounterpart = false)
    {
        SuggestedCounterpart = orCounterpart;
        SuggestedFileName = suggestedFileName;
        SuggestedFormat = format;
        WhilePickingSaveLocation?.Invoke();
        return Task.FromResult(SavePath);
    }
}

/// <summary>Answers the question before an unsaved document is closed, and counts how often it was asked.</summary>
internal sealed class StubConfirmation : IConfirmationService
{
    public bool Answer { get; set; } = true;

    public List<string> Asked { get; } = [];

    /// <summary>Whether the user saves before closing; <see cref="Answer"/> does not count then.</summary>
    public bool Saves { get; set; }

    /// <summary>The answers to the next questions before closing; <see cref="Saves"/> and <see cref="Answer"/> count after them.</summary>
    public Queue<UnsavedAnswer> Answers { get; } = [];

    /// <summary>Whether the last question offered to save.</summary>
    public bool? CouldSave { get; private set; }

    public Task<UnsavedAnswer> ConfirmCloseUnsavedAsync(string fileName, bool canSave)
    {
        Asked.Add(fileName);
        CouldSave = canSave;
        return Task.FromResult(Answers.TryDequeue(out UnsavedAnswer next) ? next : Saves ? UnsavedAnswer.Save : Answer ? UnsavedAnswer.Discard : UnsavedAnswer.KeepOpen);
    }

    /// <summary>What the question before a conversion named: file, format and differences.</summary>
    public List<(string FileName, string Format, IReadOnlyList<string> Differences)> Conversions { get; } = [];

    public Task<bool> ConfirmConversionAsync(string fileName, string formatName, IReadOnlyList<string> differences)
    {
        Conversions.Add((fileName, formatName, differences));
        return Task.FromResult(Answer);
    }

    /// <summary>Whether the user saves under another name after a conflict.</summary>
    public bool SavesAsAfterConflict { get; set; }

    public List<string> Conflicts { get; } = [];

    public Task<bool> OfferSaveAsAfterConflictAsync(string fileName)
    {
        Conflicts.Add(fileName);
        return Task.FromResult(SavesAsAfterConflict);
    }

    /// <summary>The node-ID the user types; <see langword="null"/> cancels.</summary>
    public byte? NodeId { get; set; }

    public List<string> NodeIdQuestions { get; } = [];

    public Task<byte?> AskNodeIdAsync(string fileName)
    {
        NodeIdQuestions.Add(fileName);
        return Task.FromResult(NodeId);
    }
}

/// <summary>Remembers which manual was asked for.</summary>
internal sealed class FakeManual(bool opens = true) : IManualService
{
    public List<string> Opened { get; } = [];

    public Task<bool> OpenAsync(string language)
    {
        Opened.Add(language);
        return Task.FromResult(opens);
    }
}

/// <summary>Counts how often the page of the latest release was asked for.</summary>
internal sealed class FakeReleasePage(bool opens = true) : IReleasePageService
{
    public int Opened { get; private set; }

    public Task<bool> OpenAsync()
    {
        Opened++;
        return Task.FromResult(opens);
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
        Objects = null;
        return Task.CompletedTask;
    }

    /// <summary>What <see cref="SetObjectsAsync"/> was given last, or a test put there.</summary>
    public string? Objects { get; set; }

    public Task SetObjectsAsync(string text, string objects)
    {
        Copied.Add(text);
        Objects = objects;
        return Task.CompletedTask;
    }

    public Task<string?> GetObjectsAsync() => Task.FromResult(Objects);
}

/// <summary>Remembers the report it got and writes its title as the file.</summary>
internal sealed class FakePdf : IReportPdf
{
    public ReportDocument? Last { get; private set; }

    public byte[] Write(ReportDocument document)
    {
        Last = document;
        return System.Text.Encoding.UTF8.GetBytes("%PDF-" + document.Title);
    }
}

/// <summary>A clock that stands at a time no test file states, so that a save's stamp is recognisable.</summary>
internal sealed class FrozenTime : TimeProvider
{
    public const string DateLine = "ModificationDate=03-04-2027";

    public const string TimeLine = "ModificationTime=03:06PM";

    public override DateTimeOffset GetUtcNow() => new(2027, 3, 4, 15, 6, 0, TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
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
        IProjectRulesLoader? rulesLoader = null,
        CrashReportFile? crashReportFile = null,
        IManualService? manual = null,
        IReleasePageService? releases = null)
    {
        Localizer = new Localizer(CultureInfo.GetCultureInfo(systemCulture));
        Store = new InMemorySettingsStore(stored);
        Theme = new RecordingThemeService();
        FilePicker = new StubFilePicker(pickedFile, saveTo, reportTo, folder);
        Settings = new SettingsViewModel(Store, Localizer, Theme);
        About = new AboutViewModel(info ?? Info, Localizer, crashReportFile, manual, releases);
        Confirmation = new StubConfirmation();
        Clipboard = new FakeClipboard();
        Main = new MainWindowViewModel(documents ?? new DeviceDocumentService(), FilePicker, Confirmation, Clipboard, Pdf, Store, Localizer, Settings, About, time, rulesLoader);
    }

    public StubFilePicker FilePicker { get; }

    public StubConfirmation Confirmation { get; }

    public FakeClipboard Clipboard { get; }

    public FakePdf Pdf { get; } = new();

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

    public DeviceDocument CreateConfiguration(DeviceDocument dataSheet, DcfOptions options) => _inner.CreateConfiguration(dataSheet, options);
    public ConversionResult Convert(DeviceDocument source) => _inner.Convert(source);


    public Task<DeviceDocument> SaveAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default) => _inner.SaveAsync(document, filePath, cancellationToken);

    public Task<DeviceDocument?> SaveAsNewFileAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default) => _inner.SaveAsNewFileAsync(document, filePath, cancellationToken);

    public IReadOnlyList<ValidationIssue> Validate(DeviceDocument document) => _inner.Validate(document);

    public string? GetSourceText(DeviceDocument document) => _inner.GetSourceText(document);

    public PendingText GetPendingText(DeviceDocument document) => _inner.GetPendingText(document);

    public DeviceDocument? ReadSavedState(DeviceDocument document) => _inner.ReadSavedState(document);

    public IReadOnlyList<IniValidationIssue> ValidateSource(DeviceDocument document, string sourceText, SourceValidationOptions? options = null)
        => _inner.ValidateSource(document, sourceText, options);
}

/// <summary>
/// The real document service with hooks at the points a test must control: before a save (a gate,
/// or a failure) and how often the model was validated.
/// </summary>
internal sealed class ScriptedDocuments : IDeviceDocumentService
{
    private readonly DeviceDocumentService _inner = new();

    public int Validations { get; private set; }

    public int Saves { get; private set; }

    public int PendingTexts { get; private set; }

    /// <summary>Runs after the real save has written the file, before the caller hears of it.</summary>
    public Func<Task>? AfterSave { get; set; }

    /// <summary>Runs before the real save; may wait, or throw what the test wants the save to fail with.</summary>
    public Func<DeviceDocument, string, Task>? BeforeSave { get; set; }

    /// <summary>What an opened document is handed on as; for a document the service read differently.</summary>
    public Func<DeviceDocument, DeviceDocument>? AfterOpen { get; set; }

    /// <summary>Runs before a file is read; may wait.</summary>
    public Func<string, Task>? BeforeRead { get; set; }

    /// <summary>Runs after a file was read, before the caller hears of it; may wait.</summary>
    public Func<string, Task>? AfterRead { get; set; }

    /// <summary>Runs before the model is validated, on the thread that validates; may block.</summary>
    public Action? BeforeValidation { get; set; }

    public async Task<DeviceDocument> OpenAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (BeforeRead is not null)
        {
            await BeforeRead(filePath);
        }

        DeviceDocument opened = await _inner.OpenAsync(filePath, cancellationToken);
        if (AfterRead is not null)
        {
            await AfterRead(filePath);
        }

        return AfterOpen?.Invoke(opened) ?? opened;
    }

    public DeviceDocument CreateFromTemplate(DeviceTemplate template, NewDeviceOptions options) => _inner.CreateFromTemplate(template, options);

    public DeviceDocument CreateConfiguration(DeviceDocument dataSheet, DcfOptions options) => _inner.CreateConfiguration(dataSheet, options);
    public ConversionResult Convert(DeviceDocument source) => _inner.Convert(source);


    public async Task<DeviceDocument?> SaveAsNewFileAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default)
    {
        Saves++;
        if (BeforeSave is not null)
        {
            await BeforeSave(document, filePath);
        }

        return await _inner.SaveAsNewFileAsync(document, filePath, cancellationToken);
    }

    public async Task<DeviceDocument> SaveAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default)
    {
        Saves++;
        if (BeforeSave is not null)
        {
            await BeforeSave(document, filePath);
        }

        DeviceDocument saved = await _inner.SaveAsync(document, filePath, cancellationToken);
        if (AfterSave is not null)
        {
            await AfterSave();
        }

        return saved;
    }

    public IReadOnlyList<ValidationIssue> Validate(DeviceDocument document)
    {
        Validations++;
        BeforeValidation?.Invoke();
        return _inner.Validate(document);
    }

    public string? GetSourceText(DeviceDocument document) => _inner.GetSourceText(document);

    public PendingText GetPendingText(DeviceDocument document)
    {
        PendingTexts++;
        return _inner.GetPendingText(document);
    }

    public DeviceDocument? ReadSavedState(DeviceDocument document) => _inner.ReadSavedState(document);

    public IReadOnlyList<IniValidationIssue> ValidateSource(DeviceDocument document, string sourceText, SourceValidationOptions? options = null)
        => _inner.ValidateSource(document, sourceText, options);
}

/// <summary>A folder of copies of the test files, removed with the test.</summary>
internal sealed class TempFiles : IDisposable
{
    public TempFiles()
    {
        Directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);
    }

    public string Directory { get; }

    /// <summary>Copies a test file (<c>sample-device.eds</c>, <c>roundtrip/crlf.eds</c>) here and returns the copy's path.</summary>
    public string Copy(string testFile)
    {
        string target = Path.Join(Directory, Path.GetFileName(testFile));
        File.Copy(Harness.TestFile(testFile), target, overwrite: true);
        return target;
    }

    public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);
}

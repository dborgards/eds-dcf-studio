using System.Text.Json;
using System.Text.Json.Serialization;

namespace EdsDcfStudio.Core.Settings;

/// <summary>Keeps <see cref="AppSettings"/> in a JSON file.</summary>
public sealed class JsonSettingsStore : ISettingsStore
{
    private readonly string _filePath;

    // What was last read or written, for a read that fails although the file is there (locked by
    // a backup or a second instance): callers change one setting and save the rest back, so
    // defaults returned here would erase the user's preferences.
    private AppSettings? _lastKnown;

    // The file is there but has never been readable: saving would replace what could not be read.
    private bool _unreadable;

    /// <summary>Creates a store for the given file; nothing is read or written yet.</summary>
    /// <param name="filePath">The settings file. Its directory is created on first save.</param>
    public JsonSettingsStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = filePath;
    }

    /// <summary>
    /// The per-user location: <c>%AppData%\EdsDcfStudio</c> on Windows,
    /// <c>~/.config/EdsDcfStudio</c> on Linux, <c>~/Library/Application Support/EdsDcfStudio</c> on macOS.
    /// </summary>
    public static string DefaultFilePath => Path.Join(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create),
        "EdsDcfStudio",
        "settings.json");

    /// <inheritdoc />
    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                _unreadable = false;
                return new AppSettings();
            }

            using FileStream stream = File.OpenRead(_filePath);
            AppSettings? settings = JsonSerializer.Deserialize(stream, SettingsJsonContext.Default.AppSettings);
            _unreadable = false;
            if (settings is null)
            {
                return new AppSettings();
            }

            // An explicit "recentFiles": null replaces the initializer; the rest of the app relies
            // on a list, and entries that are not paths are dropped.
            _lastKnown = settings with
            {
                RecentFiles = [.. (settings.RecentFiles ?? []).Where(f => !string.IsNullOrWhiteSpace(f))],
                Session = NormalizeSession(settings.Session),
            };
            return _lastKnown;
        }
        catch (JsonException)
        {
            // Damaged for good: start over, and let the next save repair the file.
            _unreadable = false;
            return new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _unreadable = _lastKnown is null;
            return _lastKnown ?? new AppSettings();
        }
    }

    // Settings from an older version have no session; a hand-edited one may hold nulls.
    private static SessionState? NormalizeSession(SessionState? session)
    {
        if (session is null)
        {
            return null;
        }

        SessionDocument[] documents =
        [
            .. (session.Documents ?? [])
                .Where(d => d is not null && !string.IsNullOrWhiteSpace(d.FilePath)),
        ];
        return documents.Length == 0
            ? null
            : session with
            {
                Documents = documents,
                ActiveFile = string.IsNullOrWhiteSpace(session.ActiveFile) ? null : session.ActiveFile,
            };
    }

    /// <inheritdoc />
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (_unreadable)
        {
            return;
        }

        try
        {
            if (Path.GetDirectoryName(_filePath) is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
            }

            using FileStream stream = File.Create(_filePath);
            JsonSerializer.Serialize(stream, settings, SettingsJsonContext.Default.AppSettings);
            _lastKnown = settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Preferences are a convenience; see ISettingsStore.Save.
        }
    }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(SessionState))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;

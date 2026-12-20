using System.Text.Json;
using System.Text.Json.Serialization;

namespace EdsDcfStudio.Core.Settings;

/// <summary>Keeps <see cref="AppSettings"/> in a JSON file.</summary>
public sealed class JsonSettingsStore : ISettingsStore
{
    private readonly string _filePath;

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
                return new AppSettings();
            }

            using FileStream stream = File.OpenRead(_filePath);
            AppSettings? settings = JsonSerializer.Deserialize(stream, SettingsJsonContext.Default.AppSettings);
            if (settings is null)
            {
                return new AppSettings();
            }

            // An explicit "recentFiles": null replaces the initializer; the rest of the app relies
            // on a list, and entries that are not paths are dropped.
            return settings with
            {
                RecentFiles = [.. (settings.RecentFiles ?? []).Where(f => !string.IsNullOrWhiteSpace(f))],
                Session = NormalizeSession(settings.Session),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new AppSettings();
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

        try
        {
            if (Path.GetDirectoryName(_filePath) is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
            }

            using FileStream stream = File.Create(_filePath);
            JsonSerializer.Serialize(stream, settings, SettingsJsonContext.Default.AppSettings);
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

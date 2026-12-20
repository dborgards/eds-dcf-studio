namespace EdsDcfStudio.Core.Settings;

/// <summary>Loads and saves <see cref="AppSettings"/>.</summary>
public interface ISettingsStore
{
    /// <summary>
    /// Returns the stored settings, or the defaults when nothing has been stored yet or the stored
    /// file cannot be read. Never throws for a missing or damaged file: losing preferences must
    /// not keep the application from starting.
    /// </summary>
    AppSettings Load();

    /// <summary>Stores <paramref name="settings"/>. Failures to write are swallowed for the same reason.</summary>
    void Save(AppSettings settings);
}

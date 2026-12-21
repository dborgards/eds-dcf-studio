using EdsDcfNet.Validation;

namespace EdsDcfStudio.Core.Validation;

/// <summary>
/// Finds and reads the per-project rule configuration, <c>edsdcf-check.json</c>. The one
/// seam to the file system for it, so that the lookup can be replaced in tests; the real
/// implementation is <see cref="LibraryProjectRulesLoader"/> (ADR 0012).
/// </summary>
public interface IProjectRulesLoader
{
    /// <summary>The full path of the nearest configuration file for <paramref name="deviceFilePath"/>, or <see langword="null"/> when there is none.</summary>
    /// <param name="deviceFilePath">The path of a device description.</param>
    string? FindFile(string deviceFilePath);

    /// <summary>Reads the configuration file at <paramref name="path"/>.</summary>
    /// <param name="path">The full path of the configuration file.</param>
    /// <exception cref="FormatException">The content is invalid.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file may not be read.</exception>
    CanOpenValidationConfiguration LoadFile(string path);
}

/// <summary>
/// <see cref="IProjectRulesLoader"/> on EdsDcfNet's <see cref="CanOpenValidationConfiguration"/>:
/// the same lookup and the same reader the <c>edsdcf-check</c> tool uses. The application adds no
/// reader of its own.
/// </summary>
public sealed class LibraryProjectRulesLoader : IProjectRulesLoader
{
    /// <inheritdoc />
    public string? FindFile(string deviceFilePath) => CanOpenValidationConfiguration.FindFile(deviceFilePath);

    /// <inheritdoc />
    public CanOpenValidationConfiguration LoadFile(string path) => CanOpenValidationConfiguration.LoadFile(path);
}

/// <summary>Whether a document has a project configuration, and whether it could be used.</summary>
public enum ProjectRulesStatus
{
    /// <summary>No configuration file was found, or the document has no file.</summary>
    None,

    /// <summary>A configuration file was found and read; its rules apply.</summary>
    Applied,

    /// <summary>A configuration file was found but could not be read or is invalid; the document was checked without it.</summary>
    Invalid,
}

/// <summary>One rule a configuration changes for a file.</summary>
/// <param name="Code">The rule code (<c>VAL005</c>); a protocol term, never translated.</param>
/// <param name="Severity">The severity the configuration gives the rule; <see langword="null"/> when it turns the rule off (<c>none</c>).</param>
public sealed record RuleChange(string Code, IniValidationSeverity? Severity)
{
    /// <summary><see langword="true"/> when the rule is turned off.</summary>
    public bool IsOff => Severity is null;

    /// <summary>The setting as the configuration file writes it: <c>none</c>, <c>error</c> or <c>warning</c>.</summary>
    public string SettingName => Severity switch
    {
        null => "none",
        IniValidationSeverity.Error => "error",
        _ => "warning",
    };
}

/// <summary>
/// What the project configuration means for one document: which file it comes from, whether it
/// could be used, which rules it changes for this file and whether it excludes the file. A plain
/// value without a culture, shared by the problems panel, the folder summary and the reports.
/// </summary>
public sealed class ProjectRules
{
    private readonly CanOpenValidationConfiguration? _configuration;

    private ProjectRules(
        ProjectRulesStatus status,
        string? path,
        string? error,
        CanOpenValidationConfiguration? configuration,
        bool isExcluded,
        IReadOnlyList<RuleChange> changes)
    {
        Status = status;
        ConfigurationPath = path;
        Error = error;
        _configuration = configuration;
        IsExcluded = isExcluded;
        Changes = changes;
    }

    /// <summary>No configuration: a new document, or none found.</summary>
    public static ProjectRules None { get; } = new(ProjectRulesStatus.None, null, null, null, false, []);

    /// <summary>Whether a configuration was found and could be used.</summary>
    public ProjectRulesStatus Status { get; }

    /// <summary>The full path of the configuration file that was found; <see langword="null"/> for <see cref="ProjectRulesStatus.None"/>.</summary>
    public string? ConfigurationPath { get; }

    /// <summary>The file name of the configuration, without directory; <see langword="null"/> for <see cref="ProjectRulesStatus.None"/>.</summary>
    public string? ConfigurationFileName => ConfigurationPath is null ? null : Path.GetFileName(ConfigurationPath);

    /// <summary>Why the configuration could not be used, as the library or the system words it (English); <see langword="null"/> otherwise.</summary>
    public string? Error { get; }

    /// <summary>
    /// <see langword="true"/> when the configuration excludes the file. <c>edsdcf-check</c> does not
    /// check such a file; a document the user opens is checked all the same.
    /// </summary>
    public bool IsExcluded { get; }

    /// <summary>The rules the configuration turns off or changes for this file, ordered by code.</summary>
    public IReadOnlyList<RuleChange> Changes { get; }

    /// <summary><see langword="true"/> when a configuration was found, whether usable or not.</summary>
    public bool Found => Status != ProjectRulesStatus.None;

    /// <summary>Creates the state of a usable configuration for <paramref name="file"/>.</summary>
    internal static ProjectRules Applied(string path, CanOpenValidationConfiguration configuration, string file)
    {
        RuleChange[] changes = [.. configuration.GetSeverityOverrides(file)
            .Select(o => new RuleChange(o.Key, o.Value))
            .OrderBy(c => c.Code, StringComparer.Ordinal)];
        return new ProjectRules(ProjectRulesStatus.Applied, path, null, configuration, configuration.IsExcluded(file), changes);
    }

    /// <summary>Creates the state of a configuration that could not be used.</summary>
    internal static ProjectRules Invalid(string path, string error) => new(ProjectRulesStatus.Invalid, path, error, null, false, []);

    /// <summary>Gives <paramref name="options"/> the severity overrides of the configuration for <paramref name="file"/>; unchanged when the configuration is not in force.</summary>
    /// <param name="file">The path of the document.</param>
    /// <param name="options">The options to start from.</param>
    public CanOpenIniValidationOptions Apply(string file, CanOpenIniValidationOptions options)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(options);

        return _configuration is null ? options : _configuration.Apply(file, options);
    }
}

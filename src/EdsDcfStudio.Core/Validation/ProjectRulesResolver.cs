using System.Collections.Concurrent;
using EdsDcfNet.Validation;

namespace EdsDcfStudio.Core.Validation;

/// <summary>
/// Decides which project configuration judges a document: the nearest <c>edsdcf-check.json</c>
/// in the document's folder or above it, read through an <see cref="IProjectRulesLoader"/>. A
/// configuration that cannot be read or is invalid never fails a validation; it becomes a
/// <see cref="ProjectRules"/> with status <see cref="ProjectRulesStatus.Invalid"/> that says why.
/// </summary>
/// <remarks>
/// Without caching, every call looks the file up and reads it again, so that an edited file takes
/// effect at the next validation. With caching (one folder run), a configuration file is read
/// once however many files use it, and the lookup is made once per folder.
/// </remarks>
public sealed class ProjectRulesResolver
{
    private readonly IProjectRulesLoader _loader;
    private readonly ConcurrentDictionary<string, string?>? _foundByFolder;
    private readonly ConcurrentDictionary<string, Loaded>? _loaded;

    /// <summary>Creates a resolver.</summary>
    /// <param name="loader">Finds and reads configuration files; <see langword="null"/> means EdsDcfNet's own.</param>
    /// <param name="cache">Keep what was found and read, for the life of this resolver (a folder run).</param>
    public ProjectRulesResolver(IProjectRulesLoader? loader = null, bool cache = false)
    {
        _loader = loader ?? new LibraryProjectRulesLoader();
        if (cache)
        {
            _foundByFolder = new ConcurrentDictionary<string, string?>(StringComparer.Ordinal);
            _loaded = new ConcurrentDictionary<string, Loaded>(StringComparer.Ordinal);
        }
    }

    /// <summary>The loader behind this resolver.</summary>
    public IProjectRulesLoader Loader => _loader;

    /// <summary>
    /// The configuration for the document at <paramref name="filePath"/>. A document without a
    /// file (<see langword="null"/>) has none.
    /// </summary>
    /// <param name="filePath">The path of the document, or <see langword="null"/> for a new document.</param>
    public ProjectRules Resolve(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return ProjectRules.None;
        }

        string file;
        string? configPath;
        try
        {
            file = Path.GetFullPath(filePath);
            configPath = Find(file);
        }
#pragma warning disable CA1031 // A path the file system rejects has no configuration; it must not stop a validation.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
#pragma warning restore CA1031
        {
            return ProjectRules.None;
        }

        if (configPath is null)
        {
            return ProjectRules.None;
        }

        Loaded loaded = Load(configPath);
        return loaded.Configuration is { } configuration
            ? ProjectRules.Applied(configPath, configuration, file)
            : ProjectRules.Invalid(configPath, loaded.Error ?? string.Empty);
    }

    private string? Find(string file)
    {
        if (_foundByFolder is null)
        {
            return _loader.FindFile(file);
        }

        string folder = Path.GetDirectoryName(file) ?? file;
        return _foundByFolder.GetOrAdd(folder, _ => _loader.FindFile(file));
    }

    private Loaded Load(string path) => _loaded is null ? Read(path) : _loaded.GetOrAdd(path, Read);

    private Loaded Read(string path)
    {
        try
        {
            return new Loaded(_loader.LoadFile(path), null);
        }
#pragma warning disable CA1031 // Whatever is wrong with the file (content, access, a path that vanished) must end as a notice, never as a failed validation.
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
#pragma warning restore CA1031
        {
            return new Loaded(null, ex.Message);
        }
    }

    private readonly record struct Loaded(CanOpenValidationConfiguration? Configuration, string? Error);
}

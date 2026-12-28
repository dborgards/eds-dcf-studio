using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using EdsDcfStudio.Core.Settings;

namespace EdsDcfStudio.Core.Files;

/// <summary>
/// The files and folders the user gave a sandboxed application access to, kept over a restart
/// (docs/decisions/0059-mac-app-store.md). Everywhere else there is none: <see cref="Current"/> is
/// <see langword="null"/>, and files are used by their path alone.
/// </summary>
public sealed class FileGrants
{
    /// <summary>How many files and folders are kept; the one not used for the longest time leaves first.</summary>
    public const int Capacity = 100;

    private readonly string _folder;
    private readonly ISecurityScope _scope;
    private readonly Lock _lock = new();
    private readonly HashSet<string> _open = new(RecentFileList.PathComparer);
    private List<FileGrant>? _grants;

    /// <summary>Creates the grants; nothing is read or written yet.</summary>
    /// <param name="folder">The application's own folder, for the list and the backups.</param>
    /// <param name="scope">The operating system.</param>
    public FileGrants(string folder, ISecurityScope scope)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(scope);

        _folder = folder;
        _scope = scope;
    }

    /// <summary>The grants of this process, set once at start-up; <see langword="null"/> outside a sandbox.</summary>
    public static FileGrants? Current { get; set; }

    private string ListPath => Path.Join(_folder, "file-grants.json");

    /// <summary>Keeps the access this run has to <paramref name="path"/> for later runs.</summary>
    /// <param name="path">A file or folder the user chose. Call it again after the file was replaced.</param>
    public void Remember(string path)
    {
        // A dialog names a folder with a separator at its end.
        string fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (_scope.CreateBookmark(fullPath) is not { } bookmark)
        {
            return;
        }

        lock (_lock)
        {
            List<FileGrant> grants = Load();
            grants.RemoveAll(g => RecentFileList.PathComparer.Equals(g.Path, fullPath));
            grants.Insert(0, new FileGrant(fullPath, bookmark));
            if (grants.Count > Capacity)
            {
                grants.RemoveRange(Capacity, grants.Count - Capacity);
            }

            _open.Add(fullPath);
            Save(grants);
        }
    }

    /// <summary>
    /// Takes up what an earlier run was given for <paramref name="path"/>: the file itself and every
    /// folder above it. Without any, the path stays out of reach, and reading it says so.
    /// </summary>
    /// <param name="path">The file that is about to be used.</param>
    public void Reopen(string path)
    {
        string fullPath = Path.GetFullPath(path);
        lock (_lock)
        {
            foreach (FileGrant grant in Load().Where(g => Covers(g.Path, fullPath) && !_open.Contains(g.Path)))
            {
                // One that fails is kept: its volume may only be missing at the moment.
                if (_scope.Open(grant.Bookmark))
                {
                    _open.Add(grant.Path);
                }
            }
        }
    }

    /// <summary>
    /// Whether the folder of <paramref name="path"/> can be read, and with it what belongs to the file:
    /// the EDS a DCF names, and the rules of the project.
    /// </summary>
    /// <param name="path">A file.</param>
    public bool CanReadFolderOf(string path) => _scope.CanList(Path.GetDirectoryName(Path.GetFullPath(path))!);

    /// <summary>A folder on the volume of <paramref name="targetPath"/> for the new content; see <see cref="ISecurityScope.CreateReplacementFolder"/>.</summary>
    /// <param name="targetPath">The file that is to be replaced or created.</param>
    public string? CreateReplacementFolder(string targetPath) => _scope.CreateReplacementFolder(targetPath);

    /// <summary>
    /// Where the previous content of <paramref name="path"/> is kept when nothing can be written beside
    /// it: <c>Backups/&lt;hash of the folder&gt;/&lt;name&gt;.bak</c> in the application's own folder.
    /// </summary>
    /// <param name="path">The file that is replaced.</param>
    public string BackupPathFor(string path)
    {
        string fullPath = Path.GetFullPath(path);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetDirectoryName(fullPath)!));
        string folder = Path.Join(_folder, "Backups", Convert.ToHexStringLower(hash.AsSpan(0, 6)));
        Directory.CreateDirectory(folder);
        return Path.Join(folder, Path.GetFileName(fullPath) + ".bak");
    }

    /// <summary>Whether <paramref name="path"/> is <paramref name="granted"/> or lies in it.</summary>
    /// <param name="granted">The full path of a file or folder, without a separator at its end.</param>
    /// <param name="path">A full path.</param>
    public static bool Covers(string granted, string path)
    {
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
        {
            if (RecentFileList.PathComparer.Equals(granted, current))
            {
                return true;
            }
        }

        return false;
    }

    private List<FileGrant> Load()
    {
        if (_grants is not null)
        {
            return _grants;
        }

        try
        {
            using FileStream stream = File.OpenRead(ListPath);
            List<FileGrant?>? read = JsonSerializer.Deserialize(stream, FileGrantsJsonContext.Default.ListFileGrant);
            return _grants = [.. (read ?? []).Where(g => g is { Path: not null, Bookmark: not null }).OfType<FileGrant>()];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // No list yet, or a damaged one: the user opens the files once more.
            return _grants = [];
        }
    }

    private void Save(List<FileGrant> grants)
    {
        try
        {
            Directory.CreateDirectory(_folder);
            using FileStream stream = File.Create(ListPath);
            JsonSerializer.Serialize(stream, grants!, FileGrantsJsonContext.Default.ListFileGrant);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Like the recent files, a convenience: this run keeps its access.
        }
    }
}

/// <summary>One file or folder and the token that opens it.</summary>
/// <param name="Path">Its full path.</param>
/// <param name="Bookmark">The operating system's token.</param>
internal sealed record FileGrant(string Path, byte[] Bookmark);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(List<FileGrant>))]
internal sealed partial class FileGrantsJsonContext : JsonSerializerContext;

using EdsDcfStudio.Core.Settings;

namespace EdsDcfStudio.Core.Documents;

/// <summary>
/// Whether two paths name one file. Comparing the strings is not enough before something is
/// overwritten: a relative segment, another case on a file system that ignores it, or a symbolic
/// link names the same file in other words. A hard link cannot be told by its path.
/// </summary>
public static class FilePaths
{
    // As many links as Linux follows before it gives up on a loop.
    private const int MaximumLinks = 40;

    /// <summary><see langword="true"/> when both paths lead to the same file, as far as paths can tell.</summary>
    public static bool AreSameFile(string first, string second)
        => RecentFileList.PathComparer.Equals(Resolve(first), Resolve(second));

    /// <summary>
    /// The full path of <paramref name="path"/> with every symbolic link in it followed: the file
    /// itself and the folders above it. Parts that do not exist, or cannot be read, stay as they are.
    /// </summary>
    public static string Resolve(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        int followed = 0;
        return Resolve(Path.GetFullPath(path), ref followed);
    }

    private static string Resolve(string fullPath, ref int followed)
    {
        if (Path.GetDirectoryName(fullPath) is not { } parent)
        {
            return fullPath; // A root.
        }

        string current = Path.Join(Resolve(parent, ref followed), Path.GetFileName(fullPath));
        try
        {
            FileSystemInfo entry = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (entry.LinkTarget is { } target && followed++ < MaximumLinks)
            {
                return Resolve(Path.GetFullPath(target, Path.GetDirectoryName(current)!), ref followed);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not readable: the path as it is.
        }

        return current;
    }
}

namespace EdsDcfStudio.Core.Settings;

/// <summary>The rules of the list of recently used files: most recent first, each file once, bounded.</summary>
public static class RecentFileList
{
    /// <summary>How many files the list keeps.</summary>
    public const int Capacity = 8;

    /// <summary>File names differ by case on Linux only.</summary>
    public static StringComparer PathComparer { get; } =
        OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    /// <summary>Returns <paramref name="files"/> with <paramref name="filePath"/> moved or added to the front.</summary>
    public static IReadOnlyList<string> Add(IReadOnlyList<string> files, string filePath)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string fullPath = Path.GetFullPath(filePath);
        return [fullPath, .. files.Where(f => !PathComparer.Equals(f, fullPath)).Take(Capacity - 1)];
    }

    /// <summary>Returns <paramref name="files"/> without <paramref name="filePath"/>.</summary>
    public static IReadOnlyList<string> Remove(IReadOnlyList<string> files, string filePath)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string fullPath = Path.GetFullPath(filePath);
        return [.. files.Where(f => !PathComparer.Equals(f, fullPath))];
    }
}

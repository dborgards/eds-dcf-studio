using System.Text;

namespace EdsDcfStudio.Core.Reports;

/// <summary>Writes a report to a file without ever writing into what already stands at its path.</summary>
public static class ReportFile
{
    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Writes <paramref name="text"/> as UTF-8 without a byte-order mark to a temporary file beside
    /// <paramref name="path"/> and renames that to it. A symbolic link at the path is replaced, not
    /// followed, and another name of the same file (a hard link) keeps the old content.
    /// </summary>
    /// <param name="path">Where the report goes.</param>
    /// <param name="text">The report.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    /// <exception cref="UnauthorizedAccessException">The target is write-protected.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public static async Task WriteAsync(string path, string text, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(text);

        await WriteFileAsync(path, temp => File.WriteAllTextAsync(temp, text, Encoding, cancellationToken)).ConfigureAwait(false);
    }

    /// <summary>Write a binary report with the same replacement and permission rules.</summary>
    public static Task WriteBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(bytes);
        return WriteFileAsync(path, temp => File.WriteAllBytesAsync(temp, bytes, cancellationToken));
    }

    private static async Task WriteFileAsync(string path, Func<string, Task> write)
    {
        string fullPath = Path.GetFullPath(path);
        var target = new FileInfo(fullPath);
        bool replacesFile = target.LinkTarget is null && target.Exists;

        // Renaming needs write access to the folder only; a write-protected report stays as it is.
        if (replacesFile && target.IsReadOnly)
        {
            throw new UnauthorizedAccessException($"'{fullPath}' is read-only.");
        }

        string temporaryPath = Path.Join(Path.GetDirectoryName(fullPath), $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await write(temporaryPath).ConfigureAwait(false);
            if (replacesFile && !OperatingSystem.IsWindows())
            {
                // The new file keeps the permissions of the one it replaces.
                File.SetUnixFileMode(temporaryPath, File.GetUnixFileMode(fullPath));
            }

            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        finally
        {
            // Gone after the rename; left over after a failure.
            try
            {
                File.Delete(temporaryPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Not worth hiding the result behind a leftover.
            }
        }
    }
}

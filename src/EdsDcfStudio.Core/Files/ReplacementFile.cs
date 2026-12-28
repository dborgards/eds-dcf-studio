namespace EdsDcfStudio.Core.Files;

/// <summary>
/// The new content of a file, written to a temporary file first, so that the target is never half
/// written. The temporary file lies beside the target; a sandbox that allows only the target itself
/// gets it in a folder the system provides on the same volume.
/// </summary>
internal sealed class ReplacementFile : IDisposable
{
    private readonly string _targetPath;
    private readonly string? _ownFolder;

    private ReplacementFile(string targetPath, string temporaryPath, string? ownFolder)
    {
        _targetPath = targetPath;
        TemporaryPath = temporaryPath;
        _ownFolder = ownFolder;
    }

    /// <summary>The file that holds the new content.</summary>
    public string TemporaryPath { get; }

    /// <summary>Writes the new content of <paramref name="targetPath"/> to a temporary file.</summary>
    /// <param name="targetPath">The full path of the file to replace or create, not a link.</param>
    /// <param name="write">Writes the content to the path it is given.</param>
    public static async Task<ReplacementFile> CreateAsync(string targetPath, Func<string, Task> write)
    {
        string name = $".{Path.GetFileName(targetPath)}.{Guid.NewGuid():N}.tmp";
        FileGrants? grants = FileGrants.Current;
        try
        {
            return await WriteAsync(new ReplacementFile(targetPath, Path.Join(Path.GetDirectoryName(targetPath), name), null), write).ConfigureAwait(false);
        }
        catch (UnauthorizedAccessException) when (grants is not null)
        {
            if (grants.CreateReplacementFolder(targetPath) is not { } folder)
            {
                throw;
            }

            return await WriteAsync(new ReplacementFile(targetPath, Path.Join(folder, name), folder), write).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Puts the new content in place of the target, whose previous content survives as
    /// <c>&lt;name&gt;.bak</c> beside it, or in the application's own folder where nothing can be
    /// written beside it. An older backup is overwritten.
    /// </summary>
    public void ReplaceWithBackup()
    {
        if (_ownFolder is null)
        {
            File.Replace(TemporaryPath, _targetPath, _targetPath + ".bak", ignoreMetadataErrors: true);
            return;
        }

        // Copied, not moved: the target stays in place until the new file takes its name.
        File.Copy(_targetPath, FileGrants.Current!.BackupPathFor(_targetPath), overwrite: true);
        File.Move(TemporaryPath, _targetPath, overwrite: true);
    }

    /// <summary>Gives the new content the target's name.</summary>
    /// <param name="overwrite">Whether a file that is there is replaced; without, it is an error.</param>
    public void Move(bool overwrite) => File.Move(TemporaryPath, _targetPath, overwrite);

    /// <summary>Removes what is left of the temporary file: nothing after it took its place, the file after a failure.</summary>
    public void Dispose()
    {
        try
        {
            File.Delete(TemporaryPath);
            if (_ownFolder is not null)
            {
                Directory.Delete(_ownFolder, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not worth hiding the result behind a leftover.
        }
    }

    private static async Task<ReplacementFile> WriteAsync(ReplacementFile file, Func<string, Task> write)
    {
        try
        {
            // Created here, so that a refusal is always the same exception: EdsDcfNet's writers wrap it in their own.
            await File.WriteAllBytesAsync(file.TemporaryPath, []).ConfigureAwait(false);
            await write(file.TemporaryPath).ConfigureAwait(false);
            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }
}

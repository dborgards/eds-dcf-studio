namespace EdsDcfStudio.Core.Files;

/// <summary>
/// What the operating system offers a sandboxed application for files outside its own folder
/// (macOS: security-scoped bookmarks). The seam between <see cref="FileGrants"/> and the platform.
/// </summary>
public interface ISecurityScope
{
    /// <summary>Makes a token that gives a later run access to <paramref name="path"/>.</summary>
    /// <param name="path">A file or folder this run has access to.</param>
    /// <returns>The token, or <see langword="null"/> when the system gives none.</returns>
    byte[]? CreateBookmark(string path);

    /// <summary>Takes up the access <paramref name="bookmark"/> stands for, until the application ends.</summary>
    /// <param name="bookmark">A token made by <see cref="CreateBookmark"/>.</param>
    /// <returns><see langword="true"/> when the file or folder can be used now.</returns>
    bool Open(byte[] bookmark);

    /// <summary>Whether the content of <paramref name="folder"/> can be listed.</summary>
    /// <param name="folder">The full path of a folder.</param>
    bool CanList(string folder);

    /// <summary>
    /// Creates an empty folder this application may write to, on the volume of <paramref name="targetPath"/>,
    /// so that a file made there can replace the target in one step.
    /// </summary>
    /// <param name="targetPath">The file that is to be replaced or created.</param>
    /// <returns>The folder, which the caller deletes, or <see langword="null"/> when the system gives none.</returns>
    string? CreateReplacementFolder(string targetPath);
}

namespace EdsDcfStudio.Core.Diagnostics;

/// <summary>
/// The user manual: one PDF in German and one in English. Both come with every package, so the manual
/// can be read without a network and describes the version that is running.
/// </summary>
public static class UserManual
{
    /// <summary>The folder of the PDFs: beside the executable, or in the resources of the macOS bundle.</summary>
    public const string FolderName = "Manual";

    /// <summary>The file for a UI language: the German one for German, the English one for all others.</summary>
    /// <param name="language">A two-letter language code.</param>
    public static string FileName(string language)
        => string.Equals(language, "de", StringComparison.OrdinalIgnoreCase)
            ? "EdsDcf-Studio-Handbuch-de.pdf"
            : "EdsDcf-Studio-Manual-en.pdf";

    /// <summary>The same file on the project's website, for a copy of the application without the PDFs.</summary>
    /// <param name="language">A two-letter language code.</param>
    public static Uri Online(string language) => new($"https://studio.eds-dcf.net/manual/{FileName(language)}");

    /// <summary>The full path of the PDF that came with the application.</summary>
    /// <param name="applicationDirectory">The folder of the executable.</param>
    /// <param name="language">A two-letter language code.</param>
    /// <returns><see langword="null"/> when there is none, for example when the executable was copied alone.</returns>
    public static string? Find(string applicationDirectory, string language)
    {
        ArgumentNullException.ThrowIfNull(applicationDirectory);

        // Contents/MacOS holds the executable of a bundle, Contents/Resources everything else.
        string[] folders =
        [
            Path.Join(applicationDirectory, FolderName),
            Path.Join(applicationDirectory, "..", "Resources", FolderName),
        ];
        return folders
            .Select(folder => Path.GetFullPath(Path.Join(folder, FileName(language))))
            .FirstOrDefault(File.Exists);
    }
}

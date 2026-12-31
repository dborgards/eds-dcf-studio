namespace EdsDcfStudio.App.Services;

/// <summary>Tells whether a store installed the application and so keeps it up to date.</summary>
internal static class StoreInstallation
{
    /// <summary><see langword="true"/> for the package of the Microsoft Store and the Mac App Store variant.</summary>
    public static bool IsCurrent => MacSecurityScope.IsSandboxed || IsWindowsPackage(AppContext.BaseDirectory);

    /// <summary>
    /// Whether the folder of the executable is that of an MSIX package. Its manifest lies beside the
    /// executable (<c>eng/package-msix.ps1</c>), and no other download has one.
    /// </summary>
    /// <param name="applicationDirectory">The folder of the executable.</param>
    internal static bool IsWindowsPackage(string applicationDirectory)
        => File.Exists(Path.Join(applicationDirectory, "AppxManifest.xml"));
}

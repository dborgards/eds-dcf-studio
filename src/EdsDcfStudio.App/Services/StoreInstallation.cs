using System.Runtime.InteropServices;

namespace EdsDcfStudio.App.Services;

/// <summary>Tells whether a store installed the application and so keeps it up to date.</summary>
internal static class StoreInstallation
{
    private const int NoPackage = 15700; // APPMODEL_ERROR_NO_PACKAGE

    /// <summary><see langword="true"/> for the package of the Microsoft Store and the Mac App Store variant.</summary>
    public static bool IsCurrent => MacSecurityScope.IsSandboxed || (OperatingSystem.IsWindows() && HasPackageIdentity());

    // Without a buffer the call only says how long the name is, or that there is no package.
    private static bool HasPackageIdentity()
    {
        uint length = 0;
        return GetCurrentPackageFullName(ref length, 0) != NoPackage;
    }

    [DllImport("kernel32.dll")]
    private static extern int GetCurrentPackageFullName(ref uint length, nint fullName);
}

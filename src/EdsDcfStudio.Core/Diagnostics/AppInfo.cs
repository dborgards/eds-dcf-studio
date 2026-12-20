using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using EdsDcfNet;

namespace EdsDcfStudio.Core.Diagnostics;

/// <summary>
/// What a bug report needs to say about the running application: its version, the commit it was
/// built from, and the runtime and platform it runs on.
/// </summary>
/// <param name="Version">The SemVer version, e.g. <c>0.4.0</c> or <c>0.4.1-ci.7</c>.</param>
/// <param name="Commit">The full hash of the commit the build was made from, if the build recorded one.</param>
/// <param name="Runtime">The .NET runtime, e.g. <c>.NET 10.0.1</c>.</param>
/// <param name="OperatingSystem">The operating system as it describes itself.</param>
/// <param name="Architecture">The process architecture, e.g. <c>Arm64</c>.</param>
/// <param name="EdsDcfNetVersion">The version of the EdsDcfNet library in use.</param>
/// <param name="UiFrameworkVersion">The version of the UI framework, supplied by the view layer.</param>
public sealed record AppInfo(
    string Version,
    string? Commit,
    string Runtime,
    string OperatingSystem,
    string Architecture,
    string EdsDcfNetVersion,
    string? UiFrameworkVersion)
{
    /// <summary>The first eight characters of <see cref="Commit"/>, as commits are usually quoted.</summary>
    public string? ShortCommit => Commit is { Length: > 8 } commit ? commit[..8] : Commit;

    /// <summary>
    /// Reads the information from the application's assembly. The version and commit come from its
    /// informational version (<c>0.4.0+&lt;commit&gt;</c>), which the .NET SDK stamps at build time.
    /// </summary>
    /// <param name="application">The application's main assembly.</param>
    /// <param name="uiFramework">An assembly of the UI framework, to report its version.</param>
    public static AppInfo FromAssembly(Assembly application, Assembly? uiFramework = null)
    {
        ArgumentNullException.ThrowIfNull(application);

        (string version, string? commit) = SplitInformationalVersion(InformationalVersion(application));

        return new AppInfo(
            version,
            commit,
            RuntimeInformation.FrameworkDescription,
            RuntimeInformation.OSDescription,
            RuntimeInformation.ProcessArchitecture.ToString(),
            SplitInformationalVersion(InformationalVersion(typeof(CanOpenFile).Assembly)).Version,
            uiFramework is null ? null : SplitInformationalVersion(InformationalVersion(uiFramework)).Version);
    }

    /// <summary>Splits <c>1.2.3-rc.1+abcdef</c> into the version and the build metadata after <c>+</c>.</summary>
    public static (string Version, string? Commit) SplitInformationalVersion(string informationalVersion)
    {
        ArgumentNullException.ThrowIfNull(informationalVersion);

        int plus = informationalVersion.IndexOf('+', StringComparison.Ordinal);
        return plus < 0
            ? (informationalVersion, null)
            : (informationalVersion[..plus], informationalVersion[(plus + 1)..] is { Length: > 0 } metadata ? metadata : null);
    }

    /// <summary>
    /// The information as plain text for pasting into an issue. Deliberately English and not
    /// localized: the reader is whoever handles the report.
    /// </summary>
    public string ToReport()
    {
        var report = new StringBuilder();
        report.AppendLine(CultureInfo.InvariantCulture, $"EdsDcf Studio {Version}");
        report.AppendLine(CultureInfo.InvariantCulture, $"Commit: {Commit ?? "unknown"}");
        report.AppendLine(CultureInfo.InvariantCulture, $"EdsDcfNet: {EdsDcfNetVersion}");
        if (UiFrameworkVersion is not null)
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"Avalonia: {UiFrameworkVersion}");
        }

        report.AppendLine(CultureInfo.InvariantCulture, $"Runtime: {Runtime}");
        report.Append(CultureInfo.InvariantCulture, $"Platform: {OperatingSystem} ({Architecture})");
        return report.ToString();
    }

    private static string InformationalVersion(Assembly assembly)
        => assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "0.0.0";
}

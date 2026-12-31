using Avalonia.Platform.Storage;
using EdsDcfStudio.Core.Diagnostics;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.App.Services;

/// <summary>Hands the address of the latest release to the operating system, which opens it in the browser.</summary>
/// <param name="launcher">Returns the launcher of the main window; <see langword="null"/> while there is no window.</param>
internal sealed class ReleasePageService(Func<ILauncher?> launcher) : IReleasePageService
{
    /// <inheritdoc />
    public async Task<bool> OpenAsync()
        => launcher() is { } system && await system.LaunchUriAsync(ProjectLinks.LatestRelease);
}

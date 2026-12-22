using Avalonia.Controls;
using Avalonia.Platform.Storage;
using EdsDcfStudio.Core.Diagnostics;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.App.Services;

/// <summary>Opens the PDF that came with the application, else the one on the website.</summary>
/// <param name="owner">Returns the main window, whose launcher opens files.</param>
/// <param name="applicationDirectory">The folder of the executable.</param>
internal sealed class ManualService(Func<TopLevel?> owner, string applicationDirectory) : IManualService
{
    /// <inheritdoc />
    public async Task<bool> OpenAsync(string language)
    {
        if (owner()?.Launcher is not { } launcher)
        {
            return false;
        }

        return (UserManual.Find(applicationDirectory, language) is { } path && await launcher.LaunchFileInfoAsync(new FileInfo(path)))
            || await launcher.LaunchUriAsync(UserManual.Online(language));
    }
}

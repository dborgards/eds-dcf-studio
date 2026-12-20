using Avalonia.Controls;
using Avalonia.Input.Platform;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.App.Services;

/// <summary>Writes to the clipboard of the main window.</summary>
internal sealed class ClipboardService(Func<TopLevel?> owner) : IClipboardService
{
    /// <inheritdoc />
    public async Task SetTextAsync(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Without a window there is no clipboard to write to.
        if (owner()?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
        }
    }
}

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.App.Services;

/// <summary>Writes to and reads from the clipboard of the main window.</summary>
internal sealed class ClipboardService(Func<TopLevel?> owner) : IClipboardService
{
    /// <summary>The format copied objects have on the clipboard, beside the text for other applications.</summary>
    internal static readonly DataFormat<string> ObjectsFormat = DataFormat.CreateStringApplicationFormat("edsdcf-studio-objects");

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

    /// <inheritdoc />
    public async Task SetObjectsAsync(string text, string objects)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(objects);
        if (owner()?.Clipboard is { } clipboard)
        {
            var item = DataTransferItem.CreateText(text);
            item.Set(ObjectsFormat, objects);
            // Not disposed here: the clipboard does that once it is unused.
            var data = new DataTransfer();
            data.Add(item);
            await clipboard.SetDataAsync(data);
        }
    }

    /// <inheritdoc />
    public Task<string?> GetObjectsAsync()
        => owner()?.Clipboard is { } clipboard ? clipboard.TryGetValueAsync(ObjectsFormat) : Task.FromResult<string?>(null);
}

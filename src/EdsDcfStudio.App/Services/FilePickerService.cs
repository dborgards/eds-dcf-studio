using Avalonia.Controls;
using Avalonia.Platform.Storage;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.App.Services;

/// <inheritdoc />
/// <param name="owner">Returns the window the dialog belongs to; <see langword="null"/> before one exists.</param>
internal sealed class FilePickerService(Func<TopLevel?> owner, ILocalizer localizer) : IFilePickerService
{
    /// <inheritdoc />
    public async Task<string?> PickDeviceDescriptionAsync()
    {
        if (owner() is not { } topLevel)
        {
            return null;
        }

        IReadOnlyList<IStorageFile> files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = localizer["FileDialog_Title"],
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(localizer["FileDialog_Filter"])
                {
                    Patterns = [.. DeviceDescriptionFormats.Extensions.Select(e => "*" + e)],
                },
                FilePickerFileTypes.All,
            ],
        });

        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    /// <inheritdoc />
    public async Task<string?> PickSaveLocationAsync(string suggestedFileName)
    {
        if (owner() is not { } topLevel)
        {
            return null;
        }

        IStorageFile? file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = localizer["SaveDialog_Title"],
            SuggestedFileName = suggestedFileName,
            DefaultExtension = "eds",
            ShowOverwritePrompt = true,

            // A new device is a device type description: EDS, or its XML counterpart XDD.
            FileTypeChoices =
            [
                new FilePickerFileType("EDS (CiA 306)") { Patterns = ["*.eds"] },
                new FilePickerFileType("XDD (CiA 311)") { Patterns = ["*.xdd"] },
            ],
        });

        return file?.TryGetLocalPath();
    }
}

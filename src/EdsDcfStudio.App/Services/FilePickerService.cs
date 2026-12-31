using Avalonia.Controls;
using Avalonia.Platform.Storage;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Core.Reports;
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
    public async Task<string?> PickSaveLocationAsync(string suggestedFileName, DeviceDescriptionFormat? format = null, bool orCounterpart = false)
    {
        if (owner() is not { } topLevel)
        {
            return null;
        }

        IStorageFile? file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = localizer["SaveDialog_Title"],
            SuggestedFileName = suggestedFileName,
            DefaultExtension = Extension(format ?? DeviceDescriptionFormat.Eds),
            ShowOverwritePrompt = true,

            // A new device is a device type description: EDS, or its XML counterpart XDD.
            FileTypeChoices = format is { } own
                ? orCounterpart ? [FileType(own), FileType(FormatConversion.CounterpartOf(own))] : [FileType(own)]
                : [FileType(DeviceDescriptionFormat.Eds), FileType(DeviceDescriptionFormat.Xdd)],
        });

        return file?.TryGetLocalPath();
    }

    private static string Extension(DeviceDescriptionFormat format) => format.ToString().ToLowerInvariant();

    // Format names, never translated.
    private static FilePickerFileType FileType(DeviceDescriptionFormat format)
    {
        string standard = format.IsIni() ? "CiA 306" : "CiA 311";
        return new FilePickerFileType($"{format.ToString().ToUpperInvariant()} ({standard})") { Patterns = ["*." + Extension(format)] };
    }

    /// <inheritdoc />
    public async Task<string?> PickReportLocationAsync(string suggestedFileName, IReadOnlyList<ReportFormat> formats)
    {
        ArgumentNullException.ThrowIfNull(formats);
        if (owner() is not { } topLevel)
        {
            return null;
        }

        IStorageFile? file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = localizer["ReportDialog_Title"],
            SuggestedFileName = suggestedFileName,
            DefaultExtension = ReportFormats.ExtensionOf(formats[0])[1..],
            ShowOverwritePrompt = true,

            // The writer is chosen by the extension of the path that comes back; the names are format names, never translated.
            FileTypeChoices = [.. formats.Select(format => new FilePickerFileType(ReportFormats.NameOf(format)) { Patterns = [$"*{ReportFormats.ExtensionOf(format)}"] })],
        });

        return file?.TryGetLocalPath();
    }

    /// <inheritdoc />
    public Task<string?> PickFolderAsync() => PickFolderAsync("Folder_PickerTitle", null);

    /// <inheritdoc />
    public Task<string?> PickFolderToAllowAsync(string? startFolder) => PickFolderAsync("Folder_AllowTitle", startFolder);

    private async Task<string?> PickFolderAsync(string titleKey, string? startFolder)
    {
        if (owner() is not { } topLevel)
        {
            return null;
        }

        IReadOnlyList<IStorageFolder> folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = localizer[titleKey],
            SuggestedStartLocation = startFolder is null ? null : await topLevel.StorageProvider.TryGetFolderFromPathAsync(startFolder),
            AllowMultiple = false,
        });

        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    /// <inheritdoc />
    public async Task<string?> PickPdoTestsAsync()
    {
        if (owner() is not { } topLevel)
        {
            return null;
        }

        IReadOnlyList<IStorageFile> files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = localizer["Sim_TestsOpenTitle"],
            AllowMultiple = false,
            FileTypeFilter = [PdoTests()],
        });

        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    /// <inheritdoc />
    public async Task<string?> PickPdoTestsLocationAsync(string suggestedPath)
    {
        if (owner() is not { } topLevel)
        {
            return null;
        }

        IStorageFile? file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = localizer["Sim_TestsSaveTitle"],
            SuggestedFileName = Path.GetFileName(suggestedPath),
            SuggestedStartLocation = Path.GetDirectoryName(suggestedPath) is { Length: > 0 } folder
                ? await topLevel.StorageProvider.TryGetFolderFromPathAsync(folder)
                : null,
            DefaultExtension = "json",

            // The test case is added to a file that is there.
            ShowOverwritePrompt = false,
            FileTypeChoices = [PdoTests()],
        });

        return file?.TryGetLocalPath();
    }

    private FilePickerFileType PdoTests() => new(localizer["Sim_TestsFileType"]) { Patterns = ["*.json"] };

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> PickConfigurationsAsync()
    {
        if (owner() is not { } topLevel)
        {
            return [];
        }

        IReadOnlyList<IStorageFile> files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = localizer["Migrate_AddConfigurations"],
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("DCF, XDC") { Patterns = ["*.dcf", "*.xdc"] }, FilePickerFileTypes.All],
        });

        return [.. files.Select(f => f.TryGetLocalPath()).OfType<string>()];
    }

    /// <inheritdoc />
    public async Task<string?> PickDbcAsync()
    {
        if (owner() is not { } topLevel)
        {
            return null;
        }

        IReadOnlyList<IStorageFile> files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = localizer["DbcCompare_Choose"],
            AllowMultiple = false,
            FileTypeFilter = [DbcFileType, FilePickerFileTypes.All],
        });

        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    /// <inheritdoc />
    public async Task<string?> PickMigrationRulesAsync()
    {
        if (owner() is not { } topLevel)
        {
            return null;
        }

        IReadOnlyList<IStorageFile> files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = localizer["Migrate_ChooseRules"],
            AllowMultiple = false,
            FileTypeFilter = [RulesFileType, FilePickerFileTypes.All],
        });

        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    /// <inheritdoc />
    public async Task<string?> PickMigrationRulesLocationAsync(string suggestedPath)
    {
        if (owner() is not { } topLevel)
        {
            return null;
        }

        IStorageFile? file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = localizer["Migrate_RulesLocation"],
            SuggestedFileName = Path.GetFileName(suggestedPath),
            SuggestedStartLocation = Path.GetDirectoryName(suggestedPath) is { Length: > 0 } folder ? await topLevel.StorageProvider.TryGetFolderFromPathAsync(folder) : null,
            DefaultExtension = "json",

            // Rules are added to a file that is there.
            ShowOverwritePrompt = false,
            FileTypeChoices = [RulesFileType],
        });

        return file?.TryGetLocalPath();
    }

    private static FilePickerFileType DbcFileType { get; } = new("DBC") { Patterns = ["*.dbc", "*.DBC"] };

    private FilePickerFileType RulesFileType => new(localizer["Migrate_RulesFilter"]) { Patterns = ["*" + MigrationRuleFile.Extension] };
}

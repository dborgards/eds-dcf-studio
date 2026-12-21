namespace EdsDcfStudio.Presentation.Services;

/// <summary>Asks the user for files. Implemented by the view layer with the platform's dialogs.</summary>
public interface IFilePickerService
{
    /// <summary>Lets the user choose a device description to open.</summary>
    /// <returns>The chosen file's path, or <see langword="null"/> if the user cancelled.</returns>
    Task<string?> PickDeviceDescriptionAsync();

    /// <summary>Lets the user choose where to save a new device description (EDS or XDD).</summary>
    /// <param name="suggestedFileName">The file name the dialog starts with.</param>
    /// <returns>The chosen path, or <see langword="null"/> if the user cancelled.</returns>
    Task<string?> PickSaveLocationAsync(string suggestedFileName);

    /// <summary>
    /// Lets the user choose where to write a validation report. The dialog offers HTML, Markdown,
    /// SARIF and JSON; the extension of the chosen path tells which one was meant.
    /// </summary>
    /// <param name="suggestedFileName">The file name, without extension, the dialog starts with.</param>
    /// <returns>The chosen path, or <see langword="null"/> if the user cancelled.</returns>
    Task<string?> PickReportLocationAsync(string suggestedFileName);

    /// <summary>
    /// Lets the user choose a folder whose device descriptions are to be validated. Nothing in the
    /// folder is written.
    /// </summary>
    /// <returns>The chosen folder's path, or <see langword="null"/> if the user cancelled.</returns>
    Task<string?> PickFolderAsync();
}

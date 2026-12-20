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
}

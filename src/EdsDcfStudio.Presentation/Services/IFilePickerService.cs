using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Presentation.Services;

/// <summary>Asks the user for files. Implemented by the view layer with the platform's dialogs.</summary>
public interface IFilePickerService
{
    /// <summary>Lets the user choose a device description to open.</summary>
    /// <returns>The chosen file's path, or <see langword="null"/> if the user cancelled.</returns>
    Task<string?> PickDeviceDescriptionAsync();

    /// <summary>Lets the user choose where to save a device description.</summary>
    /// <param name="suggestedFileName">The file name the dialog starts with.</param>
    /// <param name="format">
    /// The format to offer, that of the document; <see langword="null"/> offers what a new device
    /// description can be saved as (EDS or XDD).
    /// </param>
    /// <param name="orCounterpart">Whether to offer the format it can be converted to as well, as the second one.</param>
    /// <returns>The chosen path, or <see langword="null"/> if the user cancelled.</returns>
    Task<string?> PickSaveLocationAsync(string suggestedFileName, DeviceDescriptionFormat? format = null, bool orCounterpart = false);

    /// <summary>
    /// Lets the user choose where to write a validation report. The dialog offers HTML, Markdown,
    /// SARIF and JSON; the extension of the chosen path tells which one was meant.
    /// </summary>
    /// <param name="suggestedFileName">The file name, without extension, the dialog starts with.</param>
    /// <param name="formats">The formats the report can be written in; the first is the one the dialog starts with.</param>
    /// <returns>The chosen path, or <see langword="null"/> if the user cancelled.</returns>
    Task<string?> PickReportLocationAsync(string suggestedFileName, IReadOnlyList<ReportFormat> formats);

    /// <summary>
    /// Lets the user choose a folder whose device descriptions are to be validated. Nothing in the
    /// folder is written.
    /// </summary>
    /// <returns>The chosen folder's path, or <see langword="null"/> if the user cancelled.</returns>
    Task<string?> PickFolderAsync();

    /// <summary>Lets the user choose a folder a sandboxed application may read and write from now on.</summary>
    /// <param name="startFolder">The folder the dialog starts in, or <see langword="null"/>.</param>
    /// <returns>The chosen folder's path, or <see langword="null"/> if the user cancelled.</returns>
    Task<string?> PickFolderToAllowAsync(string? startFolder);

    /// <summary>Lets the user choose a file with test cases of PDOs.</summary>
    /// <returns>The chosen file's path, or <see langword="null"/> if the user cancelled.</returns>
    Task<string?> PickPdoTestsAsync();

    /// <summary>
    /// Lets the user choose the file in which test cases of PDOs are kept. One that is there already
    /// is added to, not overwritten.
    /// </summary>
    /// <param name="suggestedPath">Where the dialog starts, with the file name; the name alone for a document that was never saved.</param>
    /// <returns>The chosen path, or <see langword="null"/> if the user cancelled.</returns>
    Task<string?> PickPdoTestsLocationAsync(string suggestedPath);

    /// <summary>Lets the user choose a DBC file to compare with.</summary>
    /// <returns>The chosen file's path, or <see langword="null"/> if the user cancelled.</returns>
    Task<string?> PickDbcAsync();

    /// <summary>Lets the user choose one or more configurations (DCF, XDC).</summary>
    /// <returns>The paths of the chosen files; empty if the user cancelled.</returns>
    Task<IReadOnlyList<string>> PickConfigurationsAsync();

    /// <summary>Lets the user choose a file with migration rules to read.</summary>
    /// <returns>The chosen file's path, or <see langword="null"/> if the user cancelled.</returns>
    Task<string?> PickMigrationRulesAsync();

    /// <summary>
    /// Lets the user choose the file migration rules are written to. An existing one is added to, not
    /// replaced, so the dialog does not warn about it.
    /// </summary>
    /// <param name="suggestedPath">Where the rules belong: beside the new device description. A name alone when that was never saved.</param>
    /// <returns>The chosen path, or <see langword="null"/> if the user cancelled.</returns>
    Task<string?> PickMigrationRulesLocationAsync(string suggestedPath);
}

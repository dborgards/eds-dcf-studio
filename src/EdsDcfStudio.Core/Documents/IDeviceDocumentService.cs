using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Documents;

/// <summary>
/// Opens, creates, saves and validates device descriptions. The only place that performs file I/O.
/// </summary>
public interface IDeviceDocumentService
{
    /// <summary>Reads the file at <paramref name="filePath"/>; the format follows from its extension.</summary>
    /// <exception cref="DeviceDocumentException">
    /// The extension is not supported, the file cannot be read, or its content cannot be parsed.
    /// </exception>
    Task<DeviceDocument> OpenAsync(string filePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new, unsaved device description from <paramref name="template"/> with the
    /// identity given in <paramref name="options"/>.
    /// </summary>
    DeviceDocument CreateFromTemplate(DeviceTemplate template, NewDeviceOptions options);

    /// <summary>
    /// Writes a <em>new</em> document to <paramref name="filePath"/> — as EDS or XDD, by
    /// extension — and returns the document that now belongs to that file.
    /// </summary>
    /// <remarks>
    /// Only documents created by <see cref="CreateFromTemplate"/> can be saved. Writing a document
    /// that was read from a file is not offered until lossless round trips are proven
    /// (docs/ROADMAP.md, milestone M3).
    /// </remarks>
    /// <exception cref="DeviceDocumentException">
    /// The extension does not fit the document, or the file cannot be written.
    /// </exception>
    Task<DeviceDocument> SaveAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default);

    /// <summary>Runs the EdsDcfNet model validation (CiA 306 / CiA 311 rules) on the document.</summary>
    IReadOnlyList<ValidationIssue> Validate(DeviceDocument document);

    /// <summary>
    /// The text to show for <paramref name="document"/> beside its structured view: the file's
    /// text for a document that was read or saved, and for a new one what EdsDcfNet would write
    /// if it were saved now (nothing is written).
    /// </summary>
    /// <returns><see langword="null"/> when a new document cannot be rendered.</returns>
    string? GetSourceText(DeviceDocument document);

    /// <summary>
    /// Checks the raw EDS or DCF text with <c>CanOpenIniValidator</c>. The base rules yield the
    /// findings that name a line (the model validation reports the others); profile findings and
    /// reader diagnostics are kept with or without a line. Other formats, and text the validator
    /// cannot check, yield none.
    /// </summary>
    /// <param name="document">The document the text belongs to; decides the INI dialect.</param>
    /// <param name="sourceText">The text, as returned by <see cref="GetSourceText"/>.</param>
    /// <param name="options">
    /// What to report beyond the base rules; <see langword="null"/> means the base rules only.
    /// <see cref="SourceValidationOptions.Rules"/> gives the rules the severities of the project
    /// configuration for the document's file.
    /// </param>
    IReadOnlyList<IniValidationIssue> ValidateSource(DeviceDocument document, string sourceText, SourceValidationOptions? options = null);
}

using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Documents;

/// <summary>A converted document and what it does not carry as its source had it.</summary>
/// <param name="Document">The new, unsaved document.</param>
/// <param name="Losses">The differences; empty when everything was carried over.</param>
public sealed record ConversionResult(DeviceDocument Document, IReadOnlyList<ConversionLoss> Losses);

/// <summary>
/// Opens, creates, saves and validates device descriptions. The only place that performs file I/O.
/// </summary>
public interface IDeviceDocumentService
{
    /// <summary>Reads the file at <paramref name="filePath"/>; the format follows from its extension.</summary>
    /// <exception cref="DeviceDocumentException">
    /// The extension is not supported, the file cannot be read, or its content cannot be parsed
    /// (also: its bytes are not valid in the encoding its byte-order mark names).
    /// </exception>
    Task<DeviceDocument> OpenAsync(string filePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new, unsaved device description from <paramref name="template"/> with the
    /// identity given in <paramref name="options"/>.
    /// </summary>
    DeviceDocument CreateFromTemplate(DeviceTemplate template, NewDeviceOptions options);

    /// <summary>
    /// Creates a new, unsaved DCF for one node from an EDS document as its model is now (changes
    /// that are not saved are in it), or an XDC from an XDD. The source stays as it is. The
    /// configuration is named after it with the extension <c>.dcf</c> or <c>.xdc</c>; <c>LastEDS</c>
    /// names the EDS file and is empty for an EDS that was never saved, and in an XDC.
    /// </summary>
    /// <param name="dataSheet">A document of format EDS or XDD.</param>
    /// <param name="options">The node.</param>
    /// <exception cref="ArgumentException">The document is a configuration.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The node-ID or the bit rate is out of range.</exception>
    DeviceDocument CreateConfiguration(DeviceDocument dataSheet, DcfOptions options);

    /// <summary>
    /// Converts a document, as its model is now, into the counterpart format (EDS and XDD, DCF and
    /// XDC): a new, unsaved document named after the source, with the report of what it does not
    /// carry as the source had it. The source stays as it is.
    /// </summary>
    /// <param name="source">Any document.</param>
    /// <exception cref="DeviceDocumentException">The model cannot be written in the other format.</exception>
    ConversionResult Convert(DeviceDocument source);

    /// <summary>
    /// Saves <paramref name="document"/> to <paramref name="filePath"/> and returns the document
    /// that now belongs to that file.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A new document</b> is written in its own format; one from a template
    /// (<see cref="CreateFromTemplate"/>) as EDS or XDD, by extension. CR LF line endings and UTF-8
    /// without a byte-order mark on every platform, for INI and XML.
    /// </para>
    /// <para>
    /// <b>An opened document</b> is saved to the file it was read from, or to another path of the
    /// same format ("Save as"; the original then stays untouched), losslessly: the original
    /// text is updated through the library's <c>UpdateString</c> of the format, so
    /// only what carries a change differs, and it is written in the encoding, with the
    /// byte-order mark and the line endings it had. An unchanged document saved to its own file
    /// yields the same bytes. Otherwise the save records <c>ModificationDate</c> and
    /// <c>ModificationTime</c> (XML: <c>fileModificationDate</c>/<c>Time</c>), and for another path
    /// <c>FileName</c>, in the model and the file (a failed save takes them back); <c>ModifiedBy</c>,
    /// <c>FileVersion</c> and <c>FileRevision</c> are the user's. The rewriting writer is never used
    /// as a fallback. A change the library cannot write, or (XML) one that is not in the text read
    /// back, fails the save. A new document and an opened one are both written to a temporary file
    /// first; the target is then replaced and its previous content stays beside it as
    /// <c>&lt;name&gt;.bak</c> (an older backup is overwritten). When the file already holds exactly
    /// the bytes to write, it is left alone: no write, no backup, and the call still succeeds.
    /// </para>
    /// <para>
    /// <b>A file that somebody else changed</b> since the document was read or last saved is not
    /// overwritten by a save to the document's own path, also when the document itself is unchanged.
    /// The save fails; the file, an existing backup and the document stay as they are, and the
    /// document can be saved under another name. A file that was deleted is written again.
    /// </para>
    /// </remarks>
    /// <exception cref="DeviceDocumentException">
    /// The extension does not fit the document (<see cref="DeviceDocumentError.UnsupportedFormat"/>),
    /// the file cannot be written (<see cref="DeviceDocumentError.Unwritable"/>) or has changed on
    /// disk (<see cref="DeviceDocumentError.ChangedOnDisk"/>), or the text holds a
    /// character the file's encoding cannot represent (<see cref="DeviceDocumentError.UnencodableText"/>).
    /// </exception>
    Task<DeviceDocument> SaveAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes a new, unsaved document to a file that does not exist yet. A file that is there, also one that
    /// appears while this one is written, stays as it is, and so does its backup.
    /// </summary>
    /// <param name="document">A new document.</param>
    /// <param name="filePath">Where to; the extension has to fit the document.</param>
    /// <param name="cancellationToken">Cancels before the file gets its name.</param>
    /// <returns>The saved document; <see langword="null"/> when there is a file of that name.</returns>
    /// <exception cref="ArgumentException">The document has a file already.</exception>
    /// <exception cref="DeviceDocumentException">As for <see cref="SaveAsync"/>.</exception>
    Task<DeviceDocument?> SaveAsNewFileAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default);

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
    /// The text a save would write for <paramref name="document"/> as its model is now, without
    /// touching the file: for an opened EDS or DCF the text it was read from, updated through
    /// <c>UpdateString</c>; for a new document what <see cref="GetSourceText"/> gives. The
    /// modification date and time that <see cref="SaveAsync"/> records are not in it. When nothing
    /// was changed, the text of an opened file is <see cref="DeviceDocument.SourceText"/>.
    /// </summary>
    /// <returns>The text, or the reason why it cannot be produced or written; this method does not throw for either.</returns>
    PendingText GetPendingText(DeviceDocument document);

    /// <summary>
    /// The document as the last open or save left it, read again from
    /// <see cref="DeviceDocument.SourceText"/>, whatever was changed in <paramref name="document"/>
    /// since. Only for EDS and DCF.
    /// </summary>
    /// <returns><see langword="null"/> when there is no such text or it cannot be read.</returns>
    DeviceDocument? ReadSavedState(DeviceDocument document);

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

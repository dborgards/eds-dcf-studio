using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Templates;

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
}

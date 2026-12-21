namespace EdsDcfStudio.Core.Documents;

/// <summary>The text a save would write for a document as it is now, and why it cannot be written, if it cannot.</summary>
/// <param name="Text">The text; <see langword="null"/> when the library refused to produce it.</param>
/// <param name="Error">
/// <see langword="null"/> when a save would write <paramref name="Text"/>.
/// <see cref="DeviceDocumentError.Unwritable"/> when the library refused to produce the text,
/// <see cref="DeviceDocumentError.UnencodableText"/> when the file's encoding cannot represent it.
/// </param>
/// <param name="Reason">The library's or the encoder's message (English); <see langword="null"/> without an error.</param>
public sealed record PendingText(string? Text, DeviceDocumentError? Error = null, string? Reason = null);

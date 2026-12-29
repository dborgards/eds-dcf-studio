namespace EdsDcfStudio.Presentation.Services;

/// <summary>Asks the user before something is lost, or for what a command needs to know. Implemented by the application layer.</summary>
public interface IConfirmationService
{
    /// <summary>
    /// Asks whether a document that was never saved may be closed.
    /// </summary>
    /// <param name="fileName">The document's name, for the question.</param>
    /// <returns><see langword="true"/> to close it and lose it; <see langword="false"/> to keep it open.</returns>
    Task<bool> ConfirmCloseUnsavedAsync(string fileName);

    /// <summary>
    /// Says that a document was not saved because its file was changed outside the application, and
    /// asks whether to save it under another name.
    /// </summary>
    /// <param name="fileName">The file's name, for the message.</param>
    /// <returns><see langword="true"/> to choose another name; <see langword="false"/> to leave everything as it is.</returns>
    Task<bool> OfferSaveAsAfterConflictAsync(string fileName);

    /// <summary>
    /// Says what a document loses when it is saved in its counterpart format, and asks whether to do it.
    /// </summary>
    /// <param name="fileName">The document's name, for the question.</param>
    /// <param name="formatName">The format to save in, such as <c>XDD</c>.</param>
    /// <param name="differences">What the new file does not say the way the document does; never empty.</param>
    /// <returns><see langword="true"/> to save it; <see langword="false"/> to write nothing.</returns>
    Task<bool> ConfirmConversionAsync(string fileName, string formatName, IReadOnlyList<string> differences);

    /// <summary>
    /// Asks for the node-ID an export is made with, because the document has none.
    /// </summary>
    /// <param name="fileName">The document's name, for the question.</param>
    /// <returns>A node-ID from 1 to 127; <see langword="null"/> to export nothing.</returns>
    Task<byte?> AskNodeIdAsync(string fileName);
}

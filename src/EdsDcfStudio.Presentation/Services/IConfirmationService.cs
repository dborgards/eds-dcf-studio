namespace EdsDcfStudio.Presentation.Services;

/// <summary>Asks the user before something is lost. Implemented by the application layer.</summary>
public interface IConfirmationService
{
    /// <summary>
    /// Asks whether a document that was never saved may be closed.
    /// </summary>
    /// <param name="fileName">The document's name, for the question.</param>
    /// <returns><see langword="true"/> to close it and lose it; <see langword="false"/> to keep it open.</returns>
    Task<bool> ConfirmCloseUnsavedAsync(string fileName);
}

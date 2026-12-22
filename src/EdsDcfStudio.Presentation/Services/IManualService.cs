namespace EdsDcfStudio.Presentation.Services;

/// <summary>Shows the user manual in the program the user reads PDFs with.</summary>
public interface IManualService
{
    /// <summary>Opens the manual for a UI language.</summary>
    /// <param name="language">A two-letter language code.</param>
    /// <returns><see langword="false"/> when the system could not open it.</returns>
    Task<bool> OpenAsync(string language);
}

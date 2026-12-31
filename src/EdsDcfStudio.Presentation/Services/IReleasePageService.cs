namespace EdsDcfStudio.Presentation.Services;

/// <summary>
/// Shows the page of the latest release in the user's browser. The application itself asks nobody
/// whether there is a new version (ADR 0062).
/// </summary>
public interface IReleasePageService
{
    /// <summary>Opens the page.</summary>
    /// <returns><see langword="false"/> when the system could not open it.</returns>
    Task<bool> OpenAsync();
}

using EdsDcfStudio.Core.Settings;

namespace EdsDcfStudio.Presentation.Services;

/// <summary>Applies a colour theme to the running application. Implemented by the view layer.</summary>
public interface IThemeService
{
    /// <summary>
    /// Switches the theme immediately. <see cref="ThemePreference.System"/> keeps following the
    /// operating system, including changes made while the application runs.
    /// </summary>
    void Apply(ThemePreference preference);
}

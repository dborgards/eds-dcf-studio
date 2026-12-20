using Avalonia;
using Avalonia.Styling;
using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.App.Services;

/// <inheritdoc />
internal sealed class ThemeService(Application application) : IThemeService
{
    /// <inheritdoc />
    public void Apply(ThemePreference preference)
        => application.RequestedThemeVariant = preference switch
        {
            ThemePreference.Light => ThemeVariant.Light,
            ThemePreference.Dark => ThemeVariant.Dark,

            // Default hands the decision back to the platform, which also reports later changes.
            _ => ThemeVariant.Default,
        };
}

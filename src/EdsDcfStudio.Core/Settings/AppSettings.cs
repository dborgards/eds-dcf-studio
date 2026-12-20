namespace EdsDcfStudio.Core.Settings;

/// <summary>Which colour theme the application uses.</summary>
public enum ThemePreference
{
    /// <summary>Follow the operating system's light/dark setting. The default.</summary>
    System,

    /// <summary>Always light.</summary>
    Light,

    /// <summary>Always dark.</summary>
    Dark,
}

/// <summary>User preferences that survive a restart.</summary>
public sealed record AppSettings
{
    /// <summary>
    /// IETF tag of the UI language (e.g. <c>de</c>, <c>zh-Hans</c>), or <see langword="null"/> to
    /// follow the operating system's UI language. The default is <see langword="null"/>.
    /// </summary>
    public string? Language { get; init; }

    /// <summary>The colour theme. The default follows the operating system.</summary>
    public ThemePreference Theme { get; init; } = ThemePreference.System;
}

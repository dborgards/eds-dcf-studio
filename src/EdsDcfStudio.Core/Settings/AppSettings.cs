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

    /// <summary>
    /// Whether the device profile a file declares is checked, where there are rules for it, and its
    /// findings are listed. The default is on; settings written before this option existed load with it on.
    /// </summary>
    /// <remarks>
    /// Has a setter rather than <see langword="init"/>: the source-generated JSON reader skips the
    /// initializer of an init-only property, so a value missing from an old file would read as
    /// <see langword="false"/>.
    /// </remarks>
    public bool CheckDeviceProfile { get; set; } = true;

    /// <summary>
    /// Whether what the EdsDcfNet reader tolerated in a file's text is listed as findings. The
    /// default is on; settings written before this option existed load with it on.
    /// </summary>
    /// <remarks>See <see cref="CheckDeviceProfile"/> for why this has a setter.</remarks>
    public bool ShowReaderDiagnostics { get; set; } = true;

    /// <summary>
    /// Whether a DCF is checked against the EDS it is based on, where that is found. The default is
    /// on; settings written before this option existed load with it on.
    /// </summary>
    /// <remarks>See <see cref="CheckDeviceProfile"/> for why this has a setter.</remarks>
    public bool CheckDataSheet { get; set; } = true;

    /// <summary>
    /// The size of the whole interface in percent (see <see cref="ZoomLevels"/>). The default is
    /// 100; a stored value outside the levels is brought to the nearest one when it is applied.
    /// </summary>
    /// <remarks>See <see cref="CheckDeviceProfile"/> for why this has a setter.</remarks>
    public int ZoomPercent { get; set; } = ZoomLevels.Default;

    /// <summary>Whether the problems panel shows only its header, to leave the room to the document.</summary>
    public bool ProblemsCollapsed { get; init; }

    /// <summary>Full paths of the files opened or saved last, most recent first.</summary>
    public IReadOnlyList<string> RecentFiles { get; init; } = [];

    /// <summary>
    /// The documents that were open when the application last closed, or <see langword="null"/>
    /// when none were or the settings were written by a version that did not keep a session.
    /// </summary>
    public SessionState? Session { get; init; }

    // A record compares a list by reference; two settings with the same recent files are equal.
    public bool Equals(AppSettings? other)
        => other is not null
            && Language == other.Language
            && Theme == other.Theme
            && CheckDeviceProfile == other.CheckDeviceProfile
            && ShowReaderDiagnostics == other.ShowReaderDiagnostics
            && CheckDataSheet == other.CheckDataSheet
            && ProblemsCollapsed == other.ProblemsCollapsed
            && ZoomPercent == other.ZoomPercent
            && RecentFiles.SequenceEqual(other.RecentFiles, StringComparer.Ordinal)
            && Equals(Session, other.Session);

    public override int GetHashCode() => HashCode.Combine(Language, Theme, RecentFiles.Count, CheckDeviceProfile, ShowReaderDiagnostics, HashCode.Combine(ProblemsCollapsed, ZoomPercent, CheckDataSheet));
}

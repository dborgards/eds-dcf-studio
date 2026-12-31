namespace EdsDcfStudio.Core.Diagnostics;

/// <summary>Where the project lives. The application opens these in the user's browser on request.</summary>
public static class ProjectLinks
{
    public static Uri Repository { get; } = new("https://github.com/dborgards/eds-dcf-studio");

    public static Uri Issues { get; } = new("https://github.com/dborgards/eds-dcf-studio/issues/new/choose");

    /// <summary>The page of the latest stable release; GitHub leads on to it.</summary>
    public static Uri LatestRelease { get; } = new("https://github.com/dborgards/eds-dcf-studio/releases/latest");

    public static Uri Sponsor { get; } = new("https://github.com/sponsors/dborgards");
}

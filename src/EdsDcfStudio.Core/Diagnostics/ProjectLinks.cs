namespace EdsDcfStudio.Core.Diagnostics;

/// <summary>Where the project lives. The application opens these in the user's browser on request.</summary>
public static class ProjectLinks
{
    public static Uri Repository { get; } = new("https://github.com/dborgards/eds-dcf-studio");

    public static Uri Issues { get; } = new("https://github.com/dborgards/eds-dcf-studio/issues/new/choose");

    public static Uri Sponsor { get; } = new("https://github.com/sponsors/dborgards");
}

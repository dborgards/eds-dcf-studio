namespace EdsDcfStudio.Core.Validation;

/// <summary>
/// What the raw-text validation reports beyond its base rules (CiA 306 structure, lists, PDO
/// mapping, mandatory entries).
/// </summary>
/// <param name="CheckProfile">
/// Also check the device profile the file declares (<see cref="DeviceProfiles.Checked"/> lists
/// the profiles EdsDcfNet has rule sets for; for other profiles nothing is checked).
/// </param>
/// <param name="IncludeReaderDiagnostics">
/// Also load the file with the EdsDcfNet reader and report what it tolerated: values it replaced
/// by a default, keys it ignored, and the like.
/// </param>
public sealed record SourceValidationOptions(bool CheckProfile = false, bool IncludeReaderDiagnostics = false)
{
    /// <summary>
    /// The project configuration that judges the document, as <see cref="DocumentChecker"/>
    /// resolved it for this one validation; <see langword="null"/> for none. It changes the
    /// severity of the rules of the raw-text pass (EDS and DCF) and nothing else.
    /// </summary>
    public ProjectRules? Rules { get; init; }

    /// <summary>Base rules only; what the validation reported before the options existed.</summary>
    public static SourceValidationOptions BaseRules { get; } = new();

    /// <summary>Both additions on; the application's default.</summary>
    public static SourceValidationOptions All { get; } = new(true, true);
}

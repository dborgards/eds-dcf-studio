namespace EdsDcfStudio.Core.Validation;

/// <summary>
/// What the raw-text validation reports beyond its base rules (CiA 306 structure, lists, PDO
/// mapping, mandatory entries).
/// </summary>
/// <param name="CheckProfile">
/// Also check the device profile the file declares (CiA 401 and CiA 408 have rule sets in
/// EdsDcfNet; for other profiles nothing is checked).
/// </param>
/// <param name="IncludeReaderDiagnostics">
/// Also load the file with the EdsDcfNet reader and report what it tolerated: values it replaced
/// by a default, keys it ignored, and the like.
/// </param>
public sealed record SourceValidationOptions(bool CheckProfile = false, bool IncludeReaderDiagnostics = false)
{
    /// <summary>Base rules only; what the validation reported before the options existed.</summary>
    public static SourceValidationOptions BaseRules { get; } = new();

    /// <summary>Both additions on; the application's default.</summary>
    public static SourceValidationOptions All { get; } = new(true, true);
}

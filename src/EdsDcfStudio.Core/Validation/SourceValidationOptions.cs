using EdsDcfStudio.Core.Documents;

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
/// <param name="CheckDataSheet">
/// Also check a DCF against the EDS, or an XDC against the XDD, it is based on. <see cref="DocumentChecker"/>
/// finds that file and passes it on as <see cref="DataSheet"/>.
/// </param>
public sealed record SourceValidationOptions(bool CheckProfile = false, bool IncludeReaderDiagnostics = false, bool CheckDataSheet = false)
{
    /// <summary>
    /// The project configuration that judges the document, as <see cref="DocumentChecker"/>
    /// resolved it for this one validation; <see langword="null"/> for none. It changes the
    /// severity of the rules of the raw-text pass, those applied to an XDD or XDC included, and nothing else.
    /// </summary>
    public ProjectRules? Rules { get; init; }

    /// <summary>
    /// The EDS or XDD the document is checked against (rules <c>REF001</c> to <c>REF009</c>), as
    /// <see cref="DocumentChecker"/> resolved it for this one validation; <see langword="null"/> for none.
    /// </summary>
    public DeviceDocument? DataSheet { get; init; }

    /// <summary>Base rules only; what the validation reported before the options existed.</summary>
    public static SourceValidationOptions BaseRules { get; } = new();

    /// <summary>All additions on; the application's default.</summary>
    public static SourceValidationOptions All { get; } = new(true, true, true);
}

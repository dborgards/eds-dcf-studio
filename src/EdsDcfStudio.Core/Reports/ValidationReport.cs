using System.Globalization;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Reports;

/// <summary>How serious a finding of a report is.</summary>
public enum ReportSeverity
{
    /// <summary>The file violates the standard.</summary>
    Error,

    /// <summary>The file is questionable, but still usable.</summary>
    Warning,
}

/// <summary>
/// One finding of a <see cref="ValidationReport"/>, reduced to plain text: nothing here depends on
/// the language of the user interface or on a UI type.
/// </summary>
/// <param name="Severity">How serious the finding is.</param>
/// <param name="Code">The stable rule code (<c>OBJ005</c>, <c>PRF010</c>); empty when the finding has none.</param>
/// <param name="Message">The validator's message; English, as the library writes it.</param>
/// <param name="Location">Where the finding is: an object's address (<c>0x1018:01</c>) or a section and key (<c>[FileInfo] FileName</c>); may be empty.</param>
/// <param name="Line">The 1-based line in the file's text, when there is one.</param>
/// <param name="Origin">Which pass of the validation found it.</param>
/// <param name="RuleTitle">The rule's title from EdsDcfNet's catalogue; <see langword="null"/> when the code is empty or unknown.</param>
/// <param name="SpecReference">The clause of the standard the rule comes from; <see langword="null"/> when the rule has none.</param>
public sealed record ReportFinding(
    ReportSeverity Severity,
    string Code,
    string Message,
    string Location,
    int? Line,
    FindingOrigin Origin,
    string? RuleTitle,
    string? SpecReference)
{
    /// <summary><see langword="true"/> when the finding has a rule code.</summary>
    public bool HasCode => Code.Length > 0;

    /// <summary>Original field path when the display location is just an object address.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? ModelPath { get; init; }

    /// <summary>
    /// Creates a finding and looks the rule's title and reference up in <see cref="RuleCatalog"/>.
    /// Missing text becomes an empty string.
    /// </summary>
    /// <param name="severity">How serious the finding is.</param>
    /// <param name="code">The rule code; may be <see langword="null"/>.</param>
    /// <param name="message">The message.</param>
    /// <param name="location">Where the finding is.</param>
    /// <param name="line">The 1-based line, if known.</param>
    /// <param name="origin">Which pass of the validation found it.</param>
    /// <param name="modelPath">The original field path for an addressed model finding.</param>
    public static ReportFinding Create(ReportSeverity severity, string? code, string? message, string? location, int? line, FindingOrigin origin, string? modelPath = null)
    {
        string trimmed = code?.Trim() ?? string.Empty;
        var rule = RuleCatalog.Find(trimmed);
        return new ReportFinding(
            severity,
            trimmed,
            message ?? string.Empty,
            location ?? string.Empty,
            line,
            origin,
            string.IsNullOrWhiteSpace(rule?.Title) ? null : rule.Title,
            string.IsNullOrWhiteSpace(rule?.SpecReference) ? null : rule.SpecReference)
        { ModelPath = modelPath };
    }
}

/// <summary>
/// Everything a report says about one document: what was checked, by which tool and when, and
/// the findings. A plain model without a culture — the four writers turn it into HTML, Markdown,
/// SARIF or JSON, and all of them are English (docs/reports.md).
/// </summary>
/// <param name="FileName">The file name without directory.</param>
/// <param name="FilePath">The full path, when the document has a file; <see langword="null"/> for a new document.</param>
/// <param name="Format">The format of the document.</param>
/// <param name="DeviceProfile">The device profile the document declares (401 for CiA 401); <see langword="null"/> when it declares none.</param>
/// <param name="ProfileHasRules"><see langword="true"/> when EdsDcfNet has a rule set for <paramref name="DeviceProfile"/>.</param>
/// <param name="TextValidationRan"><see langword="true"/> when the raw-text validator ran (EDS and DCF only).</param>
/// <param name="ProfileCheckRan"><see langword="true"/> when the device profile was checked.</param>
/// <param name="ReaderDiagnosticsRan"><see langword="true"/> when the reader's diagnostics were included.</param>
/// <param name="ToolName">The name of the tool that made the report.</param>
/// <param name="ToolVersion">The tool's version.</param>
/// <param name="GeneratedAt">When the report was made; passed in, so that a report is reproducible.</param>
/// <param name="Findings">All findings of the document, not only those a filter lets through.</param>
/// <param name="Rules">The project configuration (<c>edsdcf-check.json</c>) that applied, or was found and could not be used; <see langword="null"/> or <see cref="ProjectRules.None"/> for none.</param>
/// <param name="DataSheetPath">The full path of the EDS or XDD the configuration was checked against; <see langword="null"/> when it was not.</param>
public sealed record ValidationReport(
    string FileName,
    string? FilePath,
    DeviceDescriptionFormat Format,
    ushort? DeviceProfile,
    bool ProfileHasRules,
    bool TextValidationRan,
    bool ProfileCheckRan,
    bool ReaderDiagnosticsRan,
    string ToolName,
    string ToolVersion,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<ReportFinding> Findings,
    ProjectRules? Rules = null,
    string? DataSheetPath = null)
{
    /// <summary>
    /// <see langword="true"/> when the CAN-IDs of the COB-IDs were checked: with the text validation of an EDS or
    /// DCF, and on its own for an XDD or XDC the rules can read.
    /// </summary>
    public bool CanIdCheckRan { get; init; } = TextValidationRan;

    /// <summary>
    /// <see langword="true"/> when the report describes a document with changes that are not in its file, or one
    /// without a file.
    /// </summary>
    public bool IsUnsaved { get; init; }

    /// <summary>What the report says about that; <see langword="null"/> when it describes the file.</summary>
    public string? DraftText => !IsUnsaved ? null
        : FilePath is null ? "Draft — the document was never saved"
        : "Draft — the document has unsaved changes; the file says something else";

    /// <summary>The name the tools use for themselves in reports.</summary>
    public const string DefaultToolName = "EdsDcf Studio";

    /// <summary>
    /// Describes <paramref name="document"/> and its findings: the profile it declares, and which
    /// checks <paramref name="options"/> let run. The one place that decides this, for the document
    /// tab and the folder summary alike.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="options">The validation options in force; <see langword="null"/> means the base rules only.</param>
    /// <param name="findings">All findings of the document.</param>
    /// <param name="toolVersion">The version of the application, for the report's tool entry.</param>
    /// <param name="generatedAt">The time to stamp the report with.</param>
    /// <param name="rules">The project configuration for the document's file; <see langword="null"/> means none.</param>
    /// <param name="dataSheet">The EDS a DCF was checked against, or why it was not.</param>
    /// <param name="isProfileReadable">Whether the profile rules could read the document (<see cref="DocumentAnalysis.IsProfileReadable"/>).</param>
    /// <param name="isRuleReadable">Whether the rules about CAN-IDs could read the document (<see cref="DocumentAnalysis.IsRuleReadable"/>).</param>
    public static ValidationReport Create(
        DeviceDocument document,
        SourceValidationOptions? options,
        IReadOnlyList<ReportFinding> findings,
        string toolVersion,
        DateTimeOffset generatedAt,
        ProjectRules? rules = null,
        DataSheetReference? dataSheet = null,
        bool isProfileReadable = true,
        bool isRuleReadable = true)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(toolVersion);

        options ??= SourceValidationOptions.BaseRules;
        ushort? profile = DeviceProfiles.GetDeviceProfile(document);
        bool text = document.Format.IsIni();
        return new ValidationReport(
            document.FileName,
            document.FilePath is { } path ? Path.GetFullPath(path) : null,
            document.Format,
            profile,
            profile is { } number && DeviceProfiles.IsChecked(number),
            text,
            options.CheckProfile && isProfileReadable,
            text && options.IncludeReaderDiagnostics,
            DefaultToolName,
            toolVersion,
            generatedAt,
            findings,
            rules is { Found: true } ? rules : null,
            dataSheet?.CheckedPath)
        {
            CanIdCheckRan = text || isRuleReadable,
        };
    }

    /// <summary>The project configuration of the document; <see cref="ProjectRules.None"/> when there was none.</summary>
    public ProjectRules ProjectRules => Rules ?? ProjectRules.None;

    /// <summary>
    /// What the report says about the project configuration: none found, applied (with the path
    /// and the number of rules it changes for the file), or found and ignored because it is invalid.
    /// </summary>
    public string ProjectConfigurationText => ProjectRulesText.Describe(ProjectRules);

    /// <summary>The number of findings of severity error.</summary>
    public int ErrorCount => Findings.Count(f => f.Severity == ReportSeverity.Error);

    /// <summary>The number of findings of severity warning.</summary>
    public int WarningCount => Findings.Count(f => f.Severity == ReportSeverity.Warning);

    /// <summary>The format as the standards write it (<c>EDS</c>, <c>DCF</c>, <c>XDD</c>, <c>XDC</c>).</summary>
    public string FormatName => Format.ToString().ToUpperInvariant();

    /// <summary><c>CiA 401</c>, or <see langword="null"/> when the document declares no profile.</summary>
    public string? ProfileName => DeviceProfile is { } profile ? string.Create(CultureInfo.InvariantCulture, $"CiA {profile}") : null;

    /// <summary>The time of <see cref="GeneratedAt"/> in UTC as ISO 8601, e.g. <c>2026-12-21T09:30:00Z</c>.</summary>
    public string GeneratedAtText => GeneratedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>
    /// The checks that ran, in words: <c>model validation</c>, <c>text validation</c> or, for XDD and XDC, <c>CAN-IDs</c>,
    /// <c>device profile</c>, <c>reader diagnostics</c>, <c>EDS (device.eds)</c>.
    /// </summary>
    public IReadOnlyList<string> ChecksRun
        => ["model validation", .. TextValidationRan ? new[] { "text validation" } : CanIdCheckRan ? new[] { "CAN-IDs" } : [], .. ProfileCheckRan ? new[] { "device profile" } : [], .. ReaderDiagnosticsRan ? new[] { "reader diagnostics" } : [], .. DataSheetPath is { } eds ? new[] { $"{(Format.IsIni() ? "EDS" : "XDD")} ({Path.GetFileName(eds)})" } : []];

    /// <summary>
    /// What the report says about the profile: not declared, declared and checked, or declared
    /// but with no rule set in EdsDcfNet, or declared and not checked because the option was off.
    /// </summary>
    public string ProfileStatus
        => ProfileName is not { } name
            ? "no device profile declared"
            : !ProfileCheckRan
                ? $"{name} (not checked)"
                : ProfileHasRules ? $"{name} (checked)" : $"{name} (no rule set in EdsDcfNet)";
}

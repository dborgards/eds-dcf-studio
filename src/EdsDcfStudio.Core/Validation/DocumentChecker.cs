using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Core.Validation;

/// <summary>
/// What is known about the text of one document: its lines, the map from lines to objects and the
/// findings of the raw-text validator. Computed once per validation and shared by everything that
/// needs the text: the problems panel, the source pane and the folder summary.
/// </summary>
public sealed class DocumentAnalysis
{
    private DocumentAnalysis(string? text, string[] lines, SourceMap map, IReadOnlyList<IniValidationIssue> findings, ushort? profile)
    {
        Text = text;
        Lines = lines;
        Map = map;
        Findings = findings;
        Profile = profile;
    }

    /// <summary>A document without text.</summary>
    public static DocumentAnalysis Empty { get; } = new(null, [], SourceMap.Empty, [], null) { IsProfileReadable = false, IsRuleReadable = false };

    /// <summary>The file's text; <see langword="null"/> for a new document the library could not render.</summary>
    public string? Text { get; }

    /// <summary>The text split into lines, without line endings.</summary>
    public IReadOnlyList<string> Lines { get; }

    /// <summary>Lines and objects.</summary>
    public SourceMap Map { get; }

    /// <summary>
    /// The findings of the raw-text validator: those of the base rules that have a line, and the
    /// profile findings and reader diagnostics the options asked for, with or without a line
    /// (see <see cref="IDeviceDocumentService.ValidateSource"/>). None for XDD and XDC.
    /// </summary>
    public IReadOnlyList<IniValidationIssue> Findings { get; }

    /// <summary>
    /// What the rules about CAN-IDs and profiles, and for an XDC those of its XDD, find in an XDD or XDC (<see cref="ProfileCheck"/>). They name no line of the
    /// text the rules read; <see cref="DocumentFindings.Merge"/> gives each the line of its path.
    /// None for EDS and DCF.
    /// </summary>
    public IReadOnlyList<DocumentFinding> XmlFindings { get; private init; } = [];

    /// <summary>
    /// <see langword="false"/> when the options asked for the profile check and an XDD or XDC has
    /// something the profile rules cannot read, or the document has no text, so that they did not run.
    /// </summary>
    public bool IsProfileReadable { get; private init; } = true;

    /// <summary>
    /// <see langword="false"/> when an XDD or XDC has something the rules for EDS and DCF text cannot read, or the
    /// document has no text, so that neither its CAN-IDs were checked nor an XDC against its data sheet.
    /// </summary>
    public bool IsRuleReadable { get; private init; } = true;

    /// <summary>
    /// The device profile the document declares (CiA 401 → 401); <see langword="null"/> when it
    /// declares none or the document has no text.
    /// </summary>
    public ushort? Profile { get; }

    /// <summary>Reads the text of <paramref name="document"/>, maps it and validates it.</summary>
    /// <param name="document">The document.</param>
    /// <param name="documents">The service that reads and validates the text.</param>
    /// <param name="options">What the validation reports beyond the base rules; <see langword="null"/> means the base rules only.</param>
    public static DocumentAnalysis Of(DeviceDocument document, IDeviceDocumentService documents, SourceValidationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(documents);

        return OfText(document, documents, documents.GetSourceText(document), options);
    }

    /// <summary>Maps and validates <paramref name="text"/> as the text of <paramref name="document"/>.</summary>
    /// <param name="document">The document the text belongs to.</param>
    /// <param name="documents">The service that validates the text.</param>
    /// <param name="text">The text, for instance what a save would write; <see langword="null"/> for none.</param>
    /// <param name="options">What the validation reports beyond the base rules; <see langword="null"/> means the base rules only.</param>
    public static DocumentAnalysis OfText(DeviceDocument document, IDeviceDocumentService documents, string? text, SourceValidationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(documents);

        if (text is null)
        {
            return Empty;
        }

        string[] lines = SourceMap.SplitLines(text);
        bool ini = document.Format.IsIni();

        IReadOnlyList<DocumentFinding>? xml = ini ? [] : ProfileCheck.FindInXml(document, options ?? SourceValidationOptions.BaseRules);
        return new DocumentAnalysis(
            text,
            lines,
            ini ? SourceMap.Parse(lines) : SourceMap.ParseXml(text, lines.Length),
            ini ? documents.ValidateSource(document, text, options) : [],
            DeviceProfiles.GetDeviceProfile(document))
        {
            XmlFindings = xml ?? [],
            IsProfileReadable = xml is not null || options is not { CheckProfile: true },
            IsRuleReadable = xml is not null,
        };
    }
}

/// <summary>The outcome of checking one document: its text analysis and the merged findings.</summary>
/// <param name="Analysis">The text, its map and the raw findings.</param>
/// <param name="Findings">Model and text findings as one list, in display order.</param>
/// <param name="Rules">The project configuration this check was made with, or that was found and could not be used.</param>
/// <param name="Options">The options the text was validated with, including the project configuration; hand them to anything that validates the same text again.</param>
/// <param name="DataSheet">The EDS a DCF was checked against, or why it was not.</param>
public sealed record DocumentCheck(
    DocumentAnalysis Analysis, IReadOnlyList<DocumentFinding> Findings, ProjectRules Rules, SourceValidationOptions Options, DataSheetReference DataSheet)
{
    /// <summary>The findings as report entries.</summary>
    public IReadOnlyList<ReportFinding> ToReportFindings() => [.. Findings.Select(f => f.ToReportFinding())];
}

/// <summary>
/// The one path from an opened document to its list of findings: model validation, text analysis
/// and text validation, merged by <see cref="DocumentFindings.Merge"/>. The document tab and the
/// folder summary both call it, so a file shows the same findings in either place.
/// </summary>
public static class DocumentChecker
{
    /// <summary>Validates <paramref name="document"/> without a project configuration and merges the findings of both validators.</summary>
    /// <param name="document">The document.</param>
    /// <param name="documents">The service that validates.</param>
    /// <param name="options">What the validation reports beyond the base rules; <see langword="null"/> means the base rules only.</param>
    public static DocumentCheck Check(DeviceDocument document, IDeviceDocumentService documents, SourceValidationOptions? options = null)
        => Check(document, documents, options, ProjectRules.None);

    /// <summary>
    /// Validates <paramref name="document"/> under the project configuration <paramref name="resolver"/>
    /// finds for its file, and merges the findings of both validators.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="documents">The service that validates.</param>
    /// <param name="options">What the validation reports beyond the base rules; <see langword="null"/> means the base rules only.</param>
    /// <param name="resolver">Finds the configuration; looked up anew on every call unless the resolver caches.</param>
    public static DocumentCheck Check(DeviceDocument document, IDeviceDocumentService documents, SourceValidationOptions? options, ProjectRulesResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(resolver);

        return Check(document, documents, options, resolver.Resolve(document.FilePath));
    }

    /// <summary>
    /// Validates <paramref name="document"/> under an already resolved project configuration and
    /// merges the findings of both validators. A configuration that excludes the file does not
    /// stop the check: the caller decides what an excluded file means.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="documents">The service that validates.</param>
    /// <param name="options">What the validation reports beyond the base rules; <see langword="null"/> means the base rules only.</param>
    /// <param name="rules">The project configuration for the document's file.</param>
    /// <param name="dataSheets">Finds the EDS a DCF is based on; <see langword="null"/> looks it up and reads it anew.</param>
    public static DocumentCheck Check(
        DeviceDocument document, IDeviceDocumentService documents, SourceValidationOptions? options, ProjectRules rules, DataSheetResolver? dataSheets = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(documents);

        DataSheetReference dataSheet = (dataSheets ?? new DataSheetResolver()).Resolve(document, options is { CheckDataSheet: true });
        return CheckText(document, documents, documents.GetSourceText(document), options, rules, dataSheet: dataSheet);
    }

    /// <summary>
    /// <see cref="Check(DeviceDocument, IDeviceDocumentService, SourceValidationOptions?, ProjectRules)"/>
    /// with the text given: the model is validated as it is, the text validation, the map and the
    /// line numbers follow <paramref name="text"/>, for instance what a save would write.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="documents">The service that validates.</param>
    /// <param name="text">The text of the document; <see langword="null"/> for none.</param>
    /// <param name="options">What the validation reports beyond the base rules; <see langword="null"/> means the base rules only.</param>
    /// <param name="rules">The project configuration for the document's file.</param>
    /// <param name="textIsCurrent">
    /// <see langword="false"/> when <paramref name="text"/> is older than the model, because the
    /// text of the model as it is cannot be produced: every finding of the model is kept then.
    /// </param>
    /// <param name="dataSheet">
    /// The EDS a DCF is based on, from <see cref="DataSheetResolver"/>; the document is checked against
    /// it when it was found. <see langword="null"/> for none.
    /// </param>
    public static DocumentCheck CheckText(
        DeviceDocument document, IDeviceDocumentService documents, string? text, SourceValidationOptions? options, ProjectRules rules, bool textIsCurrent = true,
        DataSheetReference? dataSheet = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(rules);

        SourceValidationOptions effective = (options ?? SourceValidationOptions.BaseRules) with { Rules = rules, DataSheet = dataSheet?.DataSheet };
        IReadOnlyList<ValidationIssue> issues = documents.Validate(document);
        DocumentAnalysis analysis = DocumentAnalysis.OfText(document, documents, text, effective);
        if (dataSheet?.DataSheet is not null && !analysis.IsRuleReadable)
        {
            dataSheet = dataSheet with { Status = DataSheetStatus.NotCheckable, DataSheet = null };
        }

        return new DocumentCheck(
            analysis,
            DocumentFindings.Merge(issues, analysis.Findings, analysis.Map, textIsCurrent, analysis.XmlFindings),
            rules,
            effective,
            dataSheet ?? DataSheetReference.NotApplicable);
    }

    /// <summary>Checks <paramref name="document"/> and describes the result as a report.</summary>
    /// <param name="document">The document.</param>
    /// <param name="documents">The service that validates.</param>
    /// <param name="options">The validation options; <see langword="null"/> means the base rules only.</param>
    /// <param name="toolVersion">The version of the application, for the report's tool entry.</param>
    /// <param name="generatedAt">The time to stamp the report with.</param>
    /// <param name="rules">The project configuration for the document's file; <see langword="null"/> means none.</param>
    /// <param name="dataSheets">Finds the EDS a DCF is based on; <see langword="null"/> looks it up and reads it anew.</param>
    public static ValidationReport CreateReport(
        DeviceDocument document,
        IDeviceDocumentService documents,
        SourceValidationOptions? options,
        string toolVersion,
        DateTimeOffset generatedAt,
        ProjectRules? rules = null,
        DataSheetResolver? dataSheets = null)
    {
        DocumentCheck check = Check(document, documents, options, rules ?? ProjectRules.None, dataSheets);
        return ValidationReport.Create(document, options, check.ToReportFindings(), toolVersion, generatedAt, check.Rules, check.DataSheet, check.Analysis.IsProfileReadable, check.Analysis.IsRuleReadable);
    }
}

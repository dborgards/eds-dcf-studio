using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// What is known about the text of one document: its lines, the map from lines to objects and the
/// findings of the raw-text validator. Computed once when a document is validated and shared by
/// the problems panel and the source pane, so that neither asks the validator again.
/// </summary>
public sealed class SourceAnalysis
{
    private SourceAnalysis(string? text, string[] lines, bool isLinked, SourceMap map, IReadOnlyList<IniValidationIssue> findings, ushort? profile)
    {
        Text = text;
        Lines = lines;
        IsLinked = isLinked;
        Map = map;
        Findings = findings;
        Profile = profile;
    }

    /// <summary>A document without text.</summary>
    public static SourceAnalysis Empty { get; } = new(null, [], false, SourceMap.Empty, [], null);

    /// <summary>The file's text; <see langword="null"/> for a new document the library could not render.</summary>
    public string? Text { get; }

    /// <summary>The text split into lines, without line endings.</summary>
    public IReadOnlyList<string> Lines { get; }

    /// <summary><see langword="true"/> for EDS and DCF text, which is mapped to objects; XML text is not.</summary>
    public bool IsLinked { get; }

    /// <summary>Lines and objects; <see cref="SourceMap.Empty"/> when the text is not linked.</summary>
    public SourceMap Map { get; }

    /// <summary>
    /// The findings of the raw-text validator: those of the base rules that have a line, and the
    /// profile findings and reader diagnostics the options asked for, with or without a line
    /// (see <see cref="IDeviceDocumentService.ValidateSource"/>). None for XDD and XDC.
    /// </summary>
    public IReadOnlyList<IniValidationIssue> Findings { get; }

    /// <summary>
    /// The device profile the document declares (CiA 401 → 401); <see langword="null"/> when it
    /// declares none. Independent of the options: the panel shows it only when profiles are checked.
    /// </summary>
    public ushort? Profile { get; }

    /// <summary>Reads the text of <paramref name="document"/>, maps it and validates it.</summary>
    /// <param name="document">The document.</param>
    /// <param name="documents">The service that reads and validates the text.</param>
    /// <param name="options">What the validation reports beyond the base rules; <see langword="null"/> means the base rules only.</param>
    public static SourceAnalysis Of(DeviceDocument document, IDeviceDocumentService documents, SourceValidationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(documents);

        string? text = documents.GetSourceText(document);
        if (text is null)
        {
            return Empty;
        }

        string[] lines = SourceMap.SplitLines(text);
        bool linked = document.Format.IsIni();

        // The profile rules run on EDS and DCF text only. An XDD or XDC, or a document without
        // text, was not checked against its profile, so it names none.
        ushort? profile = linked ? DeviceProfiles.GetDeviceProfile(document) : null;
        return new SourceAnalysis(
            text,
            lines,
            linked,
            linked ? SourceMap.Parse(lines) : SourceMap.Empty,
            linked ? documents.ValidateSource(document, text, options) : [],
            profile);
    }
}

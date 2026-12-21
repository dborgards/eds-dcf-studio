using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// What is known about the text of one document: its lines, the map from lines to objects and the
/// findings of the raw-text validator. Computed once when a document is validated and shared by
/// the problems panel and the source pane, so that neither asks the validator again.
/// </summary>
public sealed class SourceAnalysis
{
    private SourceAnalysis(string? text, string[] lines, bool isLinked, SourceMap map, IReadOnlyList<IniValidationIssue> findings)
    {
        Text = text;
        Lines = lines;
        IsLinked = isLinked;
        Map = map;
        Findings = findings;
    }

    /// <summary>A document without text.</summary>
    public static SourceAnalysis Empty { get; } = new(null, [], false, SourceMap.Empty, []);

    /// <summary>The file's text; <see langword="null"/> for a new document the library could not render.</summary>
    public string? Text { get; }

    /// <summary>The text split into lines, without line endings.</summary>
    public IReadOnlyList<string> Lines { get; }

    /// <summary><see langword="true"/> for EDS and DCF text, which is mapped to objects; XML text is not.</summary>
    public bool IsLinked { get; }

    /// <summary>Lines and objects; <see cref="SourceMap.Empty"/> when the text is not linked.</summary>
    public SourceMap Map { get; }

    /// <summary>The findings of the raw-text validator that have a line; none for XDD and XDC.</summary>
    public IReadOnlyList<IniValidationIssue> Findings { get; }

    /// <summary>Reads the text of <paramref name="document"/>, maps it and validates it.</summary>
    public static SourceAnalysis Of(DeviceDocument document, IDeviceDocumentService documents)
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
        return new SourceAnalysis(
            text,
            lines,
            linked,
            linked ? SourceMap.Parse(lines) : SourceMap.Empty,
            linked ? documents.ValidateSource(document, text) : []);
    }
}

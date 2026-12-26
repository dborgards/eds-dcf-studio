using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// One line of the source pane: its number, its text, whether it is part of the selected
/// object's section and whether the validator has something to say about it.
/// </summary>
/// <remarks>
/// The pane has one of these for every line of the file, so the type stays small: no commands, no
/// derived text beyond what the row shows.
/// </remarks>
public sealed partial class SourceLineViewModel : ObservableObject
{
    /// <summary>Creates a line without a finding.</summary>
    /// <param name="number">The 1-based line number.</param>
    /// <param name="numberText">The number padded to the width of the last line number, for the gutter.</param>
    /// <param name="text">The line, without its line ending.</param>
    public SourceLineViewModel(int number, string numberText, string text)
    {
        Number = number;
        NumberText = numberText;
        Text = text;
    }

    /// <summary>The 1-based line number.</summary>
    public int Number { get; }

    /// <summary>The number as the gutter shows it: right-aligned by padding, for a monospaced face.</summary>
    public string NumberText { get; }

    /// <summary>The line, without its line ending.</summary>
    public string Text { get; }

    /// <summary><see langword="true"/> while the line belongs to the selected object's section.</summary>
    [ObservableProperty]
    public partial bool IsHighlighted { get; set; }

    /// <summary><see langword="true"/> when the line has a finding of severity error.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMarker))]
    public partial bool IsError { get; private set; }

    /// <summary><see langword="true"/> when the line has findings, and none of them is an error.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMarker))]
    public partial bool IsWarning { get; private set; }

    /// <summary>The code and message of each finding at this line; <see langword="null"/> without one.</summary>
    [ObservableProperty]
    public partial string? MarkerToolTip { get; private set; }

    /// <summary><see langword="true"/> when the line has a finding.</summary>
    public bool HasMarker => IsError || IsWarning;

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join(Number.ToString(CultureInfo.InvariantCulture), Text, MarkerToolTip);

    internal void SetFindings(IReadOnlyList<IniValidationIssue> findings)
    {
        IsError = findings.Any(f => f.Severity == IniValidationSeverity.Error);
        IsWarning = findings.Count > 0 && !IsError;
        MarkerToolTip = findings.Count == 0
            ? null
            : string.Join(Environment.NewLine, findings.Select(f => $"{f.Code}: {f.Message}"));
    }
}

/// <summary>
/// The text of a document's file beside its structured view: one <see cref="SourceLineViewModel"/>
/// for each line, the section of the selected object marked, and the findings of the raw-text
/// validator in the gutter. Read-only.
/// </summary>
/// <remarks>
/// EDS and DCF text is mapped to objects with a <see cref="SourceMap"/>; the text of an XDD or XDC
/// is shown as it is, without a map, and a line there selects nothing.
/// </remarks>
public sealed partial class SourceViewModel : ObservableObject
{
    private readonly IDeviceDocumentService _documents;
    private readonly ILocalizer _localizer;
    private DeviceDocument _document;
    private SourceMap _map = SourceMap.Empty;
    private string? _text;
    private SourceLineViewModel[] _lines = [];
    private (int First, int Last) _highlighted;
    private Func<ILocalizer, string> _summary = _ => string.Empty;

    /// <summary>Builds the lines of <paramref name="document"/>'s text and marks what the validator finds in it.</summary>
    public SourceViewModel(DeviceDocument document, IDeviceDocumentService documents, ILocalizer localizer)
        : this(document, documents, localizer, SourceAnalysis.Of(document, documents))
    {
    }

    /// <summary>Builds the lines of <paramref name="document"/> from an analysis that was made already.</summary>
    public SourceViewModel(DeviceDocument document, IDeviceDocumentService documents, ILocalizer localizer, SourceAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(localizer);

        _document = document;
        _documents = documents;
        _localizer = localizer;
        Summary = string.Empty;
        Lines = [];
        Load(document, analysis);
    }

    /// <summary>One entry for each line of the text.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SourceLineViewModel> Lines { get; private set; }

    /// <summary>"Lines: 120". Rendered again when the language changes.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; }

    /// <summary>
    /// <see langword="true"/> when there is text to show; <see langword="false"/> for a new
    /// document that EdsDcfNet could not render.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool HasText { get; private set; }

    /// <summary>The opposite of <see cref="HasText"/>: the pane shows its "no file yet" note.</summary>
    public bool IsEmpty => !HasText;

    /// <summary>
    /// <see langword="true"/> for a new document and for one with changes that are not saved: the
    /// text is what saving would write, not a file that exists.
    /// </summary>
    [ObservableProperty]
    public partial bool IsPreview { get; private set; }

    /// <summary>
    /// <see langword="true"/> while the text of the document as it is now cannot be produced: the
    /// lines are the last text that could be.
    /// </summary>
    [ObservableProperty]
    public partial bool IsBehindEdits { get; internal set; }

    /// <summary>
    /// <see langword="true"/> when lines and objects are linked (EDS, DCF); <see langword="false"/>
    /// for the XML formats, whose text is only shown.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotLinked))]
    public partial bool IsLinked { get; private set; }

    /// <summary>The opposite of <see cref="IsLinked"/>, for the note that says the selection is not linked.</summary>
    public bool IsNotLinked => HasText && !IsLinked;

    /// <summary>The number of lines that have a finding.</summary>
    [ObservableProperty]
    public partial int MarkedLineCount { get; private set; }

    /// <summary>
    /// The line the user chose, or <see langword="null"/>. It is set by the user only: selecting
    /// an object highlights its section but leaves the chosen line where it is.
    /// </summary>
    [ObservableProperty]
    public partial SourceLineViewModel? SelectedLine { get; set; }

    /// <summary>The first and last line of the highlighted section; <c>(0, 0)</c> when nothing is highlighted.</summary>
    public (int First, int Last) HighlightedLines => _highlighted;

    /// <summary>Raised with a 1-based line number that the view should scroll into sight.</summary>
    public event EventHandler<int>? RevealRequested;

    /// <summary>Which object or sub-object owns <paramref name="line"/>; <see langword="false"/> when none does.</summary>
    public bool TryGetObjectAt(int line, out SourceObject address)
    {
        address = default;
        return IsLinked && _map.TryGetObject(line, out address);
    }

    /// <summary>
    /// Marks the section of an object or sub-object. Nothing is marked when the text has no
    /// section for it, and for the XML formats.
    /// </summary>
    /// <param name="index">The object's index.</param>
    /// <param name="subIndex">The sub-index; <see langword="null"/> for the object itself.</param>
    /// <param name="reveal">Whether the view should scroll the section's header line into sight.</param>
    public void Highlight(ushort index, byte? subIndex, bool reveal)
    {
        if (!IsLinked || !_map.TryGetLines(index, subIndex, out int first, out int last))
        {
            ClearHighlight();
            return;
        }

        SetHighlight(first, last);
        if (reveal)
        {
            RevealRequested?.Invoke(this, first);
        }
    }

    /// <summary>
    /// Makes <paramref name="line"/> the chosen line and asks the view to scroll it into sight.
    /// Does nothing for a line the text does not have.
    /// </summary>
    /// <param name="line">A 1-based line number.</param>
    public void RevealLine(int line)
    {
        if (line < 1 || line > _lines.Length)
        {
            return;
        }

        SelectedLine = _lines[line - 1];
        RevealRequested?.Invoke(this, line);
    }

    /// <summary>Brings the line that holds a reference into sight, as <see cref="RevealLine"/> does; nothing happens when the text has none.</summary>
    /// <param name="reference">A place that no entry of the object dictionary holds.</param>
    internal void RevealReference(ObjectReference reference)
    {
        if (ReferenceLine.Find(reference, _map, [.. _lines.Select(l => l.Text)]) is { } line)
        {
            RevealLine(line);
        }
    }

    /// <summary>
    /// What the validation reports beyond its base rules when this view model has to analyse the
    /// text itself (<see cref="Revalidate"/>, <see cref="Load(DeviceDocument)"/>); <see langword="null"/>
    /// means the base rules only. A view model given an analysis shows what that analysis found.
    /// </summary>
    public SourceValidationOptions? ValidationOptions { get; set; }

    /// <summary>Removes the section mark.</summary>
    public void ClearHighlight() => SetHighlight(0, 0);

    /// <summary>Shows the text of <paramref name="document"/>, for instance after a new document was saved.</summary>
    public void Load(DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        Load(document, SourceAnalysis.Of(document, _documents, ValidationOptions));
    }

    /// <summary>Shows the text of <paramref name="document"/> as <paramref name="analysis"/> found it.</summary>
    public void Load(DeviceDocument document, SourceAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(analysis);

        _document = document;
        _text = analysis.Text;
        HasText = analysis.Text is not null;
        IsPreview = IsPreviewOf(document, analysis);
        IsLinked = analysis.IsLinked;
        _highlighted = (0, 0);
        SelectedLine = null;

        IReadOnlyList<string> split = analysis.Lines;
        int width = split.Count.ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
        _lines = new SourceLineViewModel[split.Count];
        for (int i = 0; i < split.Count; i++)
        {
            string number = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            _lines[i] = new SourceLineViewModel(i + 1, number.PadLeft(width), split[i]);
        }

        Lines = _lines;
        _map = analysis.Map;
        int lineCount = split.Count;
        _summary = l => l.Format("Source_Summary", lineCount);
        Summary = _summary(_localizer);
        Mark(analysis);
    }

    /// <summary>
    /// Shows <paramref name="analysis"/>: the lines are built again when its text differs from the
    /// one shown, otherwise only the markers move, so that the pane keeps its place.
    /// </summary>
    /// <returns><see langword="true"/> when the lines were built again.</returns>
    internal bool Show(DeviceDocument document, SourceAnalysis analysis)
    {
        if (string.Equals(_text, analysis.Text, StringComparison.Ordinal) && IsLinked == analysis.IsLinked)
        {
            _document = document;
            IsPreview = IsPreviewOf(document, analysis);
            Mark(analysis);
            return false;
        }

        Load(document, analysis);
        return true;
    }

    private bool IsPreviewOf(DeviceDocument document, SourceAnalysis analysis) => !IsBehindEdits && (document.IsNew || analysis.IsPreview);

    // A text that is behind the edits is not what saving would write.
    partial void OnIsBehindEditsChanged(bool value)
    {
        if (value)
        {
            IsPreview = false;
        }
    }

    /// <summary>Asks the validator again about the text shown and moves the markers accordingly.</summary>
    public void Revalidate() => Mark(SourceAnalysis.From(DocumentAnalysis.OfText(_document, _documents, _text, ValidationOptions)));

    /// <summary>Moves the markers to the findings of <paramref name="analysis"/>, which must describe the text shown.</summary>
    public void Mark(SourceAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(analysis);

        foreach (SourceLineViewModel line in _lines.Where(l => l.HasMarker))
        {
            line.SetFindings([]);
        }

        MarkedLineCount = 0;
        if (!IsLinked)
        {
            return;
        }

        foreach (IGrouping<int, IniValidationIssue> atLine in analysis.Findings.Where(i => i.Line is { } n && n >= 1 && n <= _lines.Length).GroupBy(i => i.Line!.Value))
        {
            _lines[atLine.Key - 1].SetFindings([.. atLine]);
            MarkedLineCount++;
        }
    }

    internal void Relocalize() => Summary = _summary(_localizer);

    private void SetHighlight(int first, int last)
    {
        if (_highlighted == (first, last))
        {
            return;
        }

        Mark(_highlighted, false);
        _highlighted = (first, last);
        Mark(_highlighted, true);
        OnPropertyChanged(nameof(HighlightedLines));
    }

    private void Mark((int First, int Last) range, bool on)
    {
        for (int number = range.First; number <= range.Last && number >= 1 && number <= _lines.Length; number++)
        {
            _lines[number - 1].IsHighlighted = on;
        }
    }
}

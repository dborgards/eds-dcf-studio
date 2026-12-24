using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>One row of the problems panel: a finding, or the header of a group of findings.</summary>
public abstract class ProblemRowViewModel : ObservableObject
{
    /// <summary><see langword="true"/> for the header of a group; headers cannot be chosen.</summary>
    public abstract bool IsHeader { get; }

    /// <summary><see langword="true"/> for a finding.</summary>
    public bool IsFinding => !IsHeader;
}

/// <summary>
/// One finding of the problems panel: either of the model validation or of the raw-text
/// validator. Both kinds carry what is known about where the finding is — the object, the line —
/// so that either can be followed to the tree, the table and the source.
/// </summary>
public sealed partial class ValidationIssueViewModel : ProblemRowViewModel
{
    /// <summary>Creates the view model of a finding of the model validation.</summary>
    /// <param name="issue">The finding.</param>
    /// <param name="map">The text's map, to find the line of the finding's object; <see langword="null"/> when the text is not linked.</param>
    public ValidationIssueViewModel(ValidationIssue issue, SourceMap? map = null)
        : this(DocumentFinding.FromModel(issue, map), null)
    {
    }

    /// <summary>Creates the view model of a finding of the raw-text validator.</summary>
    /// <param name="issue">The finding.</param>
    /// <param name="map">The text's map, to find the object the line belongs to; <see langword="null"/> when the text is not linked.</param>
    /// <param name="profile">The device profile the document declares; named on the card for a finding of the profile rules.</param>
    public ValidationIssueViewModel(IniValidationIssue issue, SourceMap? map, ushort? profile = null)
        : this(DocumentFinding.FromText(issue, map), profile)
    {
    }

    /// <summary>Creates the view model of a finding the shared validation path produced.</summary>
    /// <param name="finding">The finding, from <see cref="DocumentChecker"/> or <see cref="DocumentFindings.Merge"/>.</param>
    /// <param name="profile">The device profile the document declares; named on the card for a finding of the profile rules.</param>
    public ValidationIssueViewModel(DocumentFinding finding, ushort? profile = null)
    {
        ArgumentNullException.ThrowIfNull(finding);

        _profile = profile;
        Finding = finding;
        IsError = finding.IsError;
        Path = finding.Path;
        Message = finding.Message;
        Code = finding.Code;
        Rule = RuleCatalog.Find(finding.Code);
        Origin = finding.Origin;
        OriginText = string.Empty;
        ObjectIndex = finding.ObjectIndex;
        SubIndex = finding.SubIndex;
        Line = finding.Line;
        Section = finding.Section;
        Key = finding.Key;
        Value = finding.Value;
        IsFromSource = finding.IsFromSource;
        Location = finding.Location;
        LineText = string.Empty;
    }

    /// <summary>
    /// <see langword="true"/> when the finding has no counterpart among the findings of the saved
    /// state: the changes that are not saved yet brought it (see <see cref="FindingChanges"/>).
    /// </summary>
    public bool IsNewSinceSave { get; init; }

    // How the document finds the quick fix of this finding and applies it; a finding that belongs to
    // no document has neither.
    internal Func<QuickFix?>? SeekFix { get; init; }

    internal Action<ValidationIssueViewModel>? ApplySoughtFix { get; init; }

    private ILocalizer? _localizer;
    private bool _fixSought;
    private QuickFix? _fix;

    // Sought when first asked for, which is when the finding's card or its menu is shown: the search
    // tries the fix on the whole document, too much to do for every finding of the list.
    private QuickFix? Fix
    {
        get
        {
            if (!_fixSought)
            {
                _fixSought = true;
                _fix = SeekFix?.Invoke();
            }

            return _fix;
        }
    }

    // Whether the document can be edited has changed: a repair that was not offered may be now.
    internal void ForgetFix()
    {
        if (!_fixSought)
        {
            return;
        }

        _fixSought = false;
        _fix = null;
        OnPropertyChanged(nameof(HasFix));
        OnPropertyChanged(nameof(FixLabel));
        ApplyFixCommand.NotifyCanExecuteChanged();
    }

    /// <summary><see langword="true"/> when the finding has one obvious repair (<see cref="QuickFixes"/>).</summary>
    public bool HasFix => Fix is not null;

    /// <summary>What the repair does, with the values it writes; <see langword="null"/> without a repair.</summary>
    public string? FixLabel => Fix is { } fix && _localizer is not null ? DocumentViewModel.Describe(fix)(_localizer) : null;

    /// <summary>Repairs the finding, as one step of the document's history.</summary>
    [RelayCommand(CanExecute = nameof(HasFix))]
    private void ApplyFix() => ApplySoughtFix?.Invoke(this);

    /// <summary>The finding as the shared validation path produced it.</summary>
    public DocumentFinding Finding { get; }

    private readonly ushort? _profile;

    /// <summary>Which pass of the validation found the finding.</summary>
    public FindingOrigin Origin { get; }

    /// <summary>
    /// Where the finding comes from, in words: "Model", "File text", "Reader" or "Device profile CiA 401".
    /// Rendered again when the language changes.
    /// </summary>
    [ObservableProperty]
    public partial string OriginText { get; private set; }

    /// <summary>The index of the object the finding belongs to; <see langword="null"/> when it names none.</summary>
    public ushort? ObjectIndex { get; }

    /// <summary>The sub-index, when the finding belongs to a sub-object.</summary>
    public byte? SubIndex { get; }

    /// <summary><see langword="true"/> for a finding of severity error.</summary>
    public bool IsError { get; }

    /// <summary><see langword="true"/> for a finding that is not an error.</summary>
    public bool IsWarning => !IsError;

    /// <inheritdoc />
    public override bool IsHeader => false;

    /// <summary>
    /// Where in the model the issue is, e.g. <c>ObjectDictionary.Objects[0x1018]</c>. A finding of the
    /// raw text has the path of its object, or its section and key.
    /// </summary>
    public string Path { get; }

    /// <summary>The validator's message. EdsDcfNet reports these in English.</summary>
    public string Message { get; }

    /// <summary>The stable rule code, if the rule has one.</summary>
    public string? Code { get; }

    /// <summary><see langword="true"/> when the rule has a code.</summary>
    public bool HasCode => !string.IsNullOrEmpty(Code);

    /// <summary>The rule from EdsDcfNet's catalogue behind <see cref="Code"/>; <see langword="null"/> without a code or when the catalogue does not know it.</summary>
    public ValidationRule? Rule { get; }

    /// <summary><see langword="true"/> when the catalogue knows the finding's rule.</summary>
    public bool HasRule => Rule is not null;

    /// <summary>The rule's title, in the library's English; <see langword="null"/> when the rule is unknown.</summary>
    public string? RuleTitle => Rule?.Title;

    /// <summary>The studio's plain-language title of the finding's cause, else of its rule; <see langword="null"/> when the studio has no text for either. Rendered again when the language changes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlainText), nameof(DisplayTitle))]
    public partial string? PlainTitle { get; private set; }

    /// <summary>The studio's explanation of the finding; <see langword="null"/> without plain text.</summary>
    [ObservableProperty]
    public partial string? Explanation { get; private set; }

    /// <summary>What the user can do about the finding; <see langword="null"/> without plain text.</summary>
    [ObservableProperty]
    public partial string? Action { get; private set; }

    /// <summary><see langword="true"/> when the studio has plain-language texts for the rule code.</summary>
    public bool HasPlainText => PlainTitle is not null;

    /// <summary>The plain title when there is one, else the catalogue's title; <see langword="null"/> when there is neither.</summary>
    public string? DisplayTitle => PlainTitle ?? RuleTitle;

    /// <summary>
    /// Whether the technical details of the card are open. Without plain text they start open, so
    /// nothing is hidden; once the user has toggled them, their choice stays.
    /// </summary>
    public bool DetailsExpanded
    {
        get => _detailsExpanded ?? !HasPlainText;
        set
        {
            if (_detailsExpanded != value)
            {
                _detailsExpanded = value;
                OnPropertyChanged();
            }
        }
    }

    private bool? _detailsExpanded;

    /// <summary>The clause of the standard the rule comes from (<c>CiA 306-1 Table 7</c>); <see langword="null"/> when the rule has none.</summary>
    public string? SpecReference => string.IsNullOrWhiteSpace(Rule?.SpecReference) ? null : Rule.SpecReference;

    /// <summary><see langword="true"/> when the rule names a clause of the standard.</summary>
    public bool HasSpecReference => SpecReference is not null;

    /// <summary>A page that explains the rule, when the library has one (none has today).</summary>
    public Uri? HelpUri => Rule?.HelpUri;

    /// <summary><see langword="true"/> when the rule has a help page.</summary>
    public bool HasHelp => HelpUri is not null;

    /// <summary>The value the raw-text validator quotes (the text it objected to); <see langword="null"/> when there is none.</summary>
    public string? Value { get; }

    /// <summary><see langword="true"/> when the finding quotes a value.</summary>
    public bool HasValue => Value is not null;

    /// <summary>The 1-based line in the file's text, when the finding has one.</summary>
    public int? Line { get; }

    /// <summary><see langword="true"/> when the finding has a line.</summary>
    public bool HasLine => Line is not null;

    /// <summary>The section of the raw text the finding is in, if it is one of the raw text's.</summary>
    public string? Section { get; }

    /// <summary>The key of the raw text the finding is about, if it names one.</summary>
    public string? Key { get; }

    /// <summary><see langword="true"/> when the raw-text validator found it, <see langword="false"/> for the model validation.</summary>
    public bool IsFromSource { get; }

    /// <summary>The object's address (<c>0x1018</c>, <c>0x1018:01</c>) when the finding belongs to an object.</summary>
    public string? Address => ObjectIndex is { } index ? FormatAddress(index, SubIndex) : null;

    /// <summary>
    /// What the panel shows as the place of the finding: the object's address, else the path of
    /// the model, else the section and key of the text.
    /// </summary>
    public string Location { get; }

    /// <summary>"Line 12"; empty without a line. Rendered again when the language changes.</summary>
    [ObservableProperty]
    public partial string LineText { get; private set; }

    /// <summary>
    /// The finding as plain text for the clipboard, one fact on each line: the code, the location,
    /// the line, the message and the reference; with the plain title, explanation and advice first
    /// when the studio has them. Lines of facts the finding lacks are left out.
    /// </summary>
    public string ToClipboardText()
        => string.Join(
            Environment.NewLine,
            new[] { PlainTitle, Explanation, Action, Code, Location, string.IsNullOrEmpty(LineText) ? null : LineText, Message, SpecReference }
                .Where(part => !string.IsNullOrEmpty(part)));

    /// <summary>The finding as the plain, language-neutral line of a report.</summary>
    public ReportFinding ToReportFinding() => Finding.ToReportFinding();

    /// <summary>The address of an object or sub-object as the interface writes it.</summary>
    public static string FormatAddress(ushort index, byte? subIndex) => DocumentFinding.FormatAddress(index, subIndex);

    /// <summary>What a screen reader says for the finding: its severity, which the row shows by a colour, then its texts.</summary>
    public string AccessibleName
        => SpokenText.Join(
            _localizer?[IsError ? "Rules_SettingError" : "Rules_SettingWarning"],
            IsNewSinceSave ? _localizer?["Finding_New"] : null,
            Code,
            Location,
            LineText,
            Message);

    /// <inheritdoc cref="AccessibleName"/>
    public override string ToString() => AccessibleName;

    internal void Relocalize(ILocalizer localizer)
    {
        _localizer = localizer;
        if (_fixSought)
        {
            OnPropertyChanged(nameof(FixLabel));
        }

        RuleText? text = localizer.FindRuleText(Code, Finding.Cause);
        PlainTitle = Named(text?.Title);
        Explanation = Named(text?.Explanation);
        Action = Named(text?.Action);
        OnPropertyChanged(nameof(DetailsExpanded));
        LineText = Line is { } line ? localizer.Format("Problems_Line", line) : string.Empty;
        OriginText = Origin switch
        {
            FindingOrigin.Profile when _profile is { } profile => localizer.Format("Finding_Origin_Profile", profile),
            FindingOrigin.Profile => localizer["Finding_Origin_ProfileUnknown"],
            FindingOrigin.Reader => localizer["Finding_Origin_Reader"],
            FindingOrigin.DataSheet => localizer["Finding_Origin_DataSheet"],
            FindingOrigin.Text => localizer["Finding_Origin_Text"],
            _ => localizer["Finding_Origin_Model"],
        };
        OnPropertyChanged(nameof(AccessibleName));

        // The texts about two files say which formats these are; only they have placeholders.
        string? Named(string? part)
            => part is not null && Origin == FindingOrigin.DataSheet
                ? string.Format(CultureInfo.InvariantCulture, part, Finding.IsXml ? "XDC" : "DCF", Finding.IsXml ? "XDD" : "EDS")
                : part;
    }
}

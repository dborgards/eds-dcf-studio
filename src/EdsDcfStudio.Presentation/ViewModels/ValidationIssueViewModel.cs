using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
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
    {
        ArgumentNullException.ThrowIfNull(issue);

        IsError = issue.Severity == ValidationSeverity.Error;
        Path = issue.Path;
        Message = issue.Message;
        Code = issue.Code;
        Rule = RuleCatalog.Find(issue.Code);
        Origin = FindingOrigin.Model;
        OriginText = string.Empty;
        if (ObjectPath.TryParse(issue.Path, out ushort index, out byte? subIndex))
        {
            ObjectIndex = index;
            SubIndex = subIndex;
            if (map is not null && map.TryGetLines(index, subIndex, out int first, out _))
            {
                Line = first;
            }
        }

        Location = Address ?? issue.Path;
        LineText = string.Empty;
    }

    /// <summary>Creates the view model of a finding of the raw-text validator.</summary>
    /// <param name="issue">The finding.</param>
    /// <param name="map">The text's map, to find the object the line belongs to; <see langword="null"/> when the text is not linked.</param>
    /// <param name="profile">The device profile the document declares; named on the card for a finding of the profile rules.</param>
    public ValidationIssueViewModel(IniValidationIssue issue, SourceMap? map, ushort? profile = null)
    {
        ArgumentNullException.ThrowIfNull(issue);

        _profile = profile;
        Origin = FindingOrigins.OfRaw(issue.Code);
        OriginText = string.Empty;

        IsError = issue.Severity == IniValidationSeverity.Error;
        Message = issue.Message;
        Code = issue.Code;
        Rule = RuleCatalog.Find(issue.Code);
        Value = string.IsNullOrEmpty(issue.Value) ? null : issue.Value;
        Line = issue.Line;
        Section = issue.Section;
        Key = issue.Key;
        IsFromSource = true;
        if (issue.Line is { } line && map is not null && map.TryGetObject(line, out SourceObject address))
        {
            ObjectIndex = address.Index;
            SubIndex = address.SubIndex;
        }

        string where = string.IsNullOrEmpty(issue.Section) ? string.Empty : $"[{issue.Section}]";
        string key = string.IsNullOrEmpty(issue.Key) ? string.Empty : issue.Key;
        Path = ObjectIndex is { } index
            ? FormatPath(index, SubIndex)
            : string.IsNullOrEmpty(key) ? issue.Section ?? string.Empty : $"{issue.Section}.{key}";
        Location = Address ?? (key.Length == 0 ? where : $"{where} {key}".TrimStart());
        LineText = string.Empty;
    }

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
    /// the line, the message and the reference. Lines of facts the finding lacks are left out.
    /// </summary>
    public string ToClipboardText()
        => string.Join(
            Environment.NewLine,
            new[] { Code, Location, string.IsNullOrEmpty(LineText) ? null : LineText, Message, SpecReference }
                .Where(part => !string.IsNullOrEmpty(part)));

    /// <summary>The finding as the plain, language-neutral line of a report.</summary>
    public ReportFinding ToReportFinding()
        => ReportFinding.Create(
            IsError ? ReportSeverity.Error : ReportSeverity.Warning,
            Code,
            Message,
            Location,
            Line,
            Origin);

    /// <summary>The address of an object or sub-object as the interface writes it.</summary>
    public static string FormatAddress(ushort index, byte? subIndex)
        => subIndex is { } sub
            ? string.Create(CultureInfo.InvariantCulture, $"0x{index:X4}:{sub:X2}")
            : string.Create(CultureInfo.InvariantCulture, $"0x{index:X4}");

    internal void Relocalize(ILocalizer localizer)
    {
        LineText = Line is { } line ? localizer.Format("Problems_Line", line) : string.Empty;
        OriginText = Origin switch
        {
            FindingOrigin.Profile when _profile is { } profile => localizer.Format("Finding_Origin_Profile", profile),
            FindingOrigin.Profile => localizer["Finding_Origin_ProfileUnknown"],
            FindingOrigin.Reader => localizer["Finding_Origin_Reader"],
            FindingOrigin.Text => localizer["Finding_Origin_Text"],
            _ => localizer["Finding_Origin_Model"],
        };
    }

    private static string FormatPath(ushort index, byte? subIndex)
        => subIndex is { } sub
            ? string.Create(CultureInfo.InvariantCulture, $"ObjectDictionary.Objects[0x{index:X4}].SubObjects[0x{sub:X2}]")
            : string.Create(CultureInfo.InvariantCulture, $"ObjectDictionary.Objects[0x{index:X4}]");
}

using System.Globalization;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Core.Validation;

/// <summary>
/// One finding of a document, from either validator, with what is known about where it is: the
/// object, the line, the section and key. A plain value without a culture and without a UI type;
/// the problems panel and the folder summary are both built from it
/// (docs/decisions/0010-shared-validation-path-and-folder-summary.md).
/// </summary>
/// <param name="IsError"><see langword="true"/> for severity error, <see langword="false"/> for a warning.</param>
/// <param name="Path">Where in the model the finding is (<c>ObjectDictionary.Objects[0x1018]</c>), or the section and key of the text.</param>
/// <param name="Message">The validator's message; English, as the library writes it.</param>
/// <param name="Code">The stable rule code, when the finding has one.</param>
/// <param name="ObjectIndex">The index of the object the finding belongs to, when it names one.</param>
/// <param name="SubIndex">The sub-index, when the finding belongs to a sub-object.</param>
/// <param name="Line">The 1-based line in the file's text, when the finding has one.</param>
/// <param name="Section">The section of the raw text the finding is in.</param>
/// <param name="Key">The key of the raw text the finding is about.</param>
/// <param name="Value">The value the raw-text validator quotes.</param>
/// <param name="Origin">Which pass of the validation found the finding.</param>
/// <param name="Location">The object's address, else the path of the model, else the section and key of the text.</param>
/// <param name="IsFromSource"><see langword="true"/> when the raw-text validator found it.</param>
/// <param name="Cause">The stable id of the exact cause (<c>PRF004.cia408-resolution-reserved</c>), when the validator names one.</param>
/// <param name="IsXml">For <see cref="FindingOrigin.DataSheet"/>: <see langword="true"/> when an XDC was held against its XDD, <see langword="false"/> for DCF and EDS.</param>
public sealed record DocumentFinding(
    bool IsError,
    string Path,
    string Message,
    string? Code,
    ushort? ObjectIndex,
    byte? SubIndex,
    int? Line,
    string? Section,
    string? Key,
    string? Value,
    FindingOrigin Origin,
    string Location,
    bool IsFromSource,
    string? Cause = null,
    bool IsXml = false)
{
    /// <summary><see langword="true"/> when the rule has a code.</summary>
    public bool HasCode => !string.IsNullOrEmpty(Code);

    /// <summary>Describes a finding of the model validation.</summary>
    /// <param name="issue">The finding.</param>
    /// <param name="map">The text's map, to find the line the finding is about; <see langword="null"/> without a text.</param>
    public static DocumentFinding FromModel(ValidationIssue issue, SourceMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(issue);

        ushort? objectIndex = null;
        byte? subIndex = null;
        if (ObjectPath.TryParse(issue.Path, out ushort index, out byte? sub))
        {
            objectIndex = index;
            subIndex = sub;
        }

        return new DocumentFinding(
            issue.Severity == ValidationSeverity.Error,
            issue.Path,
            issue.Message,
            issue.Code,
            objectIndex,
            subIndex,
            map?.LineOf(issue.Path),
            null,
            null,
            null,
            FindingOrigin.Model,
            objectIndex is { } shown ? FormatAddress(shown, subIndex) : issue.Path,
            false,
            string.IsNullOrEmpty(issue.Cause) ? null : issue.Cause);
    }

    /// <summary>Describes a finding of the raw-text validator.</summary>
    /// <param name="issue">The finding.</param>
    /// <param name="map">The text's map, to find the object the line belongs to; <see langword="null"/> without a text.</param>
    public static DocumentFinding FromText(IniValidationIssue issue, SourceMap? map)
    {
        ArgumentNullException.ThrowIfNull(issue);

        ushort? objectIndex = null;
        byte? subIndex = null;
        if (issue.Line is { } line && map is not null && map.TryGetObject(line, out SourceObject address))
        {
            objectIndex = address.Index;
            subIndex = address.SubIndex;
        }

        // Objects that are missing in the text have no section in it.
        bool isObjectList = string.IsNullOrEmpty(issue.Section) && FindingOrigins.OfRaw(issue.Code) == FindingOrigin.DataSheet;
        string where = isObjectList ? "ObjectDictionary" : string.IsNullOrEmpty(issue.Section) ? string.Empty : $"[{issue.Section}]";
        string key = string.IsNullOrEmpty(issue.Key) ? string.Empty : issue.Key;
        string path = objectIndex is { } index
            ? FormatPath(index, subIndex)
            : key.Length == 0 ? where.Trim('[', ']') : $"{issue.Section}.{key}";
        string location = objectIndex is { } shown
            ? FormatAddress(shown, subIndex)
            : key.Length == 0 ? where : $"{where} {key}".TrimStart();

        return new DocumentFinding(
            issue.Severity == IniValidationSeverity.Error,
            path,
            issue.Message,
            issue.Code,
            objectIndex,
            subIndex,
            issue.Line,
            issue.Section,
            issue.Key,
            string.IsNullOrEmpty(issue.Value) ? null : issue.Value,
            FindingOrigins.OfRaw(issue.Code),
            location,
            true,
            string.IsNullOrEmpty(issue.Cause) ? null : issue.Cause);
    }

    /// <summary>The finding as the plain, language-neutral entry of a report.</summary>
    public ReportFinding ToReportFinding()
        => ReportFinding.Create(IsError ? ReportSeverity.Error : ReportSeverity.Warning, Code, Message, Location, Line, Origin)
            with
        { ModelPath = Origin == FindingOrigin.Model ? Path : null };

    /// <summary>The address of an object or sub-object as the interface writes it: <c>0x1018</c>, <c>0x1018:01</c>.</summary>
    public static string FormatAddress(ushort index, byte? subIndex)
        => subIndex is { } sub
            ? string.Create(CultureInfo.InvariantCulture, $"0x{index:X4}:{sub:X2}")
            : string.Create(CultureInfo.InvariantCulture, $"0x{index:X4}");

    internal static string FormatPath(ushort index, byte? subIndex)
        => subIndex is { } sub
            ? string.Create(CultureInfo.InvariantCulture, $"ObjectDictionary.Objects[0x{index:X4}].SubObjects[0x{sub:X2}]")
            : string.Create(CultureInfo.InvariantCulture, $"ObjectDictionary.Objects[0x{index:X4}]");
}

/// <summary>The one rule that joins the findings of the two validators into the list a document shows.</summary>
public static class DocumentFindings
{
    /// <summary>
    /// Joins the findings of the model validation with those of the raw text. A finding of the model
    /// is dropped when the raw text reports the same rule code at the same object, because the raw
    /// one also knows its line. The result has errors first, then the findings in the order of their
    /// location.
    /// </summary>
    /// <param name="model">The findings of the model validation.</param>
    /// <param name="text">The findings of the raw-text validator.</param>
    /// <param name="map">The text's map; <see langword="null"/> without a text.</param>
    /// <param name="textIsCurrent">
    /// <see langword="false"/> when <paramref name="text"/> comes from an older text than the model:
    /// then no finding of the model is dropped, because the raw one may say what is no longer true.
    /// </param>
    /// <param name="further">Findings of another check to put in order with them, such as those of <see cref="ProfileCheck"/> in an XDD or XDC. One without a line gets that of its path.</param>
    public static IReadOnlyList<DocumentFinding> Merge(
        IEnumerable<ValidationIssue> model, IEnumerable<IniValidationIssue> text, SourceMap? map, bool textIsCurrent = true, IEnumerable<DocumentFinding>? further = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(text);

        DocumentFinding[] raw = [.. text.Select(f => DocumentFinding.FromText(f, map))];
        HashSet<(string Code, ushort Index, byte? SubIndex)> located = [.. raw
            .Where(r => r.HasCode && r.ObjectIndex is not null)
            .Select(r => (r.Code!, r.ObjectIndex!.Value, r.SubIndex))];

        IEnumerable<DocumentFinding> fromModel = model
            .Select(i => DocumentFinding.FromModel(i, map))
            .Where(m => !(textIsCurrent && m.HasCode && m.ObjectIndex is { } index && located.Contains((m.Code!, index, m.SubIndex))));

        return [.. raw.Concat(fromModel).Concat((further ?? []).Select(f => f.Line is null ? f with { Line = map?.LineOf(PathOfValue(f)) } : f))
            .OrderByDescending(i => i.IsError)
            .ThenBy(i => i.Path, StringComparer.Ordinal)
            .ThenBy(i => i.Line ?? int.MaxValue)
            .ThenBy(i => i.Code, StringComparer.Ordinal)];
    }

    // The path of a finding from a text ends at the object; its key says which value is meant.
    private static string PathOfValue(DocumentFinding finding)
        => finding.ObjectIndex is null || string.IsNullOrEmpty(finding.Key) ? finding.Path : $"{finding.Path}.{finding.Key}";
}

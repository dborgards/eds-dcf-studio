using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The rules of the problems panel that need no state: how the findings of the model validation
/// and of the raw-text validator become one list, which of them a filter lets through and how
/// they are grouped.
/// </summary>
public static class ProblemList
{
    /// <summary>
    /// Joins the findings of the model validation with those of the raw text. A finding of the model
    /// is dropped when the raw text reports the same rule code at the same object, because the raw
    /// one also knows its line. The result has errors first, then the findings in the order of their
    /// location.
    /// </summary>
    /// <param name="model">The findings of the model validation.</param>
    /// <param name="analysis">The text of the document, its map and the findings of the raw text.</param>
    public static IReadOnlyList<ValidationIssueViewModel> Merge(IEnumerable<ValidationIssue> model, SourceAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(analysis);

        EdsDcfStudio.Core.Documents.SourceMap? map = analysis.IsLinked ? analysis.Map : null;
        ValidationIssueViewModel[] raw = [.. analysis.Findings.Select(f => new ValidationIssueViewModel(f, map, analysis.Profile))];
        HashSet<(string Code, ushort Index, byte? SubIndex)> located = [.. raw
            .Where(r => r.HasCode && r.ObjectIndex is not null)
            .Select(r => (r.Code!, r.ObjectIndex!.Value, r.SubIndex))];

        IEnumerable<ValidationIssueViewModel> fromModel = model
            .Select(i => new ValidationIssueViewModel(i, map))
            .Where(m => !(m.HasCode && m.ObjectIndex is { } index && located.Contains((m.Code!, index, m.SubIndex))));

        return [.. raw.Concat(fromModel)
            .OrderByDescending(i => i.IsError)
            .ThenBy(i => i.Path, StringComparer.Ordinal)
            .ThenBy(i => i.Line ?? int.MaxValue)
            .ThenBy(i => i.Code, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Whether a finding passes the filter: its severity is wanted, and the text, if there is any,
    /// occurs in its code, location or message, ignoring case.
    /// </summary>
    public static bool Matches(ValidationIssueViewModel finding, bool errors, bool warnings, string? text)
    {
        ArgumentNullException.ThrowIfNull(finding);

        if (finding.IsError ? !errors : !warnings)
        {
            return false;
        }

        string needle = text?.Trim() ?? string.Empty;
        return needle.Length == 0
            || (finding.Code?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false)
            || finding.Location.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || finding.Message.Contains(needle, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Puts <paramref name="findings"/> in display order: as they are for <see cref="ProblemGrouping.None"/>,
    /// otherwise each group behind a header with its name and count. Empty groups have no header.
    /// </summary>
    /// <param name="findings">The findings that passed the filter, errors first.</param>
    /// <param name="grouping">How to group them.</param>
    /// <param name="localizer">Renders the names of the groups.</param>
    /// <param name="objectName">The name of the object with the given index, or <see langword="null"/>.</param>
    public static IReadOnlyList<ProblemRowViewModel> Arrange(
        IReadOnlyList<ValidationIssueViewModel> findings,
        ProblemGrouping grouping,
        ILocalizer localizer,
        Func<ushort, string?> objectName)
    {
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(objectName);

        switch (grouping)
        {
            case ProblemGrouping.Severity:
                return Headed(
                    findings.GroupBy(f => f.IsError).OrderByDescending(g => g.Key),
                    g => new ProblemGroupViewModel(l => l[g.Key ? "Problems_Errors" : "Problems_Warnings"], g.Count(), false, g.Key, localizer));
            case ProblemGrouping.Rule:
                return Headed(
                    findings.GroupBy(f => f.Code ?? string.Empty, StringComparer.Ordinal)
                        .OrderBy(g => g.Key.Length == 0).ThenBy(g => g.Key, StringComparer.Ordinal),
                    g => g.Key.Length == 0
                        ? new ProblemGroupViewModel(l => l["Problems_NoRule"], g.Count(), false, null, localizer)
                        : new ProblemGroupViewModel(_ => RuleHeading(g.Key), g.Count(), true, null, localizer));
            case ProblemGrouping.Object:
                return Headed(
                    findings.GroupBy(f => f.ObjectIndex)
                        .OrderBy(g => g.Key is null).ThenBy(g => g.Key),
                    g =>
                    {
                        if (g.Key is not { } index)
                        {
                            return new ProblemGroupViewModel(l => l["Problems_NoObject"], g.Count(), false, null, localizer);
                        }

                        string address = ValidationIssueViewModel.FormatAddress(index, null);
                        string title = objectName(index) is { Length: > 0 } name ? $"{address}  {name}" : address;
                        return new ProblemGroupViewModel(_ => title, g.Count(), true, null, localizer);
                    });
            default:
                return findings;
        }
    }

    // The code, followed by the rule's title when the catalogue has one; both are the library's English.
    private static string RuleHeading(string code)
        => RuleCatalog.Find(code) is { Title: { Length: > 0 } title } ? $"{code}  {title}" : code;

    private static List<ProblemRowViewModel> Headed<TKey>(
        IEnumerable<IGrouping<TKey, ValidationIssueViewModel>> groups,
        Func<IGrouping<TKey, ValidationIssueViewModel>, ProblemGroupViewModel> header)
    {
        List<ProblemRowViewModel> rows = [];
        foreach (IGrouping<TKey, ValidationIssueViewModel> group in groups)
        {
            rows.Add(header(group));
            rows.AddRange(group);
        }

        return rows;
    }
}

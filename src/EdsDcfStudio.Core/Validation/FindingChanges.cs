using System.Text.RegularExpressions;

namespace EdsDcfStudio.Core.Validation;

/// <summary>Which findings of a document were not there when it was last saved or opened.</summary>
/// <remarks>
/// A finding has a counterpart when both have the same rule code, severity, object index and
/// sub-index, path (the object's, or the section and key of the text for a finding of no object),
/// key of the text, and message, where line numbers named in the message are ignored: an edit
/// moves lines. Each saved finding is the counterpart of one current finding at most.
/// </remarks>
public static partial class FindingChanges
{
    /// <summary>The findings of <paramref name="current"/> without a counterpart in <paramref name="saved"/>, the same instances.</summary>
    /// <param name="current">The findings of the document as it is now.</param>
    /// <param name="saved">The findings of the saved state.</param>
    public static IReadOnlyList<DocumentFinding> Introduced(IEnumerable<DocumentFinding> current, IEnumerable<DocumentFinding> saved)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(saved);

        Dictionary<Key, int> known = [];
        foreach (DocumentFinding finding in saved)
        {
            Key key = KeyOf(finding);
            known[key] = known.GetValueOrDefault(key) + 1;
        }

        List<DocumentFinding> introduced = [];
        foreach (DocumentFinding finding in current)
        {
            Key key = KeyOf(finding);
            if (known.GetValueOrDefault(key) is var left and > 0)
            {
                known[key] = left - 1;
            }
            else
            {
                introduced.Add(finding);
            }
        }

        return introduced;
    }

    private static Key KeyOf(DocumentFinding finding) => new(
        finding.Code ?? string.Empty,
        finding.IsError,
        finding.ObjectIndex,
        finding.SubIndex,
        finding.Path,
        finding.Key ?? string.Empty,
        LineNumber().Replace(finding.Message, "line"));

    [GeneratedRegex(@"\bline \d+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LineNumber();

    private readonly record struct Key(string Code, bool IsError, ushort? ObjectIndex, byte? SubIndex, string Path, string TextKey, string Message);
}

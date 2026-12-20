using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// Finds the objects and sub-objects a query ("go to index") stands for and puts the best match
/// first: an exact index, then indices that start with what was typed, then names.
/// </summary>
public static class ObjectEntrySearch
{
    /// <summary>
    /// The entries that match <paramref name="query"/>, best first; an object comes before its
    /// sub-objects. An empty query matches nothing.
    /// </summary>
    /// <param name="entries">Every object and sub-object of a document.</param>
    /// <param name="query">What was typed.</param>
    /// <param name="limit">The most entries to return.</param>
    public static IReadOnlyList<ObjectEntryViewModel> Find(IEnumerable<ObjectEntryViewModel> entries, ObjectQuery query, int limit)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(query);

        if (query.IsEmpty || limit <= 0)
        {
            return [];
        }

        return [.. entries
            .Select(e => (Entry: e, Rank: Rank(e, query)))
            .Where(m => m.Rank is not null)
            .OrderBy(m => m.Rank)
            .ThenBy(m => m.Entry.Index)
            .ThenBy(m => m.Entry.SubIndex ?? -1)
            .Take(limit)
            .Select(m => m.Entry)];
    }

    /// <summary>0 for an exact index, 1 for an index that starts with the input, 2 for a name; <see langword="null"/> for no match.</summary>
    private static int? Rank(ObjectEntryViewModel entry, ObjectQuery query)
    {
        if (query.IndexDigits is { } digits && (!query.HasSubIndex || entry.SubIndex == query.SubIndex))
        {
            if (entry.Index == query.Index)
            {
                return 0;
            }

            if (entry.IndexText[2..].StartsWith(digits, StringComparison.OrdinalIgnoreCase))
            {
                return 1;
            }
        }

        // A sub-index only addresses; it is never part of a name.
        return !query.HasSubIndex && entry.Name.Contains(query.Text, StringComparison.OrdinalIgnoreCase) ? 2 : null;
    }
}

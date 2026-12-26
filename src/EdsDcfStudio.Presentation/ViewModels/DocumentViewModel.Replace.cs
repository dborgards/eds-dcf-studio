namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>Replacing a text in names and values (docs/decisions/0047-copied-objects-and-replaced-texts.md).</content>
public sealed partial class DocumentViewModel
{
    // Every entry of the dictionary, whatever the filter shows, or the selected rows.
    internal IEnumerable<ObjectEntryViewModel> EntriesToReplaceIn(bool onlySelectedRows)
        => onlySelectedRows ? _entries.Where(SelectedRows.ToHashSet().Contains) : _entries;

    // One change of the history for all chosen places.
    internal void Replace(IReadOnlyList<ReplaceHitViewModel> hits, string find, string with)
    {
        // The file may be being overwritten from another tab.
        if (!History.IsEditable)
        {
            return;
        }

        (Action Apply, Action Revert)[] changes = [.. hits.Select(h => h.Entry.TextChange(h.Field, h.Value))];
        int count = changes.Length;
        History.Execute(new EditCommand(
            l => l.Format("Edit_Replace", find, with),
            () => Array.ForEach(changes, c => c.Apply()),
            () => Array.ForEach(changes, c => c.Revert()))
        {
            Entries = [.. hits.Select(h => h.Entry).Distinct()],
            Report = kind => kind == EditKind.Undo
                ? l => l.Format("Status_ReplaceUndone", count)
                : l => l.Format("Status_Replaced", count),
        });
    }
}

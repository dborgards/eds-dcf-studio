using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>
/// The rows selected in the table, and what can be done to all of them at once
/// (docs/decisions/0019-selected-rows-and-primary-entry.md).
/// </content>
public sealed partial class DocumentViewModel
{
    // Set while the rows are selected, so that the primary entry that goes with them does not replace them.
    private bool _selectingRows;

    private const string ParameterValueKeyword = "ParameterValue";

    /// <summary>
    /// The rows selected in the table or the tree, in its order. <see cref="SelectedEntry"/> is the
    /// primary one of them: the one selected last, which the source pane follows. After going to an
    /// entry it is the primary one alone. A row the view no longer shows is not selected.
    /// </summary>
    public IReadOnlyList<ObjectEntryViewModel> SelectedRows { get; private set; } = [];

    /// <summary>
    /// <see langword="true"/> while the rows and the nodes of the tree are put together again. A
    /// view that loses its selection meanwhile takes it from here once this is over.
    /// </summary>
    [ObservableProperty]
    public partial bool IsUpdatingEntries { get; private set; }

    /// <summary><see langword="true"/> while more than one row is selected.</summary>
    public bool HasMultiSelection => SelectedRows.Count > 1;

    /// <summary>The indexes of the selected objects; a selected sub-object stands for its object.</summary>
    public IReadOnlyList<ushort> SelectedIndexes
        => HasMultiSelection ? [.. SelectedRows.Select(r => r.Index).Distinct()]
            : SelectedEntry is { } entry ? [entry.Index] : [];

    /// <summary>Whether the details of <see cref="SelectedEntry"/> are shown: there is one, and it is not one of several.</summary>
    public bool ShowDetails => SelectedEntry is not null && !HasMultiSelection;

    /// <summary>Whether the findings of <see cref="SelectedEntry"/> are listed below its details.</summary>
    public bool ShowEntryFindings => HasSelectedEntryIssues && !HasMultiSelection;

    /// <summary>What the inspector shows and offers while several rows are selected.</summary>
    public MultiSelectionViewModel MultiSelection { get; }

    /// <summary>
    /// Selects rows of the table or the tree. Rows it does not show are left out, and nothing
    /// changes when none is left: the selection cannot be taken away here.
    /// </summary>
    /// <param name="rows">The rows to select.</param>
    /// <param name="primary">The one that becomes <see cref="SelectedEntry"/>; the last of the rows when omitted.</param>
    public void SelectRows(IEnumerable<ObjectEntryViewModel> rows, ObjectEntryViewModel? primary = null)
    {
        ArgumentNullException.ThrowIfNull(rows);

        ObjectEntryViewModel[] given = [.. rows];
        HashSet<ObjectEntryViewModel> wanted = [.. given];

        // Several rows hide the details and with them an open text box: what was typed is applied as
        // when the entry is left, and an invalid text is dropped rather than left to block out of sight.
        // This comes before the rows are looked up: the applied text may change what the table lists.
        if (wanted.Count > 1 && SelectedEntry is { IsEditing: true } editing && !editing.CommitEditing())
        {
            editing.CancelEditing();
        }

        MultiSelection.LeaveValue();

        ObjectEntryViewModel[] listed = [.. ShownRows().Where(wanted.Contains)];
        if (listed.Length == 0)
        {
            return;
        }

        ObjectEntryViewModel chosen = primary is not null && listed.Contains(primary)
            ? primary
            : given.Last(listed.Contains);
        Select(listed, chosen);
    }

    /// <summary>Adds a row to the selection or takes it out; the last one stays selected.</summary>
    public void ToggleRow(ObjectEntryViewModel row)
        => SelectRows(SelectedRows.Contains(row) ? SelectedRows.Where(r => r != row) : SelectedRows.Append(row), row);

    /// <summary>
    /// Selects what the tree shows from one row to another, both included; only the latter when the
    /// tree does not show the former.
    /// </summary>
    /// <param name="from">The row the selection starts at.</param>
    /// <param name="to">The row it goes to, which becomes <see cref="SelectedEntry"/>.</param>
    public void SelectTreeRange(ObjectEntryViewModel? from, ObjectEntryViewModel to)
    {
        List<ObjectEntryViewModel> open = OpenRows();
        int start = from is null ? -1 : open.IndexOf(from);
        int end = open.IndexOf(to);
        SelectRows(start < 0 || end < 0 ? [to] : open.GetRange(Math.Min(start, end), Math.Abs(end - start) + 1), to);
    }

    /// <summary>Selects everything the tree shows: nothing below an area or object that is folded.</summary>
    public void SelectWholeTree() => SelectRows(OpenRows(), SelectedEntry);

    /// <summary>The row the tree shows below or above another; <see langword="null"/> at the end.</summary>
    /// <param name="row">The row.</param>
    /// <param name="step">1 for the one below, -1 for the one above.</param>
    public ObjectEntryViewModel? TreeRowBeside(ObjectEntryViewModel row, int step)
    {
        List<ObjectEntryViewModel> open = OpenRows();
        return open.ElementAtOrDefault(open.IndexOf(row) + step);
    }

    // The entries in the order of the view in front; in the tree also those below a folded node.
    private IReadOnlyList<ObjectEntryViewModel> ShownRows()
        => IsTableView
            ? Rows
            : [.. TreeObjects(_ => true).SelectMany(o => o.Children.OfType<ObjectEntryViewModel>().Prepend(o))];

    // Those the tree shows without unfolding anything.
    private List<ObjectEntryViewModel> OpenRows()
        => [.. TreeObjects(area => area.IsExpanded)
            .SelectMany(o => o.IsExpanded ? o.Children.OfType<ObjectEntryViewModel>().Prepend(o) : [o])];

    private IEnumerable<ObjectEntryViewModel> TreeObjects(Func<ObjectAreaViewModel, bool> areas)
        => Areas.OfType<ObjectAreaViewModel>().Where(areas).SelectMany(a => a.Children.OfType<ObjectEntryViewModel>());

    /// <summary>Gives every selected row that has an access type of its own this one, as one change.</summary>
    /// <param name="keyword">One of <see cref="ObjectEntryViewModel.AccessChoices"/>.</param>
    public void SetAccessOfSelectedRows(string keyword)
    {
        ArgumentNullException.ThrowIfNull(keyword);

        if (ObjectEntryViewModel.AccessTypeOf(keyword) is { } type)
        {
            ChangeSelectedRows(
                "AccessType",
                "Edit_SetAccess",
                row => row.CanEditAccess && !string.Equals(row.Access, keyword, StringComparison.Ordinal),
                row => row.AccessChange(type));
        }
    }

    /// <summary>Switches the PDO mapping of every selected row that has it on or off, as one change.</summary>
    public void SetPdoMappingOfSelectedRows(bool value)
        => ChangeSelectedRows("PDOMapping", "Edit_SetPdoMapping", row => row.CanEditPdoMapping && row.PdoMapping != value, row => row.PdoMappingChange(value));

    /// <summary>Sets or clears one bit of <c>ObjFlags</c> of every selected row that can take it, as one change.</summary>
    /// <param name="bit">The bit; the others of each row stay as they are.</param>
    /// <param name="set">Whether the bit is set or cleared.</param>
    public void SetObjFlagOfSelectedRows(uint bit, bool set)
        => ChangeSelectedRows(
            ObjectDescriptions.ObjFlagsKeyword,
            "Edit_SetObjFlags",
            row => row.CanEditObjFlags && ObjectAttributes.IsSet(row.ObjFlags, bit) != set,
            row => row.ObjFlagChange(bit, set));

    /// <summary>
    /// Gives every selected row that can have a configured value this one, as one change;
    /// <see langword="null"/> removes it. Whether it fits their data types is for the caller to check.
    /// </summary>
    public void SetValueOfSelectedRows(string? value)
        => ChangeSelectedRows(
            ParameterValueKeyword,
            value is null ? "Edit_RemoveValue" : "Edit_SetValue",
            row => row.CanEditValue && !string.Equals(row.Value ?? string.Empty, value ?? string.Empty, StringComparison.Ordinal),
            row => row.ValueChange(value));

    /// <summary>
    /// Gives every selected row that can have it this configured value, default value or limit, as one
    /// change; <see langword="null"/> removes it. Whether it fits their data types is for the caller to check.
    /// </summary>
    /// <param name="field">The attribute.</param>
    /// <param name="value">The value.</param>
    public void SetTextOfSelectedRows(ObjectField field, string? value)
    {
        if (field == ObjectField.Value)
        {
            SetValueOfSelectedRows(value);
            return;
        }

        ChangeSelectedRows(
            ObjectFieldViewModel.KeywordOf(field),
            value is null ? "Edit_RemoveAttribute" : "Edit_SetAttribute",
            row => row.CanEdit(field) && !string.Equals(row.GetText(field) ?? string.Empty, value ?? string.Empty, StringComparison.Ordinal),
            row => row.TextChange(field, value));
    }

    /// <summary>Removes the low and the high limit of every selected row, as one change.</summary>
    public void RemoveLimitsOfSelectedRows()
    {
        ObjectField[] limits = [ObjectField.LowLimit, ObjectField.HighLimit];
        ChangeSelectedRows(
            string.Join(", ", limits.Select(ObjectFieldViewModel.KeywordOf)),
            "Edit_RemoveAttribute",
            row => ToRemove(row).Any(),
            row =>
            {
                (Action Apply, Action Revert)[] changes = [.. ToRemove(row).Select(limit => row.TextChange(limit, null))];
                return (() => Array.ForEach(changes, c => c.Apply()), () => Array.ForEach(changes, c => c.Revert()));
            });

        IEnumerable<ObjectField> ToRemove(ObjectEntryViewModel row) => limits.Where(l => row.CanEdit(l) && !string.IsNullOrEmpty(row.GetText(l)));
    }

    /// <summary>
    /// Gives every selected row that has a default value this as its configured value, as one change;
    /// <c>$NODEID</c> is evaluated. Rows without a default value stay as they are.
    /// </summary>
    public void SetValueOfSelectedRowsToDefault()
        => ChangeSelectedRows(
            ParameterValueKeyword,
            "Edit_ValueFromDefault",
            row => row.CanEditValue && row.ValueFromDefault is not null,
            row => row.ValueChange(row.ValueFromDefault));

    /// <summary>
    /// Multiplies the configured value of every selected row that has a number as one and adds an
    /// offset, as one change. Whether the results fit their data types is for the caller to check.
    /// </summary>
    public void ScaleValueOfSelectedRows(decimal factor, decimal offset)
        => ChangeSelectedRows(
            ParameterValueKeyword,
            "Edit_ScaleValue",
            row => row.CanEditValue && row.ScaledValue(factor, offset) is { Result.Value: { } value } && value != row.Value,
            row => row.ValueChange(row.ScaledValue(factor, offset)!.Result.Value));

    // One change of the history for all rows that can take it and are not as wanted already; none when there are none.
    private void ChangeSelectedRows(
        string keyword,
        string descriptionKey,
        Func<ObjectEntryViewModel, bool> differs,
        Func<ObjectEntryViewModel, (Action Apply, Action Revert)> change)
    {
        // Typed text is applied first; an invalid one stops the action, with its message.
        if (!History.IsEditable || !CommitBeforeOpeningAField())
        {
            return;
        }

        ObjectEntryViewModel[] rows = [.. SelectedRows.Where(differs)];
        if (rows.Length == 0)
        {
            return;
        }

        (Action Apply, Action Revert)[] changes = [.. rows.Select(change)];
        string address = rows[0].FullAddress;
        History.Execute(new EditCommand(
            l => rows.Length == 1 ? l.Format("Edit_Change", keyword, address) : l.Format(descriptionKey, rows.Length, keyword),
            () =>
            {
                foreach ((Action apply, _) in changes)
                {
                    apply();
                }
            },
            () =>
            {
                foreach ((_, Action revert) in changes)
                {
                    revert();
                }
            })
        {
            Entries = rows,
        });
    }

    // Undo and redo show where they happened: the changed rows are selected again.
    private void ShowChanged(IReadOnlyList<ObjectEntryViewModel> changed)
    {
        ObjectEntryViewModel first = changed.FirstOrDefault(IsInSight) ?? changed[0];
        if (GoTo(first))
        {
            SelectRows(changed, first);
        }
    }

    private void Select(IReadOnlyList<ObjectEntryViewModel> rows, ObjectEntryViewModel primary)
    {
        // The primary entry first, so that whoever hears of the rows finds it among them.
        IReadOnlyList<ObjectEntryViewModel> before = SelectedRows;
        SelectedRows = rows;
        _selectingRows = true;
        try
        {
            SelectedNode = primary;
            foreach (ObjectEntryViewModel row in IsTableView ? [] : rows)
            {
                Unfold(row);
            }
        }
        finally
        {
            _selectingRows = false;
        }

        RaiseSelectedRows(before);
    }

    private IReadOnlyList<ObjectEntryViewModel> PrimaryRow()
        => SelectedEntry is { } entry ? [entry] : [];

    private void SetSelectedRows(IReadOnlyList<ObjectEntryViewModel> rows)
    {
        if (rows.SequenceEqual(SelectedRows))
        {
            return;
        }

        IReadOnlyList<ObjectEntryViewModel> before = SelectedRows;
        SelectedRows = rows;
        RaiseSelectedRows(before);
    }

    // The table or tree was filtered, searched or sorted, has other entries, or one took the place
    // of the other: the rows that are still shown stay selected.
    private void KeepSelectedRows()
    {
        KeepSelectedRows([.. ShownRows().Where(SelectedRows.ToHashSet().Contains)]);
    }

    private void KeepSelectedRows(ObjectEntryViewModel[] kept)
    {
        if (kept.Length == 0)
        {
            SetSelectedRows(PrimaryRow());
        }
        else if (SelectedEntry is { } primary && kept.Contains(primary))
        {
            SetSelectedRows(kept);
        }
        else
        {
            Select(kept, kept[^1]);
        }
    }

    private void RaiseSelectedRows(IReadOnlyList<ObjectEntryViewModel> before)
    {
        if (before.SequenceEqual(SelectedRows))
        {
            return;
        }

        // Typed for the rows that were selected; it must not reach others.
        MultiSelection.Cancel();
        ReloadSelection();
        if (StructureForm is { IsForSeveral: true })
        {
            CloseStructureForm();
        }

        if (before.Count > 1 || HasMultiSelection)
        {
            foreach (ObjectEntryViewModel entry in before.Concat(SelectedRows).Distinct())
            {
                entry.RaiseStructureActions();
            }
        }

        OnPropertyChanged(nameof(SelectedRows));
        OnPropertyChanged(nameof(HasMultiSelection));
        OnPropertyChanged(nameof(ShowDetails));
        OnPropertyChanged(nameof(ShowEntryFindings));
        OnPropertyChanged(nameof(ShowReferences));
    }

    private bool IsOneOfSeveral(ObjectEntryViewModel entry) => HasMultiSelection && SelectedRows.Contains(entry);

    private string? SelectedAddressesFor(ObjectEntryViewModel entry)
        => IsOneOfSeveral(entry) ? string.Join(Environment.NewLine, SelectedRows.Select(r => r.FullAddress)) : null;

    // Whether the view in front shows the entry: the table lists it, or the tree has its object. The
    // one rule for what may be selected and what a command may change or remove.
    private bool IsInSight(ObjectEntryViewModel entry)
        => _byAddress.GetValueOrDefault((entry.Index, entry.SubIndex)) == entry
            && (IsTableView
                ? Rows.Contains(entry)
                : Areas.Any(a => a.Children.Contains(entry.Parent ?? entry)));

    partial void OnIsTableViewChanged(bool value)
    {
        FitPaneTo(value);
        KeepSelectedRows();
        if (SelectedEntry is { } entry && !IsInSight(entry))
        {
            SelectedNode = null;
        }

        // The tree may have been folded while the table was in front.
        foreach (ObjectEntryViewModel row in value ? [] : SelectedRows)
        {
            Unfold(row);
        }

        CloseStructureFormOutOfSight();
    }

    private void Unfold(ObjectEntryViewModel entry)
    {
        ObjectEntryViewModel top = entry.Parent ?? entry;
        foreach (ObjectAreaViewModel area in Areas.OfType<ObjectAreaViewModel>().Where(a => a.Children.Contains(top)))
        {
            area.IsExpanded = true;
        }

        if (entry.Parent is { } parent)
        {
            parent.IsExpanded = true;
        }
    }

    // A node the user folds in the tree takes what is below it out of sight, the selection included.
    private void OnNodeFolded(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (IsTableView || _refreshing || e.PropertyName != nameof(ObjectTreeNodeViewModel.IsExpanded)
            || sender is not ObjectTreeNodeViewModel { IsExpanded: false } folded)
        {
            return;
        }

        ObjectEntryViewModel[] kept = [.. SelectedRows.Where(r => !Hides(folded, r))];
        if (kept.Length == 0 && SelectedRows.Count > 0)
        {
            SelectedNode = null;
        }
        else if (kept.Length < SelectedRows.Count)
        {
            KeepSelectedRows(kept);
        }

        // A form that moves, copies or extends the folded-away entry would change what is not shown.
        if (FormSource is { } source && Hides(folded, source))
        {
            CloseStructureForm();
        }
    }

    private static bool Hides(ObjectTreeNodeViewModel folded, ObjectEntryViewModel entry)
        => ReferenceEquals(folded, entry.Parent) || (folded is ObjectAreaViewModel && folded.Children.Contains(entry.Parent ?? entry));
}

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
    /// The rows selected in the table, in its order. <see cref="SelectedEntry"/> is the primary one
    /// of them: the one selected last, which the source pane follows. In the tree, and after going
    /// to an entry, it is the primary one alone. A row the table no longer lists is not selected.
    /// </summary>
    public IReadOnlyList<ObjectEntryViewModel> SelectedRows { get; private set; } = [];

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
    /// Selects rows of the table. Rows the table does not list are left out, and nothing changes
    /// when none is left: the table cannot take the selection away. In the tree only the primary
    /// entry is selected.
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
        if (IsTableView && wanted.Count > 1 && SelectedEntry is { IsEditing: true } editing && !editing.CommitEditing())
        {
            editing.CancelEditing();
        }

        MultiSelection.LeaveValue();

        ObjectEntryViewModel[] listed = [.. Rows.Where(wanted.Contains)];
        if (listed.Length == 0)
        {
            return;
        }

        ObjectEntryViewModel chosen = primary is not null && listed.Contains(primary)
            ? primary
            : given.Last(listed.Contains);
        Select(IsTableView ? listed : [chosen], chosen);
    }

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
    /// Gives every selected row that has a default value this as its configured value, as one change;
    /// <c>$NODEID</c> is evaluated. Rows without a default value stay as they are.
    /// </summary>
    public void SetValueOfSelectedRowsToDefault()
        => ChangeSelectedRows(
            ParameterValueKeyword,
            "Edit_ValueFromDefault",
            row => row.CanEditValue && row.ValueFromDefault is not null,
            row => row.ValueChange(row.ValueFromDefault));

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
            l => rows.Length == 1 ? l.Format("Edit_Change", keyword, address) : l.Format(descriptionKey, rows.Length),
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
        ObjectEntryViewModel first = changed.FirstOrDefault(Rows.Contains) ?? changed[0];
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

    // The table was filtered, searched or sorted, or has other entries: the rows it still lists stay selected.
    private void KeepSelectedRows()
    {
        ObjectEntryViewModel[] kept = IsTableView ? [.. Rows.Where(SelectedRows.ToHashSet().Contains)] : [];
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
        MultiSelection.Value.Cancel();
        MultiSelection.Reload();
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
        if (SelectedEntry is { } entry)
        {
            if (!IsInSight(entry))
            {
                SelectedNode = null;
            }
            else if (!value)
            {
                // The tree may have been folded while the table was in front.
                Unfold(entry);
            }
        }

        SetSelectedRows(PrimaryRow());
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

        if (SelectedEntry is { } entry && Hides(folded, entry))
        {
            SelectedNode = null;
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

# ADR 0019 — Several selected rows, one primary entry

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-21 |
| Quality goals | Q1 Usability, Q2 Correctness |
| See also | [ADR 0006](0006-object-table-without-a-data-grid.md), [ADR 0016](0016-edit-history.md) |

## Context

The roadmap asks to set the access type or the PDO mapping of many objects at once. Until now a
document had one selection, `SelectedNode`, which the details pane, the source pane, the findings
and the commands all read.

## Decision

1. **The primary entry stays what it was.** `SelectedEntry` (and `SelectedRow`) is the entry
   selected last. Everything that shows or follows one entry reads it unchanged.
2. **`SelectedRows` is added for the table.** It contains the primary entry when it has more than
   one row. A selection made anywhere else (tree, go to index, finding, source line, undo of a
   single change) makes it the primary entry alone. Rows the table no longer lists leave it. The
   tree selects one entry.
3. **The view syncs in code** (`RowSelectionSync`), not by binding: a list that gets new rows drops
   its selection, which must not reach the view model, and the list's `SelectedItem` is the first
   selected row, not the last.
4. **One change, one command.** A change of several rows is one `EditCommand` that names them
   (`Entries`); undo and redo select them again. Which rows take it is the rule of the single
   editor (`CanEditFlags`); rows that have the value already are not part of the command, and
   without any there is none.
5. **Commands that need one entry are off** while several rows are selected (edit, remove,
   duplicate, move, add sub-object): acting on one of several would be a surprise. Copying the
   address copies all of them.

## Alternatives considered

| Option | Why not |
| --- | --- |
| Make the list of selected rows the only selection | Every consumer of one entry would have to choose one itself. |
| Let single-entry commands act on the primary entry | "Remove" with five rows selected that removes one reads as a fault. |
| Change the children of a selected ARRAY or RECORD with it | Changes rows the user did not select. |

## Consequences

- Multi-selection in the tree, and bulk changes of other attributes or of the structure, are open.

## Addendum (2026-12-22): nothing hidden is selected

The primary entry follows the same rule as the other rows. Until now it stayed selected when the
search or the filter took its row out of the table, so that the details kept showing it, and
"Remove" or the Delete key changed an entry the user could not see.

- `SelectedEntry` is always an entry the view in front shows, or none: the table lists its row; the
  tree has its object (the tree shows all sub-objects of an object it shows).
- What a search, a filter, an edit, a change from tree to table or folding a node hides is given up.
  The details show their empty state, and the entry does not come back selected when it is shown
  again. Among several rows the primary entry moves to one that is still listed.
- The rule is one test in the view model (`IsInSight`), which the selection, the structure commands
  and an open structure form ask.

Keeping the details and switching every change off was not chosen: the pane would need a state of
its own that explains why nothing works, and each new command would have to remember it.


## Addendum (2026-12-25): the configured value of several rows

In a DCF or XDC the card of the selected rows also holds the configured value (`ParameterValue`). It
can be set to one value for all rows, to the default value of each row, or removed.

- **One value the rows do not all take changes none of them.** Unlike the access type, a typed value is
  checked against the data type of each row. Setting it where it fits and leaving the rest would hide in
  a long selection which rows were left out; the message names them instead.
- **Rows that cannot have a value do not count as refusing it.** An ARRAY or RECORD with sub-objects is
  skipped, as for the access type, and the card says for how many rows the change is.
- **Limits and access warn, as for one entry.** Values outside `LowLimit` and `HighLimit`, and values of
  `ro` and `const` entries, are taken; the card names the rows.
- **The default value is taken as written, with `$NODEID` evaluated** as in a DCF created from an EDS
  ([ADR 0021](0021-dcf-derived-as-a-new-document.md)). A row whose value is the default already, also in
  another notation, is not part of the change.
- **The text box is one of the document's text boxes.** Saving, or selecting other rows, applies what was
  typed to the rows it was typed for. Where the rows change under it (a search, a filter), it is dropped.

## Addendum (2026-12-26): the tree, the structure, and calculating values

This replaces the parts of decisions 2 and 5 that kept the tree to one entry and the structure
commands to one row.

**The tree selects several entries**, with the same clicks and keys as the table, and the selection
survives the change between the two.

- `TreeSelectionSync` does for the tree what `RowSelectionSync` does for the table. `TreeView` finds
  the rows between two others through their controls; the tree creates only those in sight
  ([ADR 0031](0031-the-tree-creates-only-the-rows-in-sight.md)), so the view model says what lies between.
- A range has what the tree shows: nothing below a folded node. Folding a node takes what it hides out
  of the selection.
- `IsUpdatingEntries` says when the nodes are being put together again. What the tree reports then is
  not the user's selection.

**Remove, duplicate, move and rename work on all selected rows**, as one step of the history. Adding a
sub-object and expanding a compact object still need one entry. The rules are in `StructureBatch`:

- A sub-object whose object is selected too goes along with it.
- Copied and moved objects are given one new index, for the first of them; the others keep their
  distance. A block of objects stays a block, and moving 0x2000–0x200F by one works, because an index
  another one leaves counts as free. If one of the new indexes cannot be used, nothing is moved and the
  message names it.
- Where one object takes the address of another in the same move, a reference that does not follow names
  a different object afterwards. The card "References left behind" lists it like one to an empty address.
- Whether the entries of a moved object are a mapping, and follow, depends on the index it has in the
  end, not on which object moves first.
- Objects and sub-objects are not copied or moved together, and sub-objects move within one object
  only: there is no one number to ask for.
- Rows that cannot be removed, copied or moved (sub-index 0, the mandatory objects) are left out. The card and
  the form say so before the change.
- Names come from a pattern: `{name}` is the current name and `{n}` a number. The form shows the first
  results.
- Each step is prepared on the state the ones before it leave, by making them and taking them back.
  Free sub-indices and the references that follow depend on it.

**Configured values can be multiplied and added to.** The order is that of a migration rule
([ADR 0039](0039-dcf-migration.md)): times the factor, then plus the offset.

- The notation stays: 0x0A times 3 is 0x1E. Results for integer types are rounded, halves away from
  zero; the card shows the first results and names the rounded ones before anything changes. A migration
  leaves such a value open instead: there it is the file that decides, here a user who sees the result.
- `$NODEID` expressions, bit patterns of REAL values, BOOLEAN and texts are left alone, and the card
  says for how many rows the change is.
- As with a typed value, a result that one row cannot hold changes none, and one outside the limits is
  only a warning; the card names it before the change.

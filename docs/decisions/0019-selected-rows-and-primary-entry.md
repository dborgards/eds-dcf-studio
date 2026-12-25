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

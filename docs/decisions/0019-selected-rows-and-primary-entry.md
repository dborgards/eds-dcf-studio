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

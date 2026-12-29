# ADR 0031 — The tree creates only the rows in sight, and a file is shown before it is checked

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-22 |
| Quality goals | Q1 Usability |
| See also | [ADR 0006](0006-object-table-without-a-data-grid.md), [ADR 0007](0007-source-pane-as-a-line-list.md), [ADR 0018](0018-findings-follow-unsaved-changes.md) |

## Context

The budget is a file with 5 000 objects that is visible in under a second and scrolls smoothly
(QS-8). Measured for the first time with a generated EDS of that size (14 000 entries with the
sub-objects, 1.9 MB), it took 15.8 s from the open to the first picture. Three things took the time:

- Avalonia's `TreeView` does not virtualize: it creates a row for every object of an expanded area.
- Every entry had its ten editors for the details panel, although only a selected one shows them.
- The whole file was validated before anything of it was shown.

Avalonia's `VirtualizingStackPanel` inside the tree was tried. It estimates the length of the list
from the average height of the rows it has. One expanded object with many sub-objects shifts all
others, the arrow keys got stuck at the edge of the view, and a key took up to 0.8 s.

## Decision

1. The objects of an area are laid out by `ObjectTreePanel`, a virtualizing panel of our own. All
   rows are equally high, and an expanded object is as high as itself and its sub-objects, so every
   position is calculated and none is estimated. Rows exist for what is in sight and a few beyond
   it. The row with the keyboard focus stays.
2. `ObjectTreeView`, a `TreeView`, does what the original does by going through the rows: it brings
   the selected entry into sight, creates the neighbour before an arrow key moves there, and applies
   the keys that expand or collapse all to the objects rather than to their rows.
3. The editors of an entry are created when its details are asked for.
4. An opened file is shown first. Its first validation starts on another thread once the view has
   drawn, and "Checking…" stands where the number of findings will be. Whatever validates the
   document meanwhile (an edit, a changed setting, the report, the source or profile pane) counts instead, and
   the late result is dropped. All later validations stay as they were.

## Consequences

- The same file shows after 0.9 to 1.2 s as EDS or DCF and after 0.7 to 1.0 s as XDD or XDC, on a
  cloud machine with four cores; the findings follow 0.1 to 1.1 s later. In the tree a scroll step
  takes about 30 ms and an arrow key 20 to 30 ms.
- Code that needs the row of an entry asks `ObjectTreeView.Reveal`; looking for the container of an
  entry out of sight finds nothing.
- The row height is measured on one row and holds for all. A template that makes one row higher than
  the others breaks the calculation.
- Assistive technology sees the rows that exist, as with every virtualized list.
- Not improved: a change of an EDS of this size takes over a second and saving it about three,
  because the library makes and checks the whole text (`UpdateString`). That is for EdsDcfNet.

## Addendum, 2026-12-29: the check after an edit of a large file runs in the background

EdsDcfNet 1.24.1 makes `UpdateString` faster, and with it one edit of a file with 5 000 objects took
0.32 to 0.36 s. Nearly all of that was the text a save would write and its check, and the user
waited for it. This changes the last sentence of point 4:

- From 2 000 objects and sub-objects on, an edit is applied and shown at once. Text and check are
  made on another thread, "Checking…" stands where the number of findings is, and the findings, the
  source pane and the save notice follow. Until then they are those of before the edit.
- An edit made meanwhile starts the check again when the running one ends; several edits share one.
  A result, or an exception, of a model that changed while it was read is dropped.
  That includes a change that was only tried and taken back, which no edit tells of
  (`DeviceDocument.Trials`): to offer a quick fix, for a take-over, for a change of several objects.
- What needs the findings now (the report, opening the source or profile pane, showing a finding in
  the source, applying a quick fix)
  checks at once, as with a file that was just opened.
- Smaller files, new documents, and an XDD or XDC made from a new document that could not keep all
  its values are checked with the edit, as before. For the last, making the text changes the model
  for a moment (`XmlProjection`), which must not happen on another thread.

Measured like above, an edit holds the user up for 30 to 40 ms, and the findings follow about 0.3 s
after it. A garbage collection during the check still stops the interface for its duration.
Saving is not changed by this. Saving an XDD or XDC got faster by about a fifth, because the file is
no longer read again for values it could not keep when there are none.

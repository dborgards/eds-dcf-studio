# ADR 0006 — The object table is a virtualized list, sorted and filtered in the view model

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-20 |
| Quality goals | Q1 Usability, Q5 Maintainability |

## Context

Milestone M1 adds a table as an alternative to the object tree: one row per object and
sub-object, sortable columns, and a filter by access type, object type, area, PDO mapping and
configured value. The architecture documentation left the choice of control open (risk R7) and
leaned towards Avalonia's open `DataGrid`.

What the table has to do:

- show a few thousand rows without delay;
- sort by any column;
- obey the same search and filter as the tree, and share the tree's selection;
- keep its behaviour testable below the view, as the layering asks
  ([ADR 0005](0005-three-layer-structure.md)).

## Decision

1. **The rows are a virtualizing `ListBox`** whose item template lays the cells out on a grid;
   the header is a row of buttons on the same grid.
2. **Sorting and filtering are done by `DocumentViewModel`**: it exposes the rows in their final
   order, the column headers with their sort mark, and one `ObjectFilterViewModel` that narrows
   tree and table alike.
3. **Tree and table show the same entry objects**, created once per document, so the selection
   of one is the selection of the other.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **Avalonia `DataGrid`** (open, separate package) | Brings column resizing and reordering, which nobody has asked for yet. Its sorting and selection live in the control and its collection view: the behaviour would be tested through the view only, and the shared selection with the tree would need glue code. A further dependency with its own version line. |
| **`TreeDataGrid`** | Tree and table in one control, but its licence is not permissive. |
| **Filter per column, in the header** | Familiar from spreadsheets, but the filter must also work for the tree, which has no columns. One filter for both views is easier to understand than two. |

## Consequences

**Good**

- No new dependency; the table is about a hundred lines of XAML.
- Sorting, filtering and selection are covered by plain unit tests in the Presentation layer.
- A later move to another control replaces the view only.

**Bad**

- Columns have fixed proportions. Long names and values are cut off with an ellipsis; the
  inspector shows them in full.
- No multi-column sort, no column chooser.

Revisit when users ask to resize columns, or when M3 needs editing in place inside the table.

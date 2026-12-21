# ADR 0008 — The problems panel is one list of findings from two validators, computed once per validation

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-21 |
| Quality goals | Q1 Usability, Q5 Maintainability |

## Context

A file has two kinds of findings. The model validation (`CanOpenFile.Validate`) reports a path
(`ObjectDictionary.Objects[0x1018]`) and a message; the raw-text validator (`CanOpenIniValidator`,
EDS and DCF only) reports a line, a section and a key. Until M2 the first filled the findings bar
and the second the gutter of the source pane, computed when the pane was first shown. Milestone M2
asks for one problems panel — grouped, filtered, and linked to objects and to lines.

## Decision

1. **One list.** `DocumentViewModel.Validate` asks both validators and merges the results
   (`ProblemList.Merge`). A model finding is dropped when the raw text reports the same rule code at
   the same object, because the raw one has the line. Findings with different codes, or without one,
   are all kept: they are different statements even when they describe the same defect.
2. **The text is analysed once.** `SourceAnalysis` holds the text, its lines, the `SourceMap` and the
   raw findings. The panel and the source pane share it; the pane no longer validates on its own.
3. **Both kinds know object and line.** A raw finding gets its object from `SourceMap.TryGetObject`;
   a model finding gets the first line of its object from `SourceMap.TryGetLines`. Either can be
   followed to the tree, the table and the source.
4. **Grouping is a flat list of rows.** `ProblemList.Arrange` returns finding rows with a group
   header row before each group; one virtualizing `ListBox` shows both with two data templates,
   like the object table ([ADR 0006](0006-object-table-without-a-data-grid.md)). Headers are not
   focusable, so selection and F8 only ever meet findings.
5. **F8 follows what is shown.** `VisibleIssues` is the filtered list in display order without
   headers; stepping works on it. The summary and the group headers keep their recipes
   (`Func<ILocalizer, string>`) and are rendered again when the language changes.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **Two panels or tabs** (model, text) | The user cares about the file, not about which pass found a problem; filtering and F8 would have to know about both. |
| **Merging by message text** | Messages differ between the passes. Code and object are the only stable key; the rule is deliberately narrow. |
| **A grouped `ItemsControl` of expanders** | Needs its own virtualization; a flat list of light rows already handles a few thousand findings. |

## Consequences

**Good**

- One place to look, one order, one counter; the line of a finding is available without opening
  the source.
- Merging, filtering and grouping are pure functions, tested without a UI.

**Bad**

- Every validation reads, splits and maps the text of an EDS or DCF, also when the source pane is
  never shown (see the measurements in [ADR 0007](0007-source-pane-as-a-line-list.md)).
- A defect that both passes report under different codes appears twice.
- Saving a new document validates again, because the lines of the file differ from the preview.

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
   a model finding gets its line from `SourceMap.LineOf`: the first line of its object, in an XDD or XDC
   that of the value ([ADR 0007](0007-source-pane-as-a-line-list.md), point 6). Either can be
   followed to the tree, the table and the source.
4. **Grouping is a flat list of rows.** `ProblemList.Arrange` returns finding rows with a group
   header row before each group; one virtualizing `ListBox` shows both with two data templates,
   like the object table ([ADR 0006](0006-object-table-without-a-data-grid.md)). Headers are not
   focusable, so selection and F8 only ever meet findings.
5. **F8 follows what is shown.** `VisibleIssues` is the filtered list in display order without
   headers; stepping works on it. The summary and the group headers keep their recipes
   (`Func<ILocalizer, string>`) and are rendered again when the language changes.

6. **Profile findings and reader diagnostics join the raw findings (amendment, M2 block 4).**
   `ValidateSource` takes `SourceValidationOptions` (check the device profile; include the reader's
   diagnostics), both on by default in the application and switched in its settings. The base rules
   keep only findings with a line, because the model validation reports the same facts without one.
   Findings of the profile rules (`PRFnnn`) and the reader's diagnostics (`INVALID_NODE_ID`,
   `INI_…`, `LIB001`, `LIB002`) have no counterpart in the model validation, so they are kept with
   or without a line. The exception is `PRF004` for a profile the library has no rules for ("no
   implemented rule set" — also for profile 0): it says nothing about the file, and the panel's
   profile chip conveys it. For a profile it does check, `PRF004` names what could not be checked
   in this file, and stays. `FindingOrigins`
   tells the origin from the code (`Model`, `Text`, `Profile`, `Reader`); the finding card shows it.
   A reader diagnostic and a base rule may name the same defect under different codes
   (`INI003` and `INI_DUPLICATE_KEY`); by the rule in 1 both stay.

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

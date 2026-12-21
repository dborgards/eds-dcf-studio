# ADR 0010 — One validation path for a document and a folder; the folder summary is a page

| | |
| --- | --- |
| Status | Accepted; point 3 superseded in part by [ADR 0011](0011-one-active-view.md) |
| Date | 2026-12-21 |
| Quality goals | Q1 Usability, Q5 Maintainability |

## Context

Milestone M2's last item asks to validate a folder of device descriptions and get one summary. A
document tab gets its findings in `DocumentViewModel.Validate`: the model validation, the analysis of
the file's text (lines, map, raw-text validator with the user's options) and the merge of both
([ADR 0008](0008-problems-panel-one-list.md)). The merge and the conversion of a finding into a
location and a line lived in Presentation (`ProblemList.Merge`, `ValidationIssueViewModel`), tied
to view-model types. A folder scan that copied those rules would drift from the tab: the same file
would show other findings in the two places, which is the one thing a summary must never do.

## Decision

1. **The path moves to Core and is shared.** `DocumentFinding` is a plain record of one merged finding
   (severity, rule code, message, object, line, section and key, origin, location).
   `DocumentFindings.Merge` is the merge rule of ADR 0008. `DocumentAnalysis` is what was
   `SourceAnalysis` (text, lines, map, raw findings, declared profile). `DocumentChecker.Check`
   runs model validation, analysis and merge; `DocumentChecker.CreateReport` and
   `ValidationReport.Create` turn the result into the report of a single file. In Presentation
   `ProblemList.Merge`, `SourceAnalysis` and `ValidationIssueViewModel` stay as their public
   surface and delegate; `DocumentViewModel.Validate` and `CreateReport` call the Core path. A test
   compares the findings of a folder row with those of a `DocumentViewModel` for the same file,
   with the profile check and the reader diagnostics on and off.
2. **The scan is a Core class.** `FolderValidator` lists lazily and without following links to
   folders (a link is counted as a skipped folder, so it cannot make a scan endless); folders that
   may not be read are counted and skipped; files are sorted ordinal by relative path with `/`, so the
   order is the same on every platform. Files are validated one after the other on the thread pool
   and handed over as an `IAsyncEnumerable`; cancelling ends the sequence, and what was received is
   what was found. A file that cannot be read is a result with a reason, not an exception: the
   library's own failures and — with a filter and a stated reason — anything else a parser may
   throw at an arbitrary file.
3. **The summary is a page, like New.** It has no tab and covers the document in front;
   `MainWindowViewModel` holds at most one `FolderSummaryViewModel`, and choosing a tab or opening a
   row leaves the page without discarding it. Closing the page discards the summary and stops a
   run that is still going. An activity rail waits for a second view
   ([roadmap](../ROADMAP.md)); when it exists, the page becomes an entry of it.
   *Superseded in part by [ADR 0011](0011-one-active-view.md): the summary is now the folder
   validation view of the rail, not a page that covers a document; closing it leaves the view in
   front, with its empty state.*
4. **Reports for a folder reuse the single-file building blocks.** `FolderReport` is a plain model
   in Core, rendered by four writers that call the single-file writers' table, JSON-part and SARIF
   rule/result functions. The shapes are in [reports.md](../reports.md#folder-reports): one SARIF run
   with `originalUriBaseIds` and relative, percent-encoded artifact URIs; a JSON document that
   embeds the single-file shape per file. The export refuses an open document and any device
   file the run read, like ADR 0009 prescribes for a single report.
5. **Nothing is written but the report.** The scan only reads; the application still writes no
   device description it did not create.

## Alternatives considered

| Option | Why not |
| --- | --- |
| Open every file as a hidden `DocumentViewModel` and read its issues | Builds trees, tables and sources for thousands of files; memory and time out of proportion, and it would invite opening them as tabs. |
| Copy the merge into the folder scan | Two implementations of one rule drift apart. |
| Parallel validation | Order and cancellation get harder; a sequential scan on one pool thread already keeps the UI free. Can be added behind the same `IAsyncEnumerable`. |
| A tab for the summary | A tab is a document with a file; the summary is neither. A page like New fits until the rail exists. |
| Follow links, guarding against cycles by real path | More code for little gain; a folder reached through a link can be validated by choosing it. |

## Consequences

**Good**

- A file shows the same findings in a tab and in the summary, by construction and by test.
- The scan, the merge and the report writers are tested without a UI.
- The page needs no new platform service except a folder dialog.

**Bad**

- The folder page has no tab, so it is reached again through the palette or the Go menu after a row was
  opened; discoverability is modest until the activity rail.
- The scan is sequential; a very large folder takes the sum of its files' time.
- A report is rendered from results kept in memory (every finding of every file) — fine for thousands
  of files, not designed for millions.
- The options of the run are those at its start; changing them afterwards asks for "Validate again".

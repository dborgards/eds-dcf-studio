# ADR 0009 — A report is a plain model with four pure writers; it is English and never a device file

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-21 |
| Quality goals | Q1 Usability, Q5 Maintainability |

## Context

Milestone M2 asks to export the findings: HTML and Markdown for people, SARIF and JSON for
pipelines. The findings live in view models (`ValidationIssueViewModel`) that carry localized
texts and are built for a list, and the application's rule is that it writes only documents it
created itself (`DeviceDocument.IsNew`) until M3's round-trip corpus exists.

## Decision

1. **A plain model in Core.** `ValidationReport` (facts, tool, time, findings) and `ReportFinding`
   have no culture and no UI type. The time is a parameter, not a clock reading. The view model
   converts its findings (`DocumentViewModel.CreateReport`); nothing else in the report depends on
   the UI.
2. **Four static writers**, one for each format, each a function from the model to a string, in
   Core and tested there. `ReportFormats.Render` picks one; `ReportFormats.TryFromPath` maps the
   extension (`.html`, `.md`, `.sarif`, `.json`) to a format. SARIF and JSON are written with
   `Utf8JsonWriter`, as the application avoids reflection-based serialization.
3. **The file extension chooses the format.** One save dialog offers the four types; the path that
   comes back decides. A path with another extension is refused rather than guessed.
4. **English, not localized.** Reports are artefacts for pipelines and bug trackers, and the
   library's messages are English. Only the dialog and the status line follow the interface language.
5. **A report is not a device description.** Exporting is allowed although the application writes
   no opened file: it creates a new file of another kind. The command refuses any path that is an
   open document, and always writes to a path the user chose in the save dialog.
6. **All findings, not the filtered ones.** A report is the state of the file, not of the panel.
7. **`\n` line endings, UTF-8 without a byte order mark.** Identical output on every platform, so
   reports can be compared and committed.

## Alternatives considered

| Option | Why not |
| --- | --- |
| Serialize the view models | They are localized and carry UI state; the report would change with the language and the filter. |
| `System.Text.Json` source generation for the JSON shape | The SARIF log is a deep, mostly fixed document; a hand-written writer is shorter than the types a context needs, and both formats then work the same way. |
| One format per menu entry | Four entries in three places for one verb; the dialog's file types do the same with one. |
| Localized reports | The same file would differ between machines and be useless to compare or to feed to a tool. |

## Consequences

**Good**

- The formats are tested without a UI, with fixed input, and the output is the same on every platform.
- A new format is one writer and one entry in `ReportFormats`.

**Bad**

- The JSON shape and the SARIF mapping are contracts ([reports.md](../reports.md)); changing them
  needs a `schemaVersion` bump or care.
- The HTML page has its own small stylesheet that does not share the application's brushes.
- The refusal of open device files compares paths; a second name for the same file (a link) is not detected.

## Addendum, 2026-12-21: where a report may be written

A report is refused when its path leads to an open device description, or to one the folder
validation read: symbolic links, relative segments and, where the file system ignores it, case are
resolved before comparing (`FilePaths`). It is written to a temporary file in the target's folder
and renamed to the target, so a symbolic link at that path is replaced by the report and never
followed, and a hard link, which no path reveals, leaves the other name's content alone.

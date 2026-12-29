# ADR 0018 — Findings and the source pane follow unsaved changes

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-21 |
| Quality goals | Q2 Correctness, Q1 Usability |
| See also | [ADR 0008](0008-problems-panel-one-list.md), [ADR 0015](0015-lossless-save-through-updatestring.md), [ADR 0016](0016-edit-history.md) |

## Context

After an edit of an opened EDS or DCF the model findings described the model, but the findings of
the raw text, the line numbers and the source pane still described the file on disk. A change that
made the file invalid could show only after it was saved. The roadmap asks for it to be shown
before.

## Decision

1. **The pending text.** `IDeviceDocumentService.GetPendingText` gives the text a save would write:
   `UpdateString` on the text that was read, or, for a new document, what the library renders. It
   leaves out the modification date and time a save records, which would otherwise differ on every
   call. A refusal of the library, and a character the file's encoding cannot hold, come back as
   part of the result, not as an exception.
2. **While an opened document has unsaved changes** (the history says modified), the text
   validation, the section map, the line numbers and the source pane use the pending text; the pane
   is labelled a preview, as for a new document. After a save, or an undo back to the saved state,
   it shows the file again. The text is produced once for each change, not for each keystroke or
   validation.
3. **New since the last save.** The findings of the last check without changes (at the open and
   after each save) are the saved state. When they cannot be, because the file was saved while the
   user went on editing, or because the validation options or the project rules differ from then,
   the saved text is read and checked again (`ReadSavedState`). A current finding is *new* when no
   saved finding has the same rule code, severity, object index, sub-index, path (the object's, or
   section and key of the text), key of the text, and message with "line N" read as "line"
   (`FindingChanges`). Each saved finding stands for one current finding. The panel marks a new
   finding in the list and on its card and counts them in its summary. A new document has no saved
   state and no marks.
4. **Cannot be saved.** When the text cannot be produced or encoded, a notice at the top of the
   Problems panel says so with the reason. Where there is no text, the pane and the raw-text
   findings keep the last one that could be produced, and the pane says that it is behind.
5. **The user decides.** Save is neither blocked nor confirmed.
6. **Reports.** The report of an open document lists what the panel shows, so for a modified
   document its findings and line numbers are those of the pending text, not of the file it names.
   The report does not say that the document has unsaved changes and does not mark new findings;
   that needs a field in the report model and all four writers, and is open. Folder validation
   reads the files on disk, as before.

## Consequences

- One edit costs one `UpdateString` more than before. It reads the original text and writes the
  model, so its cost grows with the file. Measured for one edit and its validation: about 2 ms for
  the test files; about 110 ms, up from about 45 ms, for a generated EDS of 2000 objects
  (238 KB). There is no background work; a much larger file would feel it. (Changed for large files
  by the addendum to [ADR 0031](0031-the-tree-creates-only-the-rows-in-sight.md).)
- The pending text and the saved file differ in the modification date and time. A file without
  those lines gets them on save, which can move later lines; the save checks the file again.
- Findings are matched by what they say. A finding whose message names a changed value, or whose
  object was moved, counts as new.
- The project rules are recognised by their file, status, exclusion and changed severities.

## Alternatives considered

| Option | Why not |
| --- | --- |
| Keep the pane on the file and validate the pending text only | Line numbers of findings would point into a text that is not shown. |
| Block Save, or ask, when a new finding appears | The studio cannot tell an intended intermediate state from a mistake; the roadmap asks to show it. |
| Compare only the number of findings | One finding replaced by another would go unnoticed. |
| Keep the saved findings only, never read the saved text again | Changing a validation option would mark old findings as new. |

## Addendum, 2026-12-22: a configured value outside the limits is warned about as it is typed

A new `ParameterValue` outside the entry's `LowLimit`/`HighLimit` was at first refused in its text
box, like text the data type does not allow ([ADR 0016](0016-edit-history.md), point 6). By the
owner's decision of 2026-12-22 it is a warning instead: the user decides, and a save is never
blocked. The value is taken as one undo step and saved as typed; the line under the field that names
the range turns into a warning, and the re-run validation reports the finding (VAL004). Text that is
no value of the data type is still refused.

- A default value or a limit that makes the two disagree is still taken and shown as a new finding,
  a limit that leaves the configured value outside included (VAL004). Which of them is wrong is not
  known, and Save stays unblocked.
- A value the file already has outside the limits is warned about in the same way; it never blocks
  the text box or a save.
- The values are read as EdsDcfNet reads them for VAL004. A limit that cannot be evaluated (no
  number, a `$NODEID` formula without node-ID, a REAL bit pattern) is not applied, and reversed
  limits (VAL002) are not applied at all.
- A value on a `ro` or `const` entry is not refused: neither EdsDcfNet nor the studio calls such a
  file invalid. The field shows a hint.

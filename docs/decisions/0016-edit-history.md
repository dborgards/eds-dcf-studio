# ADR 0016 — Edits are commands on a history per document

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-21 |
| Quality goals | Q2 Correctness, Q1 Usability |
| See also | [ADR 0003](0003-edsdcfnet-as-domain-model.md), [ADR 0015](0015-lossless-save-through-updatestring.md) |

## Context

M3 lets the user change values in an opened EDS or DCF and save them back without losing
anything the file said ([ADR 0015](0015-lossless-save-through-updatestring.md)). That needs three
things that touch several files: a way to take any change back, a reliable answer to "does this
document have unsaved changes?", and an input path that cannot put a value into the model that the
data type does not allow. The model is EdsDcfNet's, and it is changed in place
([ADR 0003](0003-edsdcfnet-as-domain-model.md)): there is no copy of it to diff against.

## Decision

1. **Every edit is an `EditCommand`** — apply, revert, a description recipe
   (`Func<ILocalizer, string>`, so "Change DefaultValue of 0x1017" follows the language) and the
   entry it belongs to. A command touches the model only. The commands capture the previous value
   when they are created, so a revert restores exactly what was there (`null` stays `null`).
2. **One `EditHistory` per document**, in Presentation, with a stack for undo and one for redo,
   unlimited within a session. It lives in Presentation, not Core, because its commands refer to view
   models and localized text; the pure part — what may be typed — is in Core (`ValueInput`).
3. **"Modified" is a position, not a flag.** The history remembers the position at the last save
   (or at opening). `IsModified` is "the position differs". Undoing back to the saved state is not a
   modification; a new change after undoing past it makes the saved state unreachable (it stays
   modified for good). The save takes an `EditPoint` (position and the command that leads to it)
   *before* it calls the service and marks that point clean afterwards, so edits made while the
   file is written stay modified; a point that no longer exists leaves the document modified.
   A new document stays "new" (its own mark and its own question); being new and being modified are
   separate facts, and `HasUnsavedChanges` is their union.
4. **After every apply, undo and redo** the document view model reads the entry again from the
   model and validates the document again through the same path as after loading
   (`DocumentChecker`), so findings, marks and counts cannot disagree with the model. The table is
   sorted and filtered again when a sort column or filter depends on what changed; the filter's
   offer of access types follows the entries. Undo and redo select the object the change was made on.
   Re-validation per edit is acceptable: it is the same work as the manual "Validate".
5. **What is shown of the file stays the file.** The source pane of an opened document keeps the text
   on disk (and says so while there are unsaved changes) until the file is saved and the returned
   document replaces it; the raw-text findings and their line numbers belong to that text. A new
   document's pane is a preview that follows every change.
   *Replaced by [ADR 0018](0018-findings-follow-unsaved-changes.md): an opened document with unsaved
   changes now shows, and is checked against, the text a save would write.*
6. **Input knows the data type** (`ValueInput`): integers in decimal, `0x` hexadecimal and octal with
   a leading `0`, `$NODEID…` expressions, the range of the type; REAL literals; any single line for
   strings and other types; an empty text removes an optional value; the name cannot be empty. The
   text is stored **as typed, trimmed** — never re-spelled — because the file's spelling is the
   user's.
7. **Read-only means no history.** An opened XDD or XDC cannot be saved ([ADR 0015](0015-lossless-save-through-updatestring.md)),
   so editing it would only create changes that cannot leave the program: its history is not
   editable, entries are read-only, and the details panel says why. A new document saved as XDD
   becomes such a document.
8. **A text box keeps its own undo.** Undo and redo go to the focused text box first (the window
   sets a hook; the view model knows no controls), so typing in the search box, the palette or the
   edit box is never undone as a document change. The palette runs the document's undo directly.
9. **Closing asks for every document with unsaved changes** — new or modified — through the
   existing `IConfirmationService`, for a tab and for the window; one "no" keeps everything.

## Alternatives considered

| Option | Why not |
| --- | --- |
| A dirty flag set on edit, cleared on save | Cannot tell that undo returned to the saved state; marks documents modified that are not. |
| Snapshot the model (clone) for each edit | EdsDcfNet's model has no clone; the cost and the risk of a lossy copy are higher than a pair of setters. |
| Re-render the source pane from the model after each edit | The pane would show text the file does not have, and its line numbers and findings would no longer match the file. |
| Normalise typed numbers (`0x10` → `16`) | Changes the spelling of a value the user wrote; `UpdateString` would write more than the edit. |
| Allow editing XDD/XDC and fail at save | The user loses work at the last step. |

## Consequences

- Structure edits (M3 1.2: add, remove, move objects) are further commands on the same history.
- `AccessType` is set through the model's property, which marks it as explicit; a test saves a file
  whose object has no `AccessType` after a choice and an undo and finds it byte for byte unchanged.
- The history is lost when the document is closed; a modified file that is still open at the end of
  the session comes back from disk (what it was when last saved).
- Editing never stamps `ModificationDate` or the revision; what a save maintains is in the addenda
  of [ADR 0015](0015-lossless-save-through-updatestring.md).

## Addendum, 2026-12-21: edits while a file is written

Editing is not blocked while a save is in flight, in any format; what is changed then is not in
the file and stays unsaved. A first save as XDD would turn the new document into an opened,
read-only one (point 7) and strand such a change. So when something was changed, or typed and not
applied, while it was written, the document does not move to the file: it stays the new, editable
document, the status line says the file is behind, and the next save asks for a place again and
writes it with the writer.

## Addendum: an editor only where a save writes the change in place

Whether an attribute is offered depends on what `UpdateString` of EdsDcfNet writes for it, not
only on the model taking it. The sub-objects of an object stored with `CompactSubObj` have no
sections of their own: a changed `ObjFlags` would write one out for the sub-object, so the flags are
not offered there. A `Denotation` has its line in `[xxxxDenotation]`, except for sub-index 0 and FFh,
which are not in that list. `Denotation`, `UploadFile` and `DownloadFile` are keys of a DCF only; in
an EDS the library keeps them as unknown entries, so they are neither shown nor changed there.

The object type decides which keys a save writes, for an object and a sub-object, in EDS and DCF.
What is not written (the line in the file stays as it was, and a missing one is not added; a change
from a type that writes the key takes the line out):

| Object type | Not written |
|---|---|
| NULL, DEFTYPE, VAR | nothing |
| DOMAIN | `LowLimit`, `HighLimit`, `PDOMapping` |
| DEFSTRUCT, ARRAY, RECORD, with or without sub-objects | `AccessType`, `DefaultValue`, `LowLimit`, `HighLimit`, `PDOMapping`, `DataType` |

These editors are not offered there (`ObjectAttributes.CanEdit`); a value the file has shows
read-only, access type and PDO mapping as chips, and several selected rows leave such a row out and
say so. `ParameterName`, `ObjFlags` and, in a DCF, `ParameterValue` are written for every object
type.

One change of a type is affected too and is not offered: for an ARRAY that states a `DataType` of
its own, another data type would be written to its elements while the line of the ARRAY stays, and
the file, read again, would show the old type at the ARRAY, so its element type has no editor.

An ARRAY or RECORD with a `DefaultValue`, `LowLimit` or `HighLimit` in its own section is offered
as a VAR; the save takes the lines out. Undoing that after the save does not bring them back into
the file, as an ARRAY or RECORD does not write them: the model, and so the details panel, shows them
until the file is opened again.

Where neither the old nor the new object at an index writes such a key, the line stays and the new
object would be read with it. So after an object with such lines is removed or moved away, its index
is not taken for an ARRAY, RECORD or (for the limits) DOMAIN until the document is saved
(`StructureInput`, `IndexProblem.KeepsValues`). `SaveRetypingOwnValuesTests` notices when the
library changes.

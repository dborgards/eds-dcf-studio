# ADR 0024 — A difference is taken over only when the file would keep it

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-22 |
| Quality goals | Q1 Usability, Q2 Correctness |
| See also | [ADR 0016](0016-edit-history.md), [ADR 0017](0017-object-lists-and-structure-changes.md), [ADR 0023](0023-comparison-by-meaning.md) |

## Context

The comparison shows what differs; the next step is to bring one file into line with the other
without typing it again. The model takes any value, but EdsDcfNet does not write every attribute
for every object type, a compact array has no sections for its elements, and a DCF has keys an EDS
has not. A change that disappears with the next save would be worse than none.

## Decision

1. **In either direction, and only what the row shows.** An object, sub-object or other section that
   is on one side only is added or removed; a changed one gets the attributes that differ. The
   filter decides which attributes those are: with descriptive text hidden, a name stays as it is.
2. **Every take-over is tried first.** The change is made on the model, the text a save would write
   is made and read again, and the object is compared with the model. When they differ in something
   a save kept before, the change is taken back and refused with a message. There is no list of what
   the library can and cannot write to keep up to date.
3. **It is an edit like any other** (ADR 0016): in the history of the document that changes, marked
   as unsaved, saved by the user. A side that is only a file is opened as a document first; no file is
   written. An opened XDD or XDC can give, but not take, because it is read-only.
4. **Undo and Redo work in the comparison**, for what was taken over there and only while it is the
   document's last change. Other edits of a document that does not show are left alone.
5. **Between a device type and a configuration**, an added object gets the configured value the node
   would have (the default, with `$NODEID` evaluated); in the other direction configured values and
   the other keys of a configuration are left out. A configured value has no place in the device type,
   so that difference is offered in one direction only.
6. **A different object type takes the whole object over**, because its sub-objects and attributes
   belong to the type.

7. **Other sections are changed in the text the library writes** for the document, which is read
   again; the section's part of the new model then takes the place of the old one. No key has to be
   known for that, and the lossless save still changes only the lines that differ. `FileName` stays:
   it names the file it is in. `[DeviceComissioning]` is not offered, because it says which node the
   file is for, and neither are modules and tools, which span several sections.
8. **Several rows are one change:** the chosen ones, or all the filter shows. They are tried together
   and, when a save would not keep them all, in smaller groups down to a single row, so that a row is
   left out only for a reason of its own. The status line counts what is left out, the rest is taken
   over, and one Undo takes all of it back.

## Alternatives considered

| Option | Why not |
| --- | --- |
| Rules for what can be taken over | The editors have such rules (`ObjectAttributes`), one for each field; here any attribute can come up in any object type, and a rule that is missing loses data silently. |
| Copy the text of the section | Would keep the spelling, but not between formats, and leaves lists, `SubNumber` and sub-index 0 behind. |
| Take over straight into the file | No undo, no findings, and the lossless save would have a second way in. |
| Several rows as several edits | Undo would have to be pressed once for each, and every one would write and read the document again. |

## Consequences

- A test takes over every difference the comparison offers between the test files, in pairs of all
  four formats, and takes them all back.
- A take-over writes and reads the document again, once for several rows as long as all of them are
  kept; for very large files the click takes noticeably longer than a plain edit.

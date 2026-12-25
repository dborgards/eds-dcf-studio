# ADR 0020 — A quick fix only where one repair is obvious, and only after it was tried

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-21 |
| Quality goals | Q2 Correctness, Q1 Usability |
| See also | [ADR 0014](0014-plain-language-rule-texts.md), [ADR 0016](0016-edit-history.md), [ADR 0017](0017-object-lists-and-structure-changes.md), [ADR 0018](0018-findings-follow-unsaved-changes.md) |

## Context

The roadmap asks for quick fixes from the Problems panel for findings with one obvious repair.
Many findings can be silenced in more than one way, and only someone who knows the device can
tell which is right. And a change of the model is not always a change of the text: `UpdateString`
writes the difference between what the library writes for the model as it was read and for the
model as it is now. What the text says and the model does not carry, the library leaves alone.

## Decision

1. **The bar.** A fix is offered only when there is exactly one sensible outcome and no
   information has to be invented: no name, no default value, no data type, and nothing the file
   says about the device is thrown away on a guess.
2. **The catalogue is in Core** (`Core.Validation.QuickFixes`): for a finding of the raw-text
   validator with a rule code, at most one `QuickFix` — what it does, the values it writes and a
   `StructureChange` that makes it and takes it back. Model findings without a code offer none.
   Nothing matches on the message text.
3. **A fix is offered only after it was tried.** It is made on the model, the text a save would
   write is produced and checked, and it is taken back. When that text cannot be written, or still
   has a finding of the same rule about the same thing, there is no fix.
4. **The trial runs when the finding's card or its menu is shown**, not for every row of the
   panel: it costs about as much as one edit.
5. **Applying is one command of the history** with the fix's label as its text. It follows the
   rules of the other changes: typed text is applied first and invalid text stops it, an open
   form closes, a document that cannot be changed offers nothing, and the object concerned is selected. The
   fix is sought again after the typed text was applied.
6. **The label says what is written**, with the values ("Set SubNumber of 0x1018 to 3").

## The fixes

| Rule | Fix | Only when |
| --- | --- | --- |
| OBJ006 | Set `SubNumber` to the number of sub-index sections | ARRAY or RECORD, not compact, every sub-object section read, a number above 0 is stated. A number **above** the sections only if sub-index 0 names the highest described sub-index; else descriptions may be missing |
| OBJ007 | Set sub-index 0 (`DefaultValue`, in a DCF `ParameterValue`) to the highest sub-index, in the spelling it had | The value is **below** a described sub-index |
| FRM002 | Write `number+$NODEID` as `$NODEID+number` | A plain addition of one integer |
| LST004 | Keep one entry of an object listed more than once | One list names it, or the list its index belongs in does and `[MandatoryObjects]` does not name it too (that list may hold any object) |
| LST007, LST005 | Move the entry to the list the index belongs in | The object exists and is listed once |

## Rejected candidates

| Finding | Why no fix |
| --- | --- |
| VAL003, VAL004 (value outside limits), VAL002 (limits reversed) | Which of the values is wrong is not known. |
| VAL006 (limits on a non-numeric type) | The limits or the data type may be wrong; removing limits throws information away. |
| OBJ007, value above the highest sub-index, or no sub-index 0 | A description may be missing; a sub-index 0 would have to be invented. |
| OBJ006, `SubNumber` absent, `0`, unreadable or on a VAR | The library writes a count of its own or none, so the change never reaches the text. |
| OBJ006, compact object | Compact storage is not touched ([ADR 0017](0017-object-lists-and-structure-changes.md)). |
| LST001, LST006, `INI_OBJECT_LIST_COUNT_MISMATCH` | The model has no count or list position; the library does not rewrite them on their own. |
| LST002 (listed, not described) | Remove the entry or describe the object: two outcomes. |
| LST003, `INI_UNLISTED_OBJECT_SECTION` | The reader does not load the object, so the model lacks it. |
| MND001–MND005, DCF001, DCF002, STD001 | Entries, objects or types would have to be chosen or invented, or a deviation may be the device's. |
| OBJ001–OBJ005, OBJ010, VAL001, UNKNOWN_ACCESS_TYPE_TOKEN and other reader diagnostics of unreadable values | The right value would have to be guessed. |
| OBJ009 (`PDOMapping` not 0 or 1) | Whether the object may be mapped is not known. |
| PDO001–PDO005, `PDOMapping` of a mapped object | The mapping or the object may be wrong. |
| COB001–COB003 (CAN-ID too long, restricted or used twice) | Which CAN-ID is meant, and which of two objects keeps it, is not known. |
| `INI_OBJECT_KEY_NOT_SUPPORTED` | The reader reads and does not write the key; the model cannot remove it. |
| `INI_OBJ_FLAGS_RESERVED_BITS` | Where the bits come from is not known. |
| VAL005, VAL007, FRM005 | Octal or decimal, bit pattern or number, subtraction: the intention is not known. |
| OBJ011, INI001–INI004, DCF003 | Text that the model does not carry, or two versions of a section of which one must be chosen. |
| Access type in another letter case, blanks around a name | Not reported; the reader accepts both. |

## Alternatives considered

| Option | Why not |
| --- | --- |
| Repair the text directly | A second way of writing files beside `UpdateString` ([ADR 0015](0015-lossless-save-through-updatestring.md)). |
| Offer on preconditions alone, without a trial | What the library writes depends on the whole file; a button that changes nothing is worse than none. |
| Refuse a fix that brings any new finding | A formula that becomes valid can show that a value is outside its limit; that was true before and unseen. The new finding is marked as new. |

## Consequences

- A repair of several findings ("fix all") can apply `QuickFixes.Find` one finding at a time; it is
  not built.
- A new fix needs a test that shows that the finding goes and what a save writes.
- A newer EdsDcfNet may make more repairs writable, or one unwritable; the tests notice the latter.

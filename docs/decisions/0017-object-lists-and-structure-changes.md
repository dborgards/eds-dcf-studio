# ADR 0017 — The studio maintains what follows from adding and removing objects

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-21 |
| Quality goals | Q2 Correctness |
| See also | [ADR 0003](0003-edsdcfnet-as-domain-model.md), [ADR 0015](0015-lossless-save-through-updatestring.md), [ADR 0016](0016-edit-history.md) |

## Context

The first step of "Edit structure" adds, duplicates and removes objects and sub-objects. In
EdsDcfNet's model the object dictionary is a dictionary of objects plus three separate lists
(`MandatoryObjects`, `OptionalObjects`, `ManufacturerObjects`). The writers and `UpdateString`
write the lists as they are: nothing is derived from the objects. An object that is in no list is
not read again. `SubNumber`, too, is written as stored.

## Decision

1. **`Core.Objects.ObjectStructure` is the only place that changes the structure.** Each change is
   a `StructureChange` that can be applied and reverted exactly, with the same model instances, so
   that it is one `EditCommand` and earlier changes of the history stay valid.
2. **Lists.** A new object goes to the end of one list: 1000h, 1001h and 1018h to
   `MandatoryObjects`, 2000h–5FFFh to `ManufacturerObjects`, every other index to
   `OptionalObjects`. Appending changes one line and the count; keeping a list sorted would number
   its entries again. A removed object leaves every list that names it; CiA 306 numbers the
   entries consecutively, so those after it are numbered again.
3. **Sub-objects.** `SubNumber` (where the object has one) counts them without FFh. Sub-index 0's
   default value follows the highest sub-index if it named it before, in the same spelling
   (hexadecimal or decimal); otherwise it is left alone. Removing a sub-object does not move the
   others.
4. **Sections the model keeps as raw text** (`AdditionalSections`): removing an object removes the
   ones of its index, such as `[1018ObjectLinks]`, which would otherwise stay in the file. An index
   that only such sections use cannot be taken for a new object, which would overwrite them.
5. **Compact storage** (`CompactSubObj`): the sub-objects of such an object cannot be added or
   removed. EdsDcfNet 1.20.0 makes them up again from the object when it reads the file, and
   `UpdateString` returns the original text for a removed one without an error, so the removal
   would be lost silently. The whole object can be duplicated and removed. A test
   (`SaveStructureTests`) notices when the library changes.

## Alternatives considered

| Option | Why not |
| --- | --- |
| Expand a compact object into single sections before changing it | Rewrites how the file stores the object, which is not what the user asked for. |
| Fill gaps and renumber sub-objects on removal | A sub-index is the address other devices use. |
| Rebuild the object lists from the dictionary at save time | Would reorder and rewrite lists the user did not touch. |

## Consequences

- Saving an added object adds its sections and its list lines; a removed one takes them with it.
  `SaveStructureTests` proves it on the round-trip corpus.
- Comments that stand directly in front of a section header belong, for `UpdateString`, to that
  section: they stay when the section is removed, in front of the next one. A trailing comment on a
  numbered list line stays on that line when the numbers move.
- Other references to a removed object (PDO mappings, the object links of another object) are not
  changed; the validation reports what it checks of them.

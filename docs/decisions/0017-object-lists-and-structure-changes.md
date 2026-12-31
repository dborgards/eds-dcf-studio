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
   removed while it is compact. EdsDcfNet makes them up again from the object when it reads the
   file, and `UpdateString` refuses a model that lacks one. The whole object can be duplicated and
   removed. A test (`SaveStructureTests`) notices when the library changes. The user can give up
   the compact form first; see the addendum on expanding.

## Alternatives considered

| Option | Why not |
| --- | --- |
| Expand a compact object without being asked, as part of a change to a sub-object | Rewrites how the file stores the object; the user asks for that with a command of its own (addendum). |
| Fill gaps and renumber sub-objects on removal | A sub-index is the address other devices use. |
| Rebuild the object lists from the dictionary at save time | Would reorder and rewrite lists the user did not touch. |

## Consequences

- Saving an added object adds its sections and its list lines; a removed one takes them with it.
  `SaveStructureTests` proves it on the round-trip corpus.
- Comment lines that stand directly above a section header, without a blank line between, belong,
  for `UpdateString`, to that section, as do those inside it and after its last key: they go when
  the section is removed. One separated from the header by a blank line stays, unless it follows the
  last key of a section that goes (an object list that is emptied goes as a whole). A trailing comment
  on a numbered list line stays on that line when the numbers move.
- Other references to a removed object (PDO mappings, the object links of another object) are not
  changed; the validation reports what it checks of them.

## Addendum: what follows a change of the object type or data type

`Core.Objects.ObjectRetyping` changes the object type (VAR, ARRAY, RECORD) and the data type.

- **A change replaces the object in the dictionary** with a new one; the old one is not touched, so a
  revert is exact, including what the model remembers beyond its values (whether a key was given).
  Sub-objects that do not change are the same instances in both. The index, and so the object lists,
  stay.
- **Data type** of a VAR, of a sub-object of a RECORD, or of all elements of an ARRAY together.
  Default value, limits and configured value stay as written where `ValueInput` takes them for the new
  type and are removed where it does not; no notation is converted. Access type and PDO mapping stay.
- **VAR to ARRAY or RECORD:** the object is made as a new one is, and the VAR becomes the element at
  sub-index 1, under the same name, with data type, access, values, limits and flags.
- **ARRAY or RECORD to VAR:** the attributes of the lowest element move to the object and its name is
  dropped; the other elements go, see the addendum on more object types. Without an element (FFh is
  none) the VAR is `UNSIGNED32`, `rw`.
- **ARRAY and RECORD** change into each other with their sub-objects; a RECORD of different data
  types does not become an ARRAY.
- **Not offered:** compact objects, object types other than these and DOMAIN, a VAR without a data type, a VAR whose
  index has sub-object sections the library did not load (the new element would overwrite them), and,
  where the object or its file states what a save could not write, VAR or the element type
  ([ADR 0016](0016-edit-history.md), addendum).

A revert after a save writes the earlier content anew, in the library's spelling
(`DataType=0x3` where the file said `0x0003`), as for any section that has to be written again.
Undoing before the save leaves the file byte for byte as it was (`SaveRetypingTests`).

## Addendum: moving, and duplicating a sub-object

- **Moving an object** to another index is its removal and the addition of a copy, as one change:
  lists and raw sections follow the rules above, so the object goes to the end of the list of the new
  index. A copy (`ObjectCopy`), not the same instance with another index, because the history and the
  view models hold the instance with its old address; a revert puts exactly that one back. 1000h,
  1001h and 1018h are not moved.
- **Sections the library keeps as text** do not move by themselves. EdsDcfNet writes
  `[xxxxObjectLinks]` anew from the object; an object for whose index there is any other such section,
  or a key in that one which is not a link, is not offered for a move, because it would be left
  behind or lost. `SaveStructureTests` notices when the library changes.
- **What a move rewrites:** the sections appear in the library's spelling and order. Their comment
  lines are lost, those directly above a header included (see Consequences).
- **References** follow, see the addendum below.
- **Moving a sub-object** replaces it with a copy at a free sub-index of the same object (01h to FEh,
  no unloaded section in the way). `SubNumber` stays as the file has it; sub-index 0's default value
  follows as above. **Duplicating** one puts a copy at the next free sub-index, as adding does.
  Neither is offered for sub-index 0, FFh or compact objects.

## Addendum: adding a sub-object at a typed sub-index

The form of a new object also takes `index:sub-index`. The sub-object is added at that sub-index of
the existing ARRAY or RECORD (01h to FEh, free, no unloaded section in the way), with the same rules
as above: `SubNumber` counts the sub-objects, so a gap below the new one does not change it beyond
one, and sub-index 0's default value follows the highest sub-index. EdsDcfNet scans all sub-indices
when it reads an ARRAY or RECORD, so the gap is read back (`SaveStructureTests`). An object type
chosen in the form before the colon was typed is ignored, and the elements of an ARRAY keep their
common data type.

Because a sub-index is hexadecimal here, `1018:12` is sub-index 18. The form therefore says what will
be added before it is: its title names the object, and a line below the box gives the address and,
from 0x0A up, the sub-index in decimal.

## Addendum: references follow a move

`Core.Objects.MoveReferences` is part of the `StructureChange` of a move, so one undo step takes back
both. Removing and duplicating change no reference.

- **PDO mapping entries:** sub-indices 01h–FEh of 1600h–17FFh and 1A00h–1BFFh, their default value
  and, in a DCF, their configured value. Index or sub-index is replaced, the bit length stays, and the
  number is written in the notation it had (`ValueNotation.WriteLike`). `$NODEID` expressions and
  text that is no number are left alone.
- **Compact mapping parameters:** configured values follow (`[xxxxValue]`). The default values are
  the object's own; another one for an entry would make `UpdateString` add a section for it.
- **Object links** follow a move of the whole object. The model (`ObjectLinks`) is what EdsDcfNet
  writes; the raw section that it keeps of an EDS, but not of a DCF, is ignored for writing and only
  kept in step. A changed link is always written as `0x` and four upper-case digits, so a link of
  another object follows only if the text a save would write now has it in that spelling. A section
  whose entries the model does not hold one by one (a gap, `6000h`, a comment after a value) is left
  whole: `UpdateString` refuses to write it when a link of it changes. The moved object's own section
  is written anew anyway.
- The status line says how many mapping entries and links followed.

Not followed, and not offered as a choice: what names an index elsewhere (`[DynamicChannels]`,
module sections, comments). SRDO mappings and `InvertedSRAD` follow since
[ADR 0041](0041-editing-srdos.md), and the lists of multiplexed PDOs since the addendum of 2026-12-28 to
[ADR 0035](0035-where-used-and-references-left-behind.md).
Since [ADR 0035](0035-where-used-and-references-left-behind.md) the studio names these places before
and after the move.

## Addendum: expanding a compact object

Decided by the maintainer on 2026-12-22: the studio may write a compact object as single sections
so that its sub-objects can be edited, although the file then stores it differently. This replaces
point 5 as far as it left no way to change the sub-objects, and the alternative "expand before
changing", which had been rejected.

- **A command of its own**, "Expand into single sub-objects" (`ObjectStructure.ExpandCompactObject`),
  in the context menu of the object and of its sub-objects, the Edit menu and the command palette,
  and one step of the history. The details of the object say what it does to the file. It is not
  combined with the change that needs it: the refusals (the add form's `index:sub-index`) name the
  command. Undo before a save leaves the file byte for byte as it was; after a save, undo writes the
  compact form anew.
- **What it does:** `CompactSubObj` is cleared, `SubNumber` counts the sub-objects without FFh, and
  the sub-objects stay. A save writes `[xxxxsub0]` … and removes `CompactSubObj`, `[xxxxName]`,
  `[xxxxValue]` and `[xxxxDenotation]`; names, configured values and denotations move into the
  sections of their sub-objects. Comment lines of the removed sections go with them.
- **Keys of the object:** `DataType`, `AccessType`, `DefaultValue` and `PDOMapping` leave the object,
  as each sub-object has them; `UpdateString` writes them for no ARRAY or RECORD that is not compact.
  `LowLimit` and `HighLimit`, which would be lost the same way and which EdsDcfNet does not hand to
  the sub-objects, are given to the sub-objects 1h … FEh that have none. Other keys stay.
- **Another instance** takes the object's place, as with a change of the type.
- **A compact VAR** breaks CiA 306 (OBJ006): only an ARRAY or RECORD may be compact. EdsDcfNet reads
  its members all the same. Expanding makes it the ARRAY that they are.
- **Not offered:** an object that is not an ARRAY, RECORD or VAR, one with a member without data type (its
  section would have to state `DataType=0x0`), and one with a sub-object section the library did not
  load.
- **Left in the file:** lines of `[xxxxValue]` for sub-indices the object does not have stay in that
  section; the library does not read them.
- **`CompactPDO`** (`[DeviceInfo]`) is another mechanism, for the PDO objects of a whole file, and
  is not touched.

XDD and XDC have no compact form in the file.

## Addendum: more object types

- **DOMAIN** can be created (`DataType` DOMAIN, `rw`), at the same indices as a VAR. A VAR can become
  a DOMAIN, which drops the limits, the PDO and SRDO mapping and what the data type DOMAIN does not
  take; a DOMAIN becomes an `UNSIGNED32`, without `UploadFile` and `DownloadFile`. ARRAY and RECORD
  go by way of VAR.
- **DEFTYPE** can be created with a data type, `ro` (CiA 301: what is read there is the length of the
  type). It defines a data type, so its index is 0001h to 025Fh, where every other object is refused;
  the same holds for duplicating and moving a DEFTYPE or DEFSTRUCT. Because a change of the object
  type keeps the index, no other type becomes a DEFTYPE or the other way round. Its entries in a PDO
  mapping are gaps and do not follow a move.
- **DEFSTRUCT** can be created since 2026-12-28, asked for by the maintainer, at the indices of a DEFTYPE. It
  starts with sub-index 0 only, like a RECORD. Its members are references to data types: a new member is an
  `UNSIGNED16`, `ro`, whose default value is the index of its data type (`0x0007` for `UNSIGNED32`). The form
  and the details offer that type by name, the CiA 301 basic types and the DEFTYPE objects of the
  file, but no DEFSTRUCT. The value can still be typed as a number. This is CiA 301 4.2.0, 7.4.1 and 7.4.7.1:
  the sub-indices contain the data type "encoded as UNSIGNED16", old implementations use `UNSIGNED8` (such a
  member is offered only what fits), and structures are composed of standard data types. `ro` follows from the
  standard providing them "at read access"; it names no access type. Its Table 44 also gives DEFTYPE and
  DEFSTRUCT separate ranges of indices, which the studio does not enforce. Members
  follow a DEFTYPE they name when it is moved (since 2026-12-29, [ADR 0035](0035-where-used-and-references-left-behind.md)).
- **An ARRAY or RECORD with several elements** becomes a VAR of the lowest element. The studio does
  not ask before, as with removing: the status line says which element was kept and how many went,
  undo brings them back, and references to what went are named
  ([ADR 0035](0035-where-used-and-references-left-behind.md)).
- **Written by the library alone:** since EdsDcfNet 1.23 `UpdateString` writes these changes in one
  go, also where the file has a `CompactSubObj` at a VAR or leaves out an `AccessType` whose default
  differs between DOMAIN and VAR (dborgards/eds-dcf-net#819). A compact VAR can be removed, and an
  expansion of one that is undone after it was saved is compact again. Until then the studio brought
  the text into another form first.

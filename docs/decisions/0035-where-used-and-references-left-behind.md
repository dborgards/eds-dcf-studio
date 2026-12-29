# ADR 0035 — Where an object is used, and what a move leaves behind

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-24 |
| Quality goals | Q1 Usability; Q2 Correctness |
| See also | [ADR 0017](0017-object-lists-and-structure-changes.md) |

## Context

A move updates the PDO mapping entries and object links it can write (ADR 0017). Every other place that
names the object kept the old address, and the status line said nothing about it. There was also no
way to ask which places name an object before changing it.

## Decision

1. **`Core.Objects.ObjectReferences` is the one place that knows what names an object:**

   | Place | How it names the object |
   | --- | --- |
   | PDO mapping, 1600h–17FFh and 1A00h–1BFFh | index, sub-index, bit length |
   | SRDO mapping, 1381h–13C0h | the same |
   | Object scanner list, 1FA0h–1FCFh | block size, index, first sub-index |
   | Object dispatching list, 1FD0h–1FFFh | block size, then the address in this device; the address in the sending device is not a reference to this file |
   | Member of a DEFSTRUCT | index of its data type, 0001h–025Fh |
   | `DataType` of an object or sub-object | the same |
   | `[xxxxObjectLinks]` | index |
   | `InvertedSRAD` | index and sub-index in one number |
   | `[DynamicChannels]` | a range of indices |
   | `[MxFixedObjects]`, `[MxSubExtends]` and the mappings of a module's fixed objects | index, or as above |

   Default values count, and in a DCF or XDC the configured values. A `$NODEID` expression is
   resolved at the configured node-ID. Without one, each distinct target for IDs 1 through 127
   counts once per place, since a carry can change the address. In a scanner list only the possible
   indices are known in that case.
2. **The details of the selected object list these places** under "Where used"; a click selects the
   one that holds the reference. A place no entry of the object dictionary holds (a dynamic channel,
   what a module names) leads to its line in the source text instead (`Core.Objects.ReferenceLine`);
   in an XDD or XDC, whose text has no sections, such a row leads nowhere. For a sub-object only places that name its sub-index are listed.
3. **A move warns twice.** Its form says which references will keep the old address. Afterwards the
   status line counts them and a card in the details lists them. The card is worked out again after
   every change, so a corrected place leaves it, and it goes away when the move is undone or the old
   address is taken again. It can be closed. A block of an MPDO list that has the old and the new
   sub-index stays in it, since the device would still look for the old one; the range of a dynamic
   channel that has both does not, since it may have empty addresses.
4. **Removing warns afterwards only.** The status line and the same card say what still names the
   removed object or sub-object. The range of a dynamic channel and the lists of a module are left
   out: they are right without an object there.
   The same holds for what goes along with another change: an object the comparison takes over as
   missing, a sub-object that is dropped with the object type. `DocumentViewModel` compares the
   addresses before and after every change of the structure, so a new kind of change needs nothing of
   its own. Sub-index 0 is never missed while its object is there, because a mapping names an object
   without sub-objects that way.
5. **What follows a move stays as ADR 0017 has it.** `MoveReferences` says which references it would
   change, so the announcement and the move cannot differ; a test compares the two.

## Alternatives considered

| Option | Why not |
| --- | --- |
| Let SRDO mappings follow too | They are covered by a checksum (13FFh) that the studio did not calculate. Since [ADR 0041](0041-editing-srdos.md) it does, and they follow. MPDO lists follow since the addendum below. |
| A finding in the Problems panel | Findings come from EdsDcfNet's rules and are the same in `edsdcf-check` (ADR 0008, ADR 0010). What a move left behind is about an edit of this session. |
| Ask before removing a used object | Removing is one step that undo takes back, and nothing is written before a save. A question would stand in the way each time. |
| Refuse the move | Correcting the places by hand afterwards is a normal way to work. |

## Consequences

- A new kind of reference is added in `ObjectReferences`, and both the list and the warnings have it.
- Not found: entries EdsDcfNet cannot read (a link written `6000h`), and addresses in comments or in
  manufacturer-specific values.
- The warning lasts until the tab is closed; it is not stored in the file.

## Addendum, 2026-12-28: MPDO lists follow

Asked for by the maintainer. The entries of the scanner lists (1FA0h–1FCFh) and dispatching lists
(1FD0h–1FFFh) follow a move in the same step, in the notation they have.

- When an **object** moves, a block of sub-indices goes along as a whole. Only the index changes.
- When a **sub-object** moves, an entry follows only if it names that sub-index alone. A block would lose
  one of its sub-objects or gain others, so it stays and the warning names it, as before.
- The address in the sending device, in the lower half of a dispatching entry, belongs to another device
  and is never changed.
- `$NODEID` expressions and the shared default value of a compact list stay, as for a mapping.

The layout is the one point 1 describes and was checked against an implementation, not the standard.

## Addendum, 2026-12-29: what names a DEFTYPE follows

Asked for by the maintainer. A member whose value is the index of a DEFTYPE of the file follows it in the
same step, in the notation it has, and "Where used" of the DEFTYPE lists it. The same holds for `DataType`
of an object or sub-object, which EdsDcfNet writes in its own notation, and for a DEFSTRUCT that moves.

- An index that CiA 301 names itself, such as 0007h for `UNSIGNED32`, is no reference: that type is
  meant whether or not the file has an object there.
- So nothing follows a DEFTYPE to such an index: it would mean the standard type from then on. And a member
  that is an `UNSIGNED8` stays when the new index is above FFh. The form cannot say either, because it opens
  before the index is typed; the status line and the card do afterwards.
- `$NODEID` expressions and the shared default value of a compact DEFSTRUCT stay, as for a mapping.
- A compact object names its type once: its entries change with it and are not listed.

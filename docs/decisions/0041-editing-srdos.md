# ADR 0041 — SRDOs are edited by pairs, and a right signature stays right

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-25 |
| Quality goals | Q2 Correctness, Q1 Usability |
| See also | [ADR 0017](0017-object-lists-and-structure-changes.md), [ADR 0035](0035-where-used-and-references-left-behind.md), [ADR 0039](0039-dcf-migration.md), [ADR 0040](0040-srdo-view.md) |

## Context

[ADR 0040](0040-srdo-view.md) left editing for later. Every change of a parameter of an SRDO makes its
signature in 0x13FF wrong, and a device refuses a configuration whose signature does not match. For that
reason moved objects left their SRDO entries behind until now. The keys an SRDO needs in the objects
themselves, `SRDOMapping` and `InvertedSRAD`, could not be changed either.

## Decision

1. **A pair is mapped and removed as a whole.** The user picks the object with the plain data; the
   inverted one comes from its `InvertedSRAD`. Unlike the check of ADR 0040, mapping asks for a clear
   permission: `SRDOMapping=1`, a counterpart of the same length that does not forbid it, a fitting
   access type and room.
2. **A signature that was right follows the change, in the same step of the history.** Undo and redo take
   it along, and the status line says that it was calculated anew. This holds for every change of the
   document, whatever makes it: a value, a move, a node-ID, a take-over from the comparison.
3. **A signature that was wrong stays wrong.** It says that nobody confirmed the parameters, and writing
   it along with some other change would hide that. The view has a button that writes the calculated one;
   its tooltip asks to check the parameters first.
4. **A signature the user changes is left alone**, and so is one that can no longer be calculated.
   One that was right for a node-ID (ADR 0040, point 6) is calculated for the same node-ID again.
   A signature written as a formula is kept as it is.
5. **0x13FE is never written.** Confirming a configuration is done in the device. A migration does not
   take a confirmation over either: it was given for the old parameters. Nor does a DCF get one from the
   EDS it is made from, whether as a value or as a formula; the default stays as the EDS states it.
6. **References of SRDOs follow a move**: entries of the mapping and `InvertedSRAD`. In a migration the
   entries follow a rule that moves an object, and a signature that was right in the old configuration is
   calculated for the new one; one that was wrong is taken over as it is. A signature only the new
   version has, and that is right there, is calculated for what was taken over, and so is one that is chosen as the new
   default. The same holds when a DCF is
   created from an EDS, whose signatures are mostly those of node-ID 1; the status line names the SRDOs whose
   signature was calculated and those to check.
7. **`SRDOMapping`, `InvertedSRAD`, `ObjectLinks` and `ParamRefd` are edited in the details**, each only
   where a save writes it: not in XML, `ParamRefd` in a DCF only, links only where the model holds the
   whole section. The first two are offered for devices with SRDOs, or where the file has them.

## Alternatives considered

| Option | Why not |
| --- | --- |
| Always write the calculated signature | A wrong signature is a finding. Correcting it silently would confirm parameters that nobody looked at. |
| Never write it, only point it out | Every change would need a second step, and forgetting it gives a file the device refuses. |
| Map the plain and the inverted object one by one | In between, the mapping has half a pair, which is always wrong. |
| Ask before the signature is written | It is part of a change the user just made, it is said in the status line, and undo takes it back. |

## Consequences

- The calculation is confirmed by one published example (ADR 0040). A device that forms the signature in
  another way shows it as different, and then it is never written on its own.
- That the file is consistent says nothing about functional safety. No text says otherwise.
- A mapping stored with `CompactSubObj` has to be expanded before its pairs can be changed.
- Pairs are added at the end. A pair is moved among the others as a whole, like it is mapped and removed;
  the order counts for the signature, which follows by point 2.

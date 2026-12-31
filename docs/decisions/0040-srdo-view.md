# ADR 0040 — SRDOs have a view that reads, checks and compares

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-25 |
| Quality goals | Q2 Correctness, Q1 Usability |
| See also | [ADR 0023](0023-comparison-by-meaning.md), [ADR 0035](0035-where-used-and-references-left-behind.md), [ADR 0037](0037-pdo-simulator.md) |

## Context

A device with CANopen Safety (EN 50325-5, formerly CiA 304) sends safety-relevant data twice: in one
frame as they are and in a second one with every bit inverted. Which objects these are stands in the
mapping parameters 0x1381 to 0x13C0, the odd sub-indices for the plain data and the even ones for the
inverted data. In a plain list of sub-objects, a pair that does not match is hard to see. The device
also keeps a signature of each SRDO in 0x13FF, and nobody can tell from the file whether it is right.

## Decision

1. **Reading comes first.** The view changes nothing. Editing pairs, and writing the signature after a
   change, are a step of their own.
2. **A static check of the file, and it says so.** The view, the export and the documentation state
   that this is no assessment of functional safety. No text says that a configuration is "safe" or
   "valid"; the best result is that the signature matches the parameters.
3. **Two frames on one scale**, the plain data above the inverted data.
4. **The check covers what the file alone can answer:** direction, the two COB-IDs, times of 0, an
   entry without a counterpart, a counted pair that is not there, lengths, missing objects, `SRDOMapping`, access against direction, and
   `InvertedSRAD` against the mapping. What the file does not state is not contradicted.
5. **The check belongs to the view, not to the validation.** Findings of the validation come from
   EdsDcfNet, with codes and texts; it has no rules for SRDOs. They can move there later.
6. **The signature is calculated again:** CRC-16 with the polynomial 0x1021 and the start value 0, the
   lowest byte of each value first, over information direction, refresh time or SCT, SRVT, COB-ID 1,
   COB-ID 2, the number of entries, and each entry with its sub-index before it. The transmission type
   is not part of it. The example in the manual of the encoder SIKO SGH25 (SRDO 2, 0xB5BA) is a test, and so
   are the two default signatures in the manual of an encoder by TWK (0x250D and 0x597B).
   An EDS has no node-ID, and its COB-IDs are mostly formulas with `$NODEID`. The stored signature is then
   checked with every node-ID: the view names the one it is right for, says that it is right for none, or,
   where none is stored, that it depends on the node-ID.
   No node-ID is assumed silently. The user can choose one for a preview, which shows the COB-IDs and the
   signature for it, changes nothing in the document and never decides whether the stored signature is right.
   Without one of the other values there is no signature, and the view names what is missing. A signature
   other than 0 for an SRDO that the file does not describe is named as well.
7. **Two safety configurations are compared by the comparison that exists**, with a filter for the
   safety-relevant objects of either file: 0x1300 to 0x13FF, what is mapped into an SRDO, and what
   `SRDOMapping` marks.
8. **0x13FE is shown in the export only.** Its value A5h says that someone confirmed the configuration
   in the device; a file cannot do that.

## Consequences

- Only devices with SRDOs show the button.
- A signature that a device forms in another way is shown as different. Three published values of
  two manufacturers confirm the calculation, and so do five signatures in the EDS files of encoders by TR
  Electronic and Encoder Products Company, each for node-ID 1; no device was tested. The EDS of an inclinometer by DIS
  Sensors has a signature that its parameters do not give for any node-ID from 1 to 127. Whether the value is out
  of date or the device calculates in another way is not known.
- That EDS writes its COB-IDs as `0xFF+2*$NODEID`. CiA 306 has no factor; EdsDcfNet evaluates one since
  1.23.0 and warns about it (FRM006), so the signature is calculated once the node-ID is known.
- Editing followed with [ADR 0041](0041-editing-srdos.md), which also lets the SRDO entries follow a
  moved object.

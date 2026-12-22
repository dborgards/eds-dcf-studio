# ADR 0026 — The guided setup is one page, and every entry has a valid default

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-22 |
| Quality goals | Q1 Usability, Q2 Correctness |
| See also | [ADR 0003](0003-edsdcfnet-as-domain-model.md), [ADR 0017](0017-object-lists-and-structure-changes.md) |

## Context

A new device needs an identity, bit rates and PDOs. The template gives placeholders for them, and
several are stated twice in a file: the identity in `[DeviceInfo]` and in object 1018h, the number
of PDOs in `[DeviceInfo]` and as communication and mapping parameters. The roadmap asks for a valid
file at every step.

## Decision

1. The New page stays one page instead of a sequence of steps. Only the vendor name is required;
   everything else has a value that yields a valid file, so Create works at any time.
2. Bit rates and PDO counts are those of the chosen template until the user changes them. The number
   of PDOs cannot go below that of the template, because its objects may be required by the profile.
3. Core writes each entry to every place that repeats it. Identity numbers left empty are 0, the
   placeholder of the templates.
4. An added PDO has a communication parameter and a mapping parameter with eight empty entries; the
   objects are mapped in the PDO view. The first four of each direction get the COB-ID of the
   pre-defined connection set of CiA 301. The others start with bit 31 set (not used), because the
   set has no identifier for them.
5. A vendor number that the bundled CiA list knows fills in the vendor name only where the user has
   not typed one.

## Consequences

- A template needs no extra description of its defaults: they are read from its EDS text.
- The entries are not linked after creation: whoever edits `VendorNumber` later has to edit object
  1018h too.
- An added TPDO has inhibit time and event timer; an RPDO has the two required sub-objects only.

## Addendum (2026-12-22): an existing EDS as the starting point

- An EDS of the user's is a template like those of the application: the text a save would write now
  is copied, and the same path makes the new device from it. The EDS itself is not touched.
- Its identity fills the form where the user has typed nothing else, and a line names the file it
  came from. Nothing is counted up or cleared: whether the successor keeps the product number and
  raises the revision is the maker's decision.
- PDOs the EDS states to have are not completed; only those beyond its count are created.
- Only an EDS is accepted. An XDD goes through the conversion first, because that reports what an
  EDS cannot express ([ADR 0022](0022-conversion-reports-its-losses.md)).

# ADR 0039 — A DCF is migrated by value, with rules for what the files cannot say

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-25 |
| Quality goals | Q1 Usability, Q2 Correctness |
| See also | [ADR 0011](0011-one-active-view.md), [ADR 0021](0021-dcf-derived-as-a-new-document.md), [ADR 0023](0023-comparison-by-meaning.md) |

## Context

A machine has a DCF for each node. When a device gets a new firmware with a new EDS, somebody has to
bring the configuration over: keep what was set on purpose, notice what no longer fits, and not miss
a default that changed. The comparison (ADR 0023) shows that two files differ, but not what that means
for the values of this one node, and it makes no new DCF.

Two things cannot be read from the files. A configured value that equals the old default may be chosen
or merely written by a tool. And that an object moved, or that a pressure is now given in 0.1 bar, only
the maker of the device knows.

## Decision

- **Three files, one new document.** The migration reads the DCF, the EDS it was made from and the new
  EDS, and creates the new DCF from the new EDS, as "Create DCF" does (ADR 0021). It is unsaved;
  none of the three files is written. The old EDS is optional: without it the defaults in the DCF count
  as the old ones, and a note says so. It is found by the name in `LastEDS` in the folder of the DCF.
- **Every parameter gets one outcome**: taken over, changed by a rule, new, lost, or to be decided. A
  value set on purpose is kept even when the default changed. A value that equals the old default is a
  question when the new default differs, whether it is configured or not. Values outside the new
  limits, of another data type, or mappings of objects that are gone are questions as well. Where
  keeping and the new default lead to the same value there is no question.
- **Another data type gets the same number, not the same characters.** A `REAL32` written as its bit pattern
  (`0x3F800000`) is 1 in an `UNSIGNED32`. A number the new type does not have, such as 1.5 in an integer, or
  a large integer or the `REAL64` 0.1 in a `REAL32`, cannot be kept. The number is the one the device has: `0x4D000000`
  is 134217728, although 134217730 is the shortest text that is read as this `REAL32`. A rule
  that replaces values answers the question only for the values it names, and one that leaves the number as
  it is (factor 1) does not answer it.
- **Nothing is decided silently.** The new DCF can be created only when no decision is open.
- **A PDO mapping is one thing.** Entries that follow the old default are kept or replaced together, and an
  own mapping is taken over as a whole. When an entry in use cannot be taken over without a question, the whole
  mapping is that question: kept as it was, or replaced. When the new version has no place for one of the entries in use, or
  fixes it at something else, only its own mapping can be chosen: the old number of entries would count one
  that is not there. It is a question as well when the old number would switch on an entry of the new version that the
  old mapping does not have, one the new version leaves off because it cannot map it there, or an empty one. Whether it can
  includes the direction: the access type, the kind of PDO mapping, and dummy entries only in what is received.
  For an SRDO it is the direction after the migration; when the mapping of the new version does not go with the
  direction that is taken over, both are one question. Where the old version stated no number of entries, the
  number of the new one counts, and such a direction can only be replaced by the new default. What a rule moves
  into a mapping from an object that is no mapping, its number or an entry, is decided about with that mapping
  and checked like its own. Another value can be typed only where a single entry is open;
  everything else is a matter for the PDO editor in the new DCF.
- **Rules are explicit and belong to the device.** They stand in a JSON file beside the new EDS
  (`valve-2.0.migration.json`), written at once when one is applied, and used for every DCF that goes
  to this EDS. A rule is about one parameter: where it moved, a factor and an addend, values that are
  replaced, and a note. The studio never guesses one. A file with an unknown key, two rules for one
  object, two objects moved to one place or an empty value is refused, because half a rule set gives wrong values.
- **A fourth view of the rail.** The files, decisions and filter stay while another view is in front.
- **The analysis is Core** (`Migration.DcfMigration`) and returns plain items, so that a report, a test
  or a later command line use the same result.

The format of the file:

```json
{
  "dcfMigration": 1,
  "rules": [
    { "object": "0x2000:00", "factor": 10, "note": "Now in 0.1 bar" },
    { "object": "0x2003:00", "values": [{ "from": "3", "to": "5" }] },
    { "object": "0x2100:02", "movedTo": "0x2200:02" }
  ]
}
```

## Consequences

- XDC with XDD, and several configurations at once, came with [ADR 0043](0043-migration-of-several-configurations.md).
- A record that moved needs a rule for each sub-object.
- Mapping entries follow objects that a rule moved. Since
  [ADR 0041](0041-editing-srdos.md) those of SRDOs do as well, and their signatures are calculated anew.
  Object links and the lists of multiplexed PDOs are not followed.
- The rules are kept, the decisions are not.
- The configured value of 0x13FE, which confirms the parameters it was written with, is reported as lost, also when a
  rule moves it or moves something there, or when the new version starts with the same value or only
  lets it be read ([ADR 0041](0041-editing-srdos.md), point 5).
- A signature can be calculated only when the decisions leave every parameter with a value. Until everything is decided the
  report says that it is to be calculated; afterwards it lists the calculated ones and those that cannot
  be, with the parameters that are missing. The migration can be done all the same, and the view says so too.
- A DCF that states no node-ID is not migrated ([ADR 0021](0021-dcf-derived-as-a-new-document.md)).
- Whether the machine still works cannot be read from files; the result says what is different, not
  that it is safe.

## Alternatives considered

- **Apply the differences of the comparison to the DCF.** The result would be the old file with
  changes: the object lists, limits and names of the new version would have to be brought in piece
  by piece, and one that was missed stays unnoticed.
- **Treat a configured value as chosen in any case.** Simpler, but tools write defaults as configured
  values, and a changed default would then never be noticed.
- **Suggest moved objects by name or similarity.** A wrong suggestion sets a wrong parameter in a
  machine. The maker states it, or somebody decides.
- **Rules in the settings of the application.** They belong to the device and its repository, and
  others need them too.

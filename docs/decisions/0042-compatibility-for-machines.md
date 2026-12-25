# ADR 0042 — The compatibility is rated for the machines that use the device

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-25 |
| Quality goals | Q1 Usability; one answer in the studio and in a build |
| See also | [ADR 0038](0038-compatibility-rates-the-comparison.md), [ADR 0039](0039-dcf-migration.md), [Reports](../reports.md#comparison-reports) |

## Context

The rating of ADR 0038 is for any use of the device. It calls a removed object breaking although no
machine may ever have set it, and narrower limits something to review although the value of one
machine lies outside of them. Whoever releases a firmware has the DCFs of the machines and wants to
know which of them stop working.

## Decision

1. **Machines are added to the comparison.** Below the verdict is a list of what the rating is for:
   *Any use of the device* and each DCF or XDC that was added, with its own verdict. The choice
   changes the rating of the rows; the rows stay the same.
2. **A machine changes the rating, never the differences.** What it sets, what its PDOs and SRDOs
   carry and its bit rate decide; its other content is not compared.
3. **What a machine does not use is still to be reviewed** when an object is gone: a control program
   may read it by SDO, and no file says so.
4. **An old default that is written down is to be reviewed** when the default changes. It may have
   been set on purpose or copied from the EDS; the migration (ADR 0039) asks the same question.
5. **A configuration of another device is rated and marked.** Vendor and product number tell; a file
   may be right although a number was mistyped.
6. **The rules belong to EdsDcfNet** (`CMP030` to `CMP036`, `CanOpenCompatibility.CompareFor`,
   dborgards/eds-dcf-net#814). `edsdcf-check compatibility --configuration` gives the same answer in a
   build, where `--fail-on` then counts the configurations only.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **Use the migration for it** | It makes a new DCF for one machine and asks for decisions; this is a look at many before the release. |
| **One sum over all machines** | It hides which machine stops, and that is the question. |
| **Drop what no machine uses** | The files cannot show SDO accesses, so nothing would warn about them. |

## Consequences

- The list is part of the comparison and is not stored.
- The report has the verdict of each machine and rates its rows for the chosen one.
- A new rule needs its texts here, as before.

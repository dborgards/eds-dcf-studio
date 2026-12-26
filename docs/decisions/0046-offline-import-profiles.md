# 0046. Show offline import evidence in the document overview

Accepted for the EDS and DCF overview.

## Context

The comparison in ADR 0038 assesses replacement of one device description by
another. The importer question concerns a single document and the particular
parser or IDE that will read it. Running arbitrary vendor tools on an opened
file would also require local installations and potentially change a catalog.

## Decision

Embed the two schema 1 snapshots from
[canopen-interop](https://github.com/busandtrace/canopen-interop/tree/105d5063ecc08c7776272ca83fe766eb80a2aed1)
and its MIT notice in Core. The expandable target card reads the in-memory
model. It never uploads a document, starts an importer or writes a setting.
The choice follows the tab and the panel refreshes on history changes, saves
and language changes. Validation and saving are independent of these hints.

For a saved, unchanged document we compare the reconstructed source bytes
including the original preamble and line endings with the published SHA-256
values for that format. The entire fixture set fits under the 8192 character
cutoff. Without an exact match, expose only examples sharing a feature with
the document plus the EDS baseline. The example addresses belong to the
fixtures. Results describe selected fields on Linux, UTF-8, node ID 17.
They cannot certify interoperability, safety or live traffic.

For the eight IDE paths, filter the research rules by extension and condition.
Use declared active PDO slots for Epec's array hint. Preserve source URLs,
version constraints, original English catalog notes and evidence grades.
A version note applies only to its own rule. The STW Core probe and desktop
import path stay separate. XDD and XDC have no such profiles.

## Updating

Review a passing upstream run. Copy profiles.json, vendor-profiles.json,
vendor-profiles.schema.json and LICENSE (as canopen-interop.LICENSE) from that
one commit into the Core project. Update the source link here and in
TargetCompatibility. Review new conditions, versions, types, example names,
size bounds and statuses before running the build and tests.

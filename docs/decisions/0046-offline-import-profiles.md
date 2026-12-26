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

## Findings for the open document

Evaluate the selected target against the current model, including unsaved edits.
Keep the findings separate from the historical observations. Each finding has
a stable code, evidence identifier and localized next step. Where possible,
selecting the address opens the relevant object or sub-index. For a mapping
this is the source slot, so the user can inspect even a dangling reference.
File-level findings have no artificial address.

| Codes | Basis | Scope |
| --- | --- | --- |
| TC001–TC003 | Structure | Incomplete SRDO pairs, unequal bit lengths and active PDO mappings with a missing target index. Skip the missing-index check for modular or dynamic dictionaries. |
| TC101–TC104 | Parser observations | EDS byte order mark, invalid UTF-8 bytes, module sections and compact sub-objects. Encoding checks refer to the saved source. |
| TC105–TC107 | Parser observations | EDS safety attributes, decimal REAL32 defaults and unquoted VISIBLE_STRING defaults containing spaces. |
| TC108 | Parser observation | DCF commissioning section passed to the objdictgen EDS reader. |
| TC201–TC203 | Vendor review | Epec array mappings, Beckhoff node-dependent PDO COB-IDs and unresolved DCF import paths. |

Mapping checks use the declared active count and DCF overrides, including zero.
The parser rules flag risks only for relevant observations in the pinned
catalog. A rejected example does not predict every importer result. A vendor
review can also indicate missing evidence. An empty list means no implemented
rule fired. It does not confirm a successful import. No rule repairs the file,
modifies safety configuration or changes validation severity.

## Updating

Review a passing upstream run. Copy profiles.json, vendor-profiles.json,
vendor-profiles.schema.json and LICENSE (as canopen-interop.LICENSE) from that
one commit into the Core project. Update the source link here and in
TargetCompatibility. Review new conditions, versions, types, example names,
size bounds and statuses before running the build and tests.

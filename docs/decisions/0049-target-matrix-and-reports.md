# ADR 0049 — Compare target profiles and export one snapshot

## Context

[ADR 0046](0046-offline-import-profiles.md) inspects a single import path. Device authors need to compare
paths without accidentally treating an example, a vendor statement or an
empty list of warnings as a measured result for their device.

## Decision

Open **Target systems → Compatibility matrix** for an EDS or DCF file. Studio commits the active field and captures all six
parser versions and eight vendor paths. No importer runs. The dialog holds
a snapshot until it closes. Selecting a cell reveals the relevant references,
including their original status, sources and limitations. Selecting a finding's
address returns to its source slot in the document and selects that target.

Each row covers import, PDO, SRDO, compact objects, modules, encoding,
REAL32, other types and DCF. Apply the following precedence within one cell.

| Status | Meaning |
| --- | --- |
| problem | A structural inconsistency or an identical fixture with an import error or differing readback. |
| risk | A rule flags a parser risk, a concrete vendor check is required, or an identical fixture was checked only partially. |
| match | The checked fields agreed for this feature on identical saved bytes and the same file format. |
| unknown | No applicable verdict. Includes unsupported evidence paths, vendor documentation alone, related fixtures alone and untested features. |

A dot beside a question mark indicates that information is available.
Missing DCF evidence (TC203) stays unknown. An exact fixture result belongs
only to its tested feature. No cell certifies a device, live traffic or safety.

## Reports

Choose **Export report** in the dialog and save as .html, .md, .pdf or
.json. HTML, Markdown and JSON come from Core. The desktop layer uses its existing Skia
backend to write a searchable, paginated PDF. All of them read the same
snapshot. Reports are English, following the other report formats. Vendor
notes and URLs retain the catalog text. The export path must differ from
all open documents. Text and binary writers use the same temporary-file
replacement policy.

JSON schema 1 contains fileName, format, unsaved, sha256, studioVersion,
generatedAt (UTC), ruleSet, source and rows. SHA-256 covers the saved
source, byte for byte as it is on disk, including its preamble and line endings. New or modified documents
have a null digest. A missing source encoding also leaves the digest null.
The path of the original file is omitted.

Each row carries a target (key, name, isVendor, version), a reference scope
(exact, examples or vendor), and cells with feature, status, issues and
references. Each issue contains a finding (code, kind, evidence ID, nullable
numeric index and subIndex, detail), an optional display address and a
recommendation. The source catalog is pinned to a commit. Version restrictions
on vendor rules apply to that rule alone. Increment the rule set identifier
when the meaning of a diagnostic or aggregation changes. Increment
schemaVersion for incompatible JSON changes.

# ADR 0052 — Share one device analysis across inspection and supplier reports

## Context

A reviewer needs to trace a report finding to the same object and value shown
in Studio. Edits can change that evidence before a file is saved.

## Decision

Open a file, select its overview and choose **Device analysis**. The modal inspection
reads the committed model once, including applied edits. Its exports are in English.
A click on a listed assignment, identity value or PDO takes you to its dictionary address.

- The table includes declared SYNC, TIME, EMCY, SDO, PDO and SRDO communication parameters.
  Raw expressions stay visible. A formula needs a configured node-ID to occupy a slot.
  For an EDS use Create DCF to inspect a specific node, or use the node-ID view for all 127.
- Each bar covers 128 base identifiers. Extended IDs have individual rows. Selecting a bar
  filters the table. Occupancy counts distinct active IDs. A collision requires competing
  producers of the same frame format. The table still lists disabled and unresolved entries.
  This view describes one file. Use folder validation for competing devices.
- Identity compares DeviceInfo vendor, product and revision with 1018h. Serial has no matching
  DeviceInfo field. A configured value takes precedence over a default.
- Mapping usage is relative to 64 bits. Negative free space is the number of excess bits.
  Unassessed and disabled mappings do not imply a verified payload.

## PDO mapping overview

The mapping pane also lists all PDOs above the frames. Choose a row to
focus the corresponding card. Negative capacity shows the excess over 64
bits. A dash means no fixed payload could be established. The totals count
overloaded frames separately from PDO003 findings in the active validation.

## Consequences

The CAN-ID table (CSV, JSON, PDF) contains all rows, including those hidden by a filter.
Device and supplier reports share the PDF, Markdown and HTML renderers. The supplier decision
gives errors, missing mandatory objects, mismatched identities, overflow and conflicting producers
priority. Missing checks, disabled rules and absent file digests require manual review. Uncertain
import evidence and warnings also require review. The matrix distinguishes measured results for
identical bytes from examples and vendor guidance. Only a file can be assessed. No report
certifies a device, live bus operation or functional safety.

Device JSON schema version 1 includes tool, fileName, format, fileInfo, deviceInfo, commissioning
where applicable, objects in index order (subObjects by decimal sub-index), profile, validation,
assignments, identity, PDO and SRDO mappings, formulas and import evidence when supported.
Raw values remain strings. The source hash refers to the original bytes of an unchanged file.
New or modified models carry unsaved=true without a digest. Null properties are omitted.
This snapshot is for analysis, not a byte-preserving replacement for the source.
Review manufacturer details and embedded paths before sharing it.

## Reader diagnostics

Studio captures parser repairs from the same bytes used to open EDS, DCF, XDD
and XDC files. After a save, the report uses the saved text. The archive records
them in `validation.reader` with `validation.readerSource` set to `lastSavedSource`.
An empty array means no repairs. Both fields are absent when no source could
be checked. For edited documents this evidence describes the last saved file,
while validation findings describe the current model.

The device and supplier reports show the reader code, location, original value,
substitution and reason where available. Reader warnings require review and
reader errors require rework, independently of optional text validation rules.

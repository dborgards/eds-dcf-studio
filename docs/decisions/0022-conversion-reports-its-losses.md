# ADR 0022 — A conversion makes a new document and reports its losses from a read-back comparison

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-22 |
| Quality goals | Q2 Correctness, Q1 Usability |
| See also | [ADR 0003](0003-edsdcfnet-as-domain-model.md), [ADR 0015](0015-lossless-save-through-updatestring.md), [ADR 0021](0021-dcf-derived-as-a-new-document.md) |

## Context

EdsDcfNet reads EDS and XDD into `ElectronicDataSheet`, DCF and XDC into `DeviceConfigurationFile`.
It has no conversion between the INI and XML formats: writing a model in the other format is the
conversion, so no mapping is needed here. What the other format has no place for is silently left
out by its writer (modules, tools and vendor sections in XML; application process, several versions,
100 kbit/s or automatic bit rate and vendor texts in INI). A hand-kept list of these rules would be
wrong with the next release of the library.

## Decision

1. "Convert to …" offers the counterpart only (EDS and XDD, DCF and XDC). It writes the model as the
   editor has it in the target format and reads it back. What is read back is a new, unsaved
   document, which the library's writer saves (CR LF, UTF-8 without a byte-order mark). The source is
   not touched, so nothing is asked first.
2. The report is the difference between the source model and the read-back model, both written in the
   *source* format and compared section by section (INI) or element by element (XML). The canonical
   form of the writer keeps spelling and order out of it. Each entry says dropped, changed or added,
   the place as the source format spells it, and the object where there is one.
3. Two rules stand beside the comparison, each with a test against the library: comments of the
   source file (`;` lines, XML comments) are not in the model and are counted; and what the INI
   writer leaves unsaid about an array or record once `CompactSubObj` is expanded is not a loss.
4. One repair of the library's result: the sub-objects expanded from `CompactSubObj` get the
   `SubNumber` that the XML writer omits, or the converted file would not pass validation although its
   source does.
5. The report lives with the open document. It is not saved and not part of an export.

## Consequences

- A difference is only seen where the writer of the source format says something about it. A library
  that reads more, or writes more, changes the report without a change here.
- A converted XDD or XDC is a new document and can be edited until it is saved; then it is an opened
  XML file and read-only like any other.
- The new file is stamped as a new one (creation and modification date, `CreatedBy`, `ModifiedBy`),
  keeping version and revision where the format has them; CiA 311 has no place for the revision
  and the description, which the report names.

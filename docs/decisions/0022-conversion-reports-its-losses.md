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
4. The library's result is taken as it is; nothing is repaired.
5. The report lives with the open document. It is not saved with it. It can be exported (addendum below).

## Consequences

- A difference is only seen where the writer of the source format says something about it. A library
  that reads more, or writes more, changes the report without a change here.
- A converted XDD or XDC is a new document; once saved it is an opened XML file like any other.
- The new file is stamped as a new one (creation and modification date, `CreatedBy`, `ModifiedBy`),
  keeping version and revision where the format has them; CiA 311 has no place for the revision
  and the description, which the report names.

## Addendum, 2026-12-25: the report can be exported

"Export conversion report…" writes the differences as HTML or Markdown, by the rules of
[ADR 0009](0009-reports-as-plain-model-and-four-writers.md) and only for people: a difference is not a
finding, so there is no SARIF or JSON.

- The report tells the state **at the conversion**. The source with its path, whether it had unsaved
  changes, and the names of the objects are kept then, because both documents can be edited afterwards
  and the source can be closed. Only name, path and format of the new file are those of the export, as it can be saved as the other format.
- It can be exported as long as the converted document is open, also after it was saved. A document
  that is opened again has no report; converting the source again makes one.
- A conversion without differences can be exported too: that nothing was lost is worth keeping.

## Addendum, 2026-12-28: "Save as" converts too

Asked for by the maintainer. "Save as" offers the counterpart format as the second file type. A name with its
extension saves a conversion:

- The conversion is the one of "Convert to …", with the same report. When there are differences, a question
  lists all of them **before** anything is written, and Cancel leaves everything as it is. Without
  differences nothing is asked.
- The converted document opens in a tab of its own and belongs to the new file. The source keeps its tab, its
  file, its history and its unsaved changes, because the two are different documents from then on. This
  differs from "Save as" in the same format, where the tab goes over to the new file.
- A new EDS whose first save is an XDD is such a source too, as soon as something of it has no place in an
  XDD (before, it was saved without a word). The draft then stays in its tab, still to be saved
  as EDS. Without a difference the draft itself becomes the XDD.
- Any other extension is refused, as before.

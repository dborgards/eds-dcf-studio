# ADR 0023 — Two files are compared by what they say, in a view of their own

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-22 |
| Quality goals | Q1 Usability, Q2 Correctness |
| See also | [ADR 0011](0011-one-active-view.md), [ADR 0021](0021-dcf-derived-as-a-new-document.md), [ADR 0022](0022-conversion-reports-its-losses.md) |

## Context

"What changed?" between two revisions of an EDS, between an EDS and the DCF derived from it, or
between an EDS and its XDD. A line comparison answers none of the three: the order of sections and
the spelling of numbers differ without meaning anything, a DCF has keys an EDS has not, and an XDD
has no lines in common with an EDS at all.

## Decision

1. **Objects are paired by index and sub-index and compared attribute by attribute, on the model.**
   Values are compared by the number they stand for with their data type (`0x1F` and `31`, `0xFF`
   and `-1` of an INTEGER8, `$NODEID+0x200` and `$NODEID + 512`); absent and empty are the same.
   `SubNumber` and `CompactSubObj` are not compared, because they follow from the sub-objects. A
   test sets every attribute the library's model has and fails when one goes unnoticed.
2. **Every other section is compared in the library's canonical text**, with the comparison that
   already reports the losses of a conversion (ADR 0022). A section the library learns to read is
   covered without a change here.
3. **What a format has no place for is no difference.** For an INI and an XML file, both sides are
   brought into the INI model, the INI side by way of XML, so that both lack the same things.
   Between a device type and a configuration, `[DeviceComissioning]`, `LastEDS`, `Denotation`,
   `ParamRefd`, `UploadFile` and `DownloadFile` are left out, and `ParameterValue` is compared with
   the default value, evaluated for the node: what is left is what somebody configured. The view
   says when one of these rules applied.
4. **Each difference is of one of three kinds** — value, structure, descriptive text — and the
   filter is three switches. That covers "only values", "only structure" and "ignore descriptive
   text" without a list of modes.
5. **The comparison is the third view of the activity rail.** Each side is an open document, as it
   is in the editor, or a file that is read without opening it. The sides are "left" and "right",
   not "old" and "new": the application cannot know which is which. Entering the view compares again,
   since a document may have been edited; an unchanged result keeps rows, selection and scroll
   position.

## Alternatives considered

| Option | Why not |
| --- | --- |
| Compare the text, with tolerance for spelling | Order and the pairs of different formats remain; a difference could not be attributed to an object reliably. |
| Compare everything in the canonical text | Numbers keep their spelling there, and `$NODEID` against a configured value needs the model. |
| Two documents side by side with marks | Shows where to look, not what changed; for one changed value among 2 000 objects the user would still search. |
| Report what the other format cannot express | An EDS and its own XDD would differ in dozens of places. "Convert to …" has that report. |

## Consequences

- An EDS and the DCF or XDD made from it differ in the file information only, which a test checks for
  every template and every test file.
- A real difference in something only one of the two formats can say (`rwr`, the file revision) is
  not shown for that pair.
- `;` comment lines and XML comments are not compared; the `[Comments]` section is.
- The comparison runs on the UI thread, because the model of an open document belongs to the editor.

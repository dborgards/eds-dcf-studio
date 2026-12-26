# ADR 0007 — The source pane is a virtualized list of lines, linked to the selection by a section map

| | |
| --- | --- |
| Status | Accepted; point 4 amended by [ADR 0008](0008-problems-panel-one-list.md), point 5 replaced by point 6 |
| Date | 2026-12-20 |
| Quality goals | Q1 Usability, Q5 Maintainability |

## Context

Milestone M1 asks for "the file's text beside the structured view, selection in sync both ways".
The pane is read-only until editing arrives in M3. Files can have tens of thousands of lines. The
pane has to mark a range of lines (the selected object's section), scroll a line into sight, tell
which line was clicked, and mark lines with findings of the raw-text validator.

## Decision

1. **The pane is a virtualizing `ListBox` with one light row per line** (gutter marker, line
   number, text), like the object table ([ADR 0006](0006-object-table-without-a-data-grid.md)).
   Each line is a small view model with `IsHighlighted` and the finding marks; the pane's
   state lives in `SourceViewModel`, the link to the selection in `DocumentViewModel`.
2. **A `SourceMap` in Core links lines and objects.** It scans EDS/DCF text once into sections
   (name, header line, last entry) and maps them to index and sub-index, including the companion
   sections `[xxxxName]`, `[xxxxValue]`, `[xxxxDenotation]`, `[xxxxObjectLinks]`. It is pure and
   tested without any UI.
3. **The text and the model come from the same bytes.** `DeviceDocumentService` reads a file
   once, decodes it as EdsDcfNet does, and gives the text to the library
   (`ReadString` for INI, `ReadStreamAsync` for XML); the text is kept in
   `DeviceDocument.SourceText`.
4. **Findings come from `CanOpenIniValidator`,** behind `IDeviceDocumentService`, and only the
   ones with a line number are shown, in the gutter. They stayed apart from the model findings
   panel at first; ADR 0008 merges the two lists.
5. **XDD and XDC show their text without a link.** XML has no sections to map; nothing is faked.
   *(Replaced by point 6.)*
6. **XDD and XDC are linked by their elements (amendment, 2026-12-25).** `SourceMap.ParseXml` reads the text
   once with an `XmlReader` and keeps where each element begins and ends and where its attributes
   are. The lines of an object are those of its `CANopenObject`, sub-objects included; a line belongs to the
   innermost object on it, and to none where several objects share it, as in a file without line
   breaks. `SourceMap.LineOf` turns the path of a finding (`…Objects[0x1018].DefaultValue`,
   `DeviceInfo.VendorName`, `ApplicationProcess.ParameterList[2].UniqueId`) into the line of the
   attribute or element that holds the value. What the file lacks leads to the element it belongs in: a missing
   vendor name to `DeviceIdentity`, a missing object to `CANopenObjectList`. A path without a counterpart has no
   line. No validator reads the text of these files, so the gutter marks the lines of all findings of the document.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **AvaloniaEdit** (text editor control) | A further package with its own versions, and a text model with its own offsets and selection. Syntax colouring and editing are not needed for a read-only view; M3 may revisit it when the text becomes editable. |
| **One `TextBlock` or read-only `TextBox` with the whole text** | Layout cost grows with the file; marking a range, a gutter and per-line markers all need work-arounds. |
| **Parse sections with EdsDcfNet's reader** | The reader loads a model and drops what it does not interpret; it does not keep line numbers. The map has to describe the text the user has, including text that fails validation. |
| **`XDocument` with line information** (for XDD and XDC) | It knows where an element begins, but not where it ends, and the section mark needs both. |
| **Line numbers from EdsDcfNet's XML reader** | Its findings come from the model, which also exists without a file and changes with every edit. The studio has the text a save would write at hand and can look the place up there. |

## Consequences

**Good**

- No new dependency; rows beyond the viewport do not exist, so a large file costs the line
  view models (a few small objects per line) and one scan.
- The mapping is covered by plain unit tests; the two directions of the link are tested in
  the Presentation layer.

**Bad**

- No text selection or copy inside the pane, no search in the text, no syntax colours.
- Long lines scroll sideways, and the gutter scrolls with them.
- The line view models are built when the source is first shown and again after a save, not
  incrementally. Measured on a synthetic EDS of 54 000 lines and 6 000 objects: reading the file
  about 210 ms, building the lines, the section map and the findings about 150 ms (the scan of
  the map alone 13 ms).

Revisit when the text becomes editable (M3).

# ADR 0048 — Every report for people has a PDF, written by the App layer from one plain document

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-26 |
| Quality goals | Q1 Usability, Q5 Maintainability |

## Context

The target matrix ([ADR 0047](0047-target-matrix-and-reports.md)) can be exported as PDF, the other
reports only as HTML and Markdown. A PDF is what people pass on and archive, and one report that has it
while the others do not is a difference nobody can explain. The matrix in turn had no Markdown, which
tickets, pull requests and tools that read text handle best.

## Decision

1. **HTML, Markdown and PDF for every report for people.** SARIF, JSON and CSV stay where they are.
2. **One plain document in Core.** `ReportDocument` holds title, facts and sections with texts and a
   table. Each format class turns its report into one (`Document(report)`), beside `Render`, which stays
   the function for the text formats.
3. **One writer in the App layer.** `ReportPdf` implements `IReportPdf` of Presentation with SkiaSharp,
   which Avalonia brings along: no new package, and Core and Presentation stay free of drawing.
   `PdfPages` has the fonts, line breaks and page breaks; the matrix keeps its own page layout on it.
4. **The PDF says what the Markdown says.** Tests compare the document of every report with its Markdown.

## Alternatives considered

| Option | Why not |
| --- | --- |
| PDF for the matrix only | The other reports are passed on just as much. |
| No PDF, print the HTML from a browser | One more program and step, and the result differs with the browser. |
| A PDF library | A dependency with a licence to follow, for pages of texts and tables that Skia can write. |
| PDF in Core | Core would need a drawing library and fonts. |

## Consequences

- A new report for people needs `Document(report)` for its PDF, no page layout.
- The fonts are those of the computer, so the same report can break its lines differently elsewhere.
- The PDF has no tags for screen readers; the HTML is the accessible form.

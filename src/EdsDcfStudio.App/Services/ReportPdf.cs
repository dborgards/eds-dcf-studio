using EdsDcfStudio.App.Views;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Services;
using SkiaSharp;

namespace EdsDcfStudio.App.Services;

/// <summary>Writes a report as PDF with Skia, which draws the user interface too.</summary>
internal sealed class ReportPdf : IReportPdf
{
    private const float LineHeight = 10.5f;
    private const float Padding = 4;

    // From the baseline of a text to the top of a row in its place.
    private const float Rise = 6;
    private const float TableWidth = PdfPages.Width - 2 * PdfPages.Left;
    private static readonly SKColor Head = new(214, 228, 230);
    private static readonly SKColor Stripe = new(243, 247, 248);

    /// <inheritdoc />
    public byte[] Write(ReportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        using var pages = new PdfPages(document.Title);
        SKFont body = pages.Font(10);
        SKFont label = pages.Font(10, bold: true);
        SKFont heading = pages.Font(13, bold: true);

        if (pages.IsTitleCut)
        {
            pages.Paragraph(document.Title, PdfPages.Left, label);
        }

        float values = PdfPages.Left + 14 + document.Facts.Select(f => pages.Measure(f.Name, label)).DefaultIfEmpty().Max();
        foreach ((string name, string value) in document.Facts)
        {
            if (pages.Y > PdfPages.Bottom)
            {
                pages.StartPage();
            }

            pages.Draw(name, PdfPages.Left, label, PdfPages.Teal);
            pages.Paragraph(value, values, body);
        }

        foreach (ReportSection section in document.Sections)
        {
            pages.Y += 10;

            // A heading stays with what follows it.
            if (pages.Y > PdfPages.Bottom - 50)
            {
                pages.StartPage();
            }

            if (section.Title.Length > 0)
            {
                foreach (string line in pages.Wrap(section.Title, heading, TableWidth))
                {
                    pages.Line(line, PdfPages.Left, heading, PdfPages.Teal);
                }

                pages.Y += 3;
            }

            foreach (string text in section.Texts)
            {
                pages.Paragraph(text, PdfPages.Left, body);
            }

            if (section.Heads.Count > 0)
            {
                Table(pages, section);
            }
        }

        return pages.Finish();
    }

    private static void Table(PdfPages pages, ReportSection section)
    {
        SKFont font = pages.Font(8);
        SKFont bold = pages.Font(8, bold: true);
        float[] widths = Widths([.. section.Heads.Select((head, i) => Math.Max(
            pages.Measure(head, bold),
            section.Rows.SelectMany(r => r[i].ReplaceLineEndings("\n").Split('\n')).Select(line => pages.Measure(line, font)).DefaultIfEmpty().Max()) + 2 * Padding + 1)]);
        IReadOnlyList<string>[] heads = Cells(section.Heads, bold);

        // Y is the top of a row here, not a baseline.
        pages.Y -= Rise;
        int headLines = heads.Max(c => c.Count), pageLines = PageLines(headLines);
        int first = section.Rows.Count > 0 ? Cells(section.Rows[0], font).Max(c => c.Count) : 0;

        // The heads go to the next page with the first row.
        if (LinesBelow(pages.Y + headLines * LineHeight + Padding) < Math.Min(first, pageLines))
        {
            pages.StartPage();
            pages.Y -= Rise;
        }

        Row(heads, bold, Head);
        bool striped = false;
        foreach (IReadOnlyList<string> row in section.Rows)
        {
            IReadOnlyList<string>[] cells = Cells(row, font);
            int lines = cells.Max(c => c.Count);

            // A row stays together, unless no page is long enough for it.
            int done = 0;
            while (done < lines)
            {
                int fits = LinesBelow(pages.Y);
                if (fits < Math.Min(lines - done, pageLines))
                {
                    pages.StartPage();
                    pages.Y -= Rise;
                    Row(heads, bold, Head);
                    continue;
                }

                int take = Math.Min(fits, lines - done);
                Row([.. cells.Select(c => (IReadOnlyList<string>)[.. c.Skip(done).Take(take)])], font, striped ? Stripe : SKColors.White, take);
                done += take;
            }

            striped = !striped;
        }

        pages.Y += 14;

        IReadOnlyList<string>[] Cells(IReadOnlyList<string> texts, SKFont with)
            => [.. texts.Select((text, i) => pages.Wrap(text, with, widths[i] - 2 * Padding))];

        void Row(IReadOnlyList<string>[] cells, SKFont with, SKColor back, int lines = 0)
        {
            float top = pages.Y, x = PdfPages.Left;
            float height = Math.Max(lines, cells.Max(c => c.Count)) * LineHeight + Padding;
            pages.Fill(x, top, widths.Sum(), height, back);
            for (int i = 0; i < cells.Length; i++)
            {
                pages.Y = top + LineHeight - 0.5f;
                foreach (string line in cells[i])
                {
                    pages.Draw(line, x + Padding, with, PdfPages.Black);
                    pages.Y += LineHeight;
                }

                x += widths[i];
            }

            pages.Y = top + height;
        }
    }

    /// <summary>How many lines of a row a page has room for below the heads.</summary>
    /// <param name="heads">The number of lines of the heads.</param>
    internal static int PageLines(int heads) => LinesBelow(PdfPages.Top - Rise + heads * LineHeight + Padding);

    // How many lines of a row have room between its top and the end of the page.
    private static int LinesBelow(float top) => (int)((PdfPages.Bottom + Rise - top - Padding) / LineHeight);

    /// <summary>
    /// Shares the page among the columns: a column that needs less than an equal share gets what it
    /// needs, and the others share the rest.
    /// </summary>
    /// <param name="wanted">The width each column needs so that no line breaks.</param>
    internal static float[] Widths(float[] wanted)
    {
        float rest = TableWidth;
        var widths = new float[wanted.Length];
        int open = wanted.Length;
        foreach (int column in Enumerable.Range(0, wanted.Length).OrderBy(i => wanted[i]))
        {
            widths[column] = Math.Min(wanted[column], rest / open);
            rest -= widths[column];
            open--;
        }

        return widths;
    }
}

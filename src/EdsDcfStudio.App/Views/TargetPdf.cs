using EdsDcfStudio.Core.Reports;
using SkiaSharp;

namespace EdsDcfStudio.App.Views;

/// <summary>A4 landscape. Keep the matrix together and paginate evidence separately.</summary>
internal static class TargetPdf
{
    private const float Left = PdfPages.Left;
    private const float First = 280;
    private const float Column = 59;

    public static byte[] Write(TargetMatrix matrix)
    {
        using var pages = new PdfPages("Target compatibility");
        SKFont body = pages.Font(10);
        SKFont heading = pages.Font(10, bold: true);
        SKFont small = pages.Font(9);
        SKColor teal = PdfPages.Teal;
        foreach (var (label, value) in TargetReportWriter.Facts(matrix))
        {
            pages.Draw(label, Left, heading, teal);
            pages.Paragraph(value, 108, body);
        }

        pages.Y += 5;
        pages.Paragraph(TargetReportWriter.Legend, Left, body);
        pages.Y += 14;
        pages.Draw("Target", Left, heading, teal);
        for (int i = 0; i < TargetMatrix.Features.Count; i++)
        {
            pages.Draw(TargetMatrix.Features[i], First + i * Column, heading, teal);
        }

        pages.Y += 21;
        int line = 0;
        foreach (var row in matrix.Rows)
        {
            if (line++ % 2 == 0)
            {
                pages.Fill(Left - 4, pages.Y - 14, PdfPages.Width - 2 * Left + 8, 21, new(236, 243, 244));
            }

            SKFont label = pages.Font(small.Size * Math.Min(1f, (First - Left - 8) / pages.Measure(row.Target.Name, small)));
            pages.Draw(row.Target.Name, Left, label, PdfPages.Black);
            for (int i = 0; i < row.Cells.Count; i++)
            {
                string status = row.Cells[i].Status;
                SKColor color = status switch
                {
                    "problem" => new(174, 33, 28),
                    "risk" => new(138, 82, 0),
                    "match" => teal,
                    _ => new(87, 105, 118),
                };
                pages.Draw(status, First + i * Column, status == "unknown" ? small : heading, color);
            }

            pages.Y += 21;
        }

        pages.StartPage();
        foreach (var row in matrix.Rows)
        {
            if (pages.Y > PdfPages.Height - 84)
            {
                pages.StartPage();
            }

            pages.Line(row.Target.Name, Left, heading, teal);
            foreach (string detail in TargetReportWriter.Details(row))
            {
                pages.Paragraph(detail, Left + 9, body);
            }

            pages.Y += 12;
        }

        return pages.Finish();
    }
}

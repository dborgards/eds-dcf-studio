using EdsDcfStudio.Core.Reports;
using SkiaSharp;

namespace EdsDcfStudio.App.Views;

/// <summary>A4 landscape. Keep the matrix together and paginate evidence separately.</summary>
internal static class TargetPdf
{
    private const float Width = 842;
    private const float Height = 595;
    private const float Left = 30;
    private const float First = 280;
    private const float Column = 59;

    public static byte[] Write(TargetMatrix matrix)
    {
        using var buffer = new MemoryStream();
        using var document = SKDocument.CreatePdf(buffer) ?? throw new IOException("PDF");
        using var ink = new SKPaint { IsAntialias = true };
        // A missing family may resolve to an empty typeface on minimal Linux installations.
        using var regular = SKFontManager.Default.MatchCharacter('A') ?? throw new IOException("PDF font");
        using var bold = SKTypeface.FromFamilyName(regular.FamilyName, SKFontStyle.Bold);
        using var body = new SKFont(regular, 10);
        using var heading = new SKFont(bold is { GlyphCount: > 0 } ? bold : regular, 10);
        using var title = new SKFont(bold is { GlyphCount: > 0 } ? bold : regular, 17);
        using var small = new SKFont(regular, 9);
        SKColor black = new(27, 47, 60);
        SKColor teal = new(0, 93, 88);
        int page = 0;
        float y = 0;
        SKCanvas canvas = null!;

        void Draw(string value, float x, SKFont font, SKColor color)
        {
            ink.Color = color;
            canvas.DrawText(value, x, y, SKTextAlign.Left, font, ink);
        }

        void StartPage()
        {
            if (page > 0)
            {
                document.EndPage();
            }

            page++;
            canvas = document.BeginPage(Width, Height);
            y = 37;
            Draw("Target compatibility", Left, title, teal);
            Draw($"EdsDcf Studio   /   {page}", 710, heading, black);
            y += 24;
        }

        void Line(string text, float x, SKFont font, SKColor color)
        {
            if (y > Height - 28)
            {
                StartPage();
            }

            // Keep searchable Unicode text, falling back only for missing glyphs.
            if (font.ContainsGlyphs(text))
            {
                Draw(text, x, font, color);
            }
            else
            {
                foreach (var rune in text.EnumerateRunes())
                {
                    string value = rune.ToString();
                    using var face = font.ContainsGlyphs(value) ? null : SKFontManager.Default.MatchCharacter(rune.Value);
                    using var fallback = face is null ? null : new SKFont(face, font.Size);
                    var current = fallback ?? font;
                    Draw(value, x, current, color);
                    x += current.MeasureText(value);
                }
            }

            y += 14;
        }

        void Paragraph(string value, float x)
        {
            foreach (string part in value.ReplaceLineEndings("\n").Split('\n'))
            {
                Wrap(part, x);
            }
        }

        void Wrap(string rest, float x)
        {
            while (rest.Length > 0)
            {
                int count = Math.Min(156, rest.Length);
                while (count > 1 && body.MeasureText(rest.AsSpan(0, count)) > Width - Left - x)
                {
                    count--;
                }

                if (count < rest.Length)
                {
                    if (rest.LastIndexOf(' ', count - 1, count) is > 0 and var split)
                    {
                        count = split;
                    }

                    if (char.IsHighSurrogate(rest[count - 1]))
                    {
                        count = count > 1 ? count - 1 : 2;
                    }
                }

                Line(rest[..count], x, body, black);
                rest = rest[count..].TrimStart();
            }
        }

        StartPage();
        foreach (var (label, value) in TargetReportWriter.Facts(matrix))
        {
            Draw(label, Left, heading, teal);
            Paragraph(value, 108);
        }

        y += 5;
        Paragraph(TargetReportWriter.Legend, Left);
        y += 14;
        Draw("Target", Left, heading, teal);
        for (int i = 0; i < TargetMatrix.Features.Count; i++)
        {
            Draw(TargetMatrix.Features[i], First + i * Column, heading, teal);
        }

        y += 21;
        int line = 0;
        foreach (var row in matrix.Rows)
        {
            if (line++ % 2 == 0)
            {
                ink.Color = new(236, 243, 244);
                canvas.DrawRect(Left - 4, y - 14, Width - 2 * Left + 8, 21, ink);
            }

            using var label = new SKFont(regular, small.Size * Math.Min(1f, (First - Left - 8) / small.MeasureText(row.Target.Name)));
            Draw(row.Target.Name, Left, label, black);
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
                Draw(status, First + i * Column, status == "unknown" ? small : heading, color);
            }

            y += 21;
        }

        StartPage();
        foreach (var row in matrix.Rows)
        {
            if (y > Height - 84)
            {
                StartPage();
            }

            Line(row.Target.Name, Left, heading, teal);
            foreach (string detail in TargetReportWriter.Details(row))
            {
                Paragraph(detail, Left + 9);
            }

            y += 12;
        }

        document.EndPage();
        document.Close();
        return buffer.ToArray();
    }
}

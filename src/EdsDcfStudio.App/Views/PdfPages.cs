using System.Text;
using SkiaSharp;

namespace EdsDcfStudio.App.Views;

/// <summary>
/// The A4 landscape pages of a PDF: fonts with a fallback for missing glyphs, line breaks and page
/// breaks. The text stays searchable.
/// </summary>
internal sealed class PdfPages : IDisposable
{
    public const float Width = 842;
    public const float Height = 595;
    public const float Left = 30;
    public const float Top = 61;
    public const float Bottom = Height - 28;
    private const float PageNumber = 710;
    private const float TitleWidth = PageNumber - Left - 12;
    public static readonly SKColor Black = new(27, 47, 60);
    public static readonly SKColor Teal = new(0, 93, 88);

    private readonly MemoryStream _buffer = new();
    private readonly SKDocument _document;
    private readonly SKPaint _ink = new() { IsAntialias = true };
    private readonly SKTypeface _regular;
    private readonly SKTypeface _bold;
    private readonly Dictionary<Rune, SKTypeface?> _fallbacks = [];
    private readonly List<SKFont> _fonts = [];
    private readonly string _title;
    private readonly SKFont _titleFont;
    private readonly SKFont _pageFont;
    private SKCanvas _canvas = null!;
    private int _page;

    /// <summary>Begins with the first page.</summary>
    /// <param name="title">The title, at the top of every page.</param>
    /// <exception cref="IOException">There is no font to write with.</exception>
    public PdfPages(string title)
    {
        _title = title;
        // A missing family may resolve to an empty typeface on minimal Linux installations.
        _regular = SKFontManager.Default.MatchCharacter('A') ?? throw new IOException("PDF font");
        _bold = SKTypeface.FromFamilyName(_regular.FamilyName, SKFontStyle.Bold);
        _document = SKDocument.CreatePdf(_buffer, new SKDocumentPdfMetadata { Title = title, Creator = "EdsDcf Studio" });
        _titleFont = Font(17, bold: true);
        _pageFont = Font(10, bold: true);
        StartPage();
    }

    /// <summary>Whether the title is longer than its line, so that the pages show its beginning only.</summary>
    public bool IsTitleCut => Measure(_title, _titleFont) > TitleWidth;

    /// <summary>The baseline of the next line.</summary>
    public float Y { get; set; }

    /// <summary>A font of the family of the document.</summary>
    /// <param name="size">Its size in points.</param>
    /// <param name="bold">Whether it is bold, where the family has it.</param>
    public SKFont Font(float size, bool bold = false)
    {
        var font = new SKFont(bold && _bold.GlyphCount > 0 ? _bold : _regular, size);
        _fonts.Add(font);
        return font;
    }

    /// <summary>Goes on with a new page.</summary>
    public void StartPage()
    {
        if (_page > 0)
        {
            _document.EndPage();
        }

        _page++;
        _canvas = _document.BeginPage(Width, Height);
        Y = 37;
        Draw(IsTitleCut ? Wrap(_title, _titleFont, TitleWidth - 12)[0] + "…" : _title, Left, _titleFont, Teal);
        Draw($"EdsDcf Studio   /   {_page}", PageNumber, _pageFont, Black);
        Y = Top;
    }

    /// <summary>Fills a rectangle.</summary>
    public void Fill(float x, float top, float width, float height, SKColor color)
    {
        _ink.Color = color;
        _canvas.DrawRect(x, top, width, height, _ink);
    }

    /// <summary>Draws one line at <see cref="Y"/>, without moving it.</summary>
    public void Draw(string text, float x, SKFont font, SKColor color)
    {
        _ink.Color = color;
        foreach ((string run, SKFont runFont) in Runs(text, font))
        {
            _canvas.DrawText(run, x, Y, SKTextAlign.Left, runFont, _ink);
            x += runFont.MeasureText(run);
        }
    }

    /// <summary>Draws one line and moves on, to a new page where this one is full.</summary>
    public void Line(string text, float x, SKFont font, SKColor color)
    {
        if (Y > Bottom)
        {
            StartPage();
        }

        Draw(text, x, font, color);
        Y += 14;
    }

    /// <summary>Draws a text of any length up to the right margin.</summary>
    public void Paragraph(string text, float x, SKFont font)
    {
        foreach (string line in Wrap(text, font, Width - Left - x))
        {
            Line(line, x, font, Black);
        }
    }

    /// <summary>The width of a line, with the glyphs that come from another font.</summary>
    public float Measure(string text, SKFont font) => Runs(text, font).Sum(r => r.Font.MeasureText(r.Text));

    /// <summary>
    /// Breaks a text into lines of <paramref name="width"/>: at its own line breaks, at spaces, and
    /// inside a word that is longer than a line. An empty text has one empty line.
    /// </summary>
    public IReadOnlyList<string> Wrap(string text, SKFont font, float width)
    {
        List<string> lines = [];
        foreach (string part in text.ReplaceLineEndings("\n").Split('\n'))
        {
            string rest = part;
            while (Measure(rest, font) > width)
            {
                int count = Fitting(rest, font, width);
                if (count < rest.Length && rest.LastIndexOf(' ', count) is > 0 and var space)
                {
                    count = space;
                }

                lines.Add(rest[..count].TrimEnd());
                rest = rest[count..].TrimStart();
            }

            if (rest.Length > 0 || part.Length == 0)
            {
                lines.Add(rest);
            }
        }

        return lines;
    }

    /// <summary>Ends the last page.</summary>
    /// <returns>The bytes of the file.</returns>
    public byte[] Finish()
    {
        _document.EndPage();
        _document.Close();
        return _buffer.ToArray();
    }

    public void Dispose()
    {
        _document.Dispose();
        _fonts.ForEach(f => f.Dispose());
        foreach (SKTypeface? face in _fallbacks.Values)
        {
            face?.Dispose();
        }

        _bold.Dispose();
        _regular.Dispose();
        _ink.Dispose();
        _buffer.Dispose();
    }

    // The number of characters that fit, at least one, and no half of a pair.
    private int Fitting(string text, SKFont font, float width)
    {
        int count = 0;
        float used = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            used += Measure(rune.ToString(), font);
            if (used > width && count > 0)
            {
                break;
            }

            count += rune.Utf16SequenceLength;
        }

        return count;
    }

    // Mostly the whole text in its font; only where glyphs are missing one run for each character.
    private IEnumerable<(string Text, SKFont Font)> Runs(string text, SKFont font)
    {
        if (font.ContainsGlyphs(text))
        {
            yield return (text, font);
            yield break;
        }

        foreach (Rune rune in text.EnumerateRunes())
        {
            string value = rune.ToString();
            if (font.ContainsGlyphs(value) || Fallback(rune) is not { } face)
            {
                yield return (value, font);
                continue;
            }

            using var other = new SKFont(face, font.Size);
            yield return (value, other);
        }
    }

    private SKTypeface? Fallback(Rune rune)
    {
        if (!_fallbacks.TryGetValue(rune, out SKTypeface? face))
        {
            face = SKFontManager.Default.MatchCharacter(rune.Value);
            _fallbacks.Add(rune, face);
        }

        return face;
    }
}

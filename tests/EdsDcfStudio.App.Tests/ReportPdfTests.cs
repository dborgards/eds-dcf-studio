using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using EdsDcfStudio.App.Services;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.App.Tests;

public sealed partial class ReportPdfTests
{
    private static ReportDocument Document(int rows, string cell = "value", string title = "Report")
        => new(title, [("File", "device.eds"), ("Note", new string('x', 400))],
        [
            new ReportSection("Section", ["A text."]) { Heads = ["Object", "Name"], Rows = [.. Enumerable.Range(0, rows).Select(i => new[] { $"0x{i:X4}", cell })] },
            new ReportSection(string.Empty, ["The end."]),
        ]);

    [GeneratedRegex("/Type /Page\\b(?!s)")]
    private static partial Regex Page { get; }

    private static int Pages(ReportDocument document)
    {
        string pdf = Encoding.Latin1.GetString(new ReportPdf().Write(document));
        pdf.Should().StartWith("%PDF-").And.Contain("%%EOF");
        return Page.Count(pdf);
    }

    [AvaloniaFact]
    public void A_long_table_goes_on_with_a_new_page()
    {
        Pages(Document(3)).Should().Be(1);
        Pages(Document(200)).Should().BeInRange(5, 8);
    }

    [AvaloniaFact]
    public void A_row_longer_than_a_page_is_split()
        => Pages(Document(1, string.Join('\n', Enumerable.Repeat("line", 120)))).Should().BeInRange(3, 4);

    // The fills of a colour in the page contents: one for each head or striped part of a row.
    private static int Fills(ReportDocument document, string color)
    {
        byte[] pdf = new ReportPdf().Write(document);
        string raw = Encoding.Latin1.GetString(pdf);
        int count = 0;
        for (int at = raw.IndexOf("stream\n", StringComparison.Ordinal); at >= 0; at = raw.IndexOf("stream\n", at + 7, StringComparison.Ordinal))
        {
            if (at >= 3 && raw.AsSpan(at - 3, 3).SequenceEqual("end") || pdf[at + 7] != 0x78)
            {
                continue;
            }

            using var data = new ZLibStream(new MemoryStream(pdf, at + 7, pdf.Length - at - 7), CompressionMode.Decompress);
            using var text = new StreamReader(data, Encoding.Latin1);
            count += Regex.Count(text.ReadToEnd(), color);
        }

        return count;
    }

    private const string HeadColor = @"\.839\d* \.894\d* \.90\d* rg";
    private const string StripeColor = @"\.95\d* \.96\d* \.97\d* rg";

    [AvaloniaFact]
    public void The_heads_of_a_table_never_stand_alone_at_the_end_of_a_page()
    {
        for (int lines = 1; lines <= 40; lines++)
        {
            var document = new ReportDocument("Report", [], [new ReportSection("", [.. Enumerable.Repeat("text", lines)]) { Heads = ["Object"], Rows = [["one\ntwo"]] }]);

            Fills(document, HeadColor).Should().Be(1, "{0} lines stand above the table", lines);
        }
    }

    [AvaloniaFact]
    public void A_row_that_fills_a_page_is_not_split()
    {
        // How much is left below the short row depends on the height of the heads.
        for (int heads = 1; heads <= 12; heads++)
        {
            int fits = ReportPdf.PageLines(heads);
            string[] Row(int lines) => [string.Join('\n', Enumerable.Repeat("line", lines))];
            ReportDocument Rows(int last) => new("Report", [], [new ReportSection("", []) { Heads = Row(heads), Rows = [Row(fits), Row(fits), Row(1), Row(last)] }]);

            // The second and the fourth row are striped.
            Fills(Rows(fits), StripeColor).Should().Be(2, "the heads have {0} lines", heads);
            Fills(Rows(fits + 1), StripeColor).Should().Be(3, "the heads have {0} lines", heads);
        }
    }

    [AvaloniaFact]
    public void A_report_without_facts_and_rows_and_with_a_long_title_is_written()
        => Pages(new ReportDocument(string.Join(' ', Enumerable.Repeat("long", 60)), [], [new ReportSection("Empty", []) { Heads = ["Object"] }])).Should().Be(1);

    [AvaloniaFact]
    public void Many_facts_and_sections_break_at_the_end_of_the_page()
        => Pages(new ReportDocument("Report", [.. Enumerable.Repeat(("Note", "text"), 45)], [.. Enumerable.Repeat(new ReportSection("Title", ["text"]), 20)])).Should().BeInRange(3, 5);

    [Fact]
    public void Narrow_columns_get_what_they_need_and_the_others_share_the_rest()
    {
        ReportPdf.Widths([50, 60]).Should().Equal(50, 60);
        ReportPdf.Widths([2000, 82, 900]).Should().Equal(350, 82, 350);
    }

    [AvaloniaFact]
    public void Lines_break_at_spaces_and_inside_long_words_and_keep_every_character()
    {
        using var pages = new PdfPages("Report");
        var font = pages.Font(10);

        pages.Wrap("one two three", font, pages.Measure("one two", font) + 1).Should().Equal("one two", "three");
        pages.Wrap("a\r\n\nb", font, 100).Should().Equal("a", "", "b");
        pages.Wrap("wide", font, 0.1f).Should().Equal("w", "i", "d", "e");

        // No half of a surrogate pair, whether or not a font has the character.
        string text = "設備" + string.Concat(Enumerable.Repeat("\U0001F600", 20)) + "\U0010FFFD";
        var lines = pages.Wrap(text, font, 60);
        lines.Count.Should().BeGreaterThan(1);
        string.Concat(lines).Should().Be(text);
        lines.Should().OnlyContain(l => !char.IsLowSurrogate(l.First()) && !char.IsHighSurrogate(l.Last()));
        pages.Line(text, 30, font, PdfPages.Black);
        pages.Finish().Should().NotBeEmpty();
    }
}

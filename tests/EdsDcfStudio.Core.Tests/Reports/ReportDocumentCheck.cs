using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Core.Tests.Reports;

/// <summary>What the PDF is made of has to say what the Markdown of the same report says.</summary>
internal static class ReportDocumentCheck
{
    public static void ShouldSayWhat(this ReportDocument document, string markdown)
    {
        string[] lines = markdown.Split('\n');
        lines[0].Should().Be("# " + MarkdownReportWriter.Escape(document.Title));
        lines.Where(l => l.StartsWith("- **", StringComparison.Ordinal)).Should()
            .Equal(document.Facts.Select(f => $"- **{f.Name}:** {MarkdownReportWriter.Escape(f.Value)}"));
        lines.Where(l => l.StartsWith("## ", StringComparison.Ordinal)).Should()
            .Equal(document.Sections.Where(s => s.Title.Length > 0).Select(s => "## " + MarkdownReportWriter.Escape(s.Title)));
        foreach (string text in document.Sections.SelectMany(s => s.Texts))
        {
            markdown.Should().Contain(MarkdownReportWriter.Escape(text));
        }

        // Every table has its heads and a line below them.
        ReportSection[] tables = [.. document.Sections.Where(s => s.Heads.Count > 0)];
        string[] rows = [.. lines.Where(l => l.StartsWith("| ", StringComparison.Ordinal))];
        IReadOnlyList<string>[] expected = [.. tables.SelectMany(t => new[] { t.Heads, [.. t.Heads.Select(_ => "---")] }.Concat(t.Rows))];
        rows.Should().HaveCount(expected.Length);
        for (int i = 0; i < rows.Length; i++)
        {
            foreach (string part in expected[i].SelectMany(cell => cell.Split('\n', StringSplitOptions.RemoveEmptyEntries)))
            {
                // A rule code stands in backticks there, where nothing is escaped.
                rows[i].Should().ContainAny(MarkdownReportWriter.Escape(part), $"`{part}`");
            }
        }

        tables.Should().OnlyContain(t => t.Rows.All(r => r.Count == t.Heads.Count));
    }
}

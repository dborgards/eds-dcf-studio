using System.Text;

namespace EdsDcfStudio.Core.Reports;

/// <summary>One table of a report that is made for a documentation.</summary>
/// <param name="Title">Its heading.</param>
/// <param name="Heads">The heads of its columns.</param>
/// <param name="Rows">Its rows, each with one text per column.</param>
internal sealed record ReportTable(string Title, IReadOnlyList<string> Heads, IEnumerable<string[]> Rows);

/// <summary>Writes a title, some facts and tables as HTML or Markdown, with <c>\n</c> line endings.</summary>
internal static class TableReportWriter
{
    /// <summary>One self-contained page.</summary>
    /// <param name="title">The title.</param>
    /// <param name="facts">What the report is about.</param>
    /// <param name="tables">The tables.</param>
    /// <param name="empty">What it says without any table.</param>
    public static string Html(string title, IReadOnlyList<(string Name, string Value)> facts, IReadOnlyList<ReportTable> tables, string empty)
    {
        var html = new StringBuilder();
        HtmlReportWriter.AppendStart(html, title);
        html.Append("<dl>\n");
        foreach ((string name, string value) in facts)
        {
            HtmlReportWriter.Fact(html, name, value);
        }

        html.Append("</dl>\n");
        if (tables.Count == 0)
        {
            html.Append("<p class=\"summary\">").Append(HtmlReportWriter.Encode(empty)).Append("</p>\n");
        }

        foreach (ReportTable table in tables)
        {
            html.Append("<h2>").Append(HtmlReportWriter.Encode(table.Title)).Append("</h2>\n<table>\n<thead>\n<tr>");
            foreach (string head in table.Heads)
            {
                html.Append("<th>").Append(head).Append("</th>");
            }

            html.Append("</tr>\n</thead>\n<tbody>\n");
            foreach (string[] row in table.Rows)
            {
                html.Append("<tr>");
                foreach (string cell in row)
                {
                    html.Append("<td>").Append(HtmlReportWriter.Encode(cell)).Append("</td>");
                }

                html.Append("</tr>\n");
            }

            html.Append("</tbody>\n</table>\n");
        }

        return html.Append("</body>\n</html>\n").ToString();
    }

    /// <summary>The same as Markdown.</summary>
    /// <param name="title">The title.</param>
    /// <param name="facts">What the report is about.</param>
    /// <param name="tables">The tables.</param>
    /// <param name="empty">What it says without any table.</param>
    public static string Markdown(string title, IReadOnlyList<(string Name, string Value)> facts, IReadOnlyList<ReportTable> tables, string empty)
    {
        var text = new StringBuilder();
        text.Append("# ").Append(MarkdownReportWriter.Escape(title)).Append("\n\n");
        foreach ((string name, string value) in facts)
        {
            text.Append("- **").Append(name).Append(":** ").Append(MarkdownReportWriter.Escape(value)).Append('\n');
        }

        if (tables.Count == 0)
        {
            text.Append('\n').Append(empty).Append('\n');
        }

        foreach (ReportTable table in tables)
        {
            text.Append("\n## ").Append(table.Title).Append("\n\n| ").AppendJoin(" | ", table.Heads).Append(" |\n|");
            text.Insert(text.Length, " --- |", table.Heads.Count).Append('\n');
            foreach (string[] row in table.Rows)
            {
                text.Append("| ").AppendJoin(" | ", row.Select(MarkdownReportWriter.Escape)).Append(" |\n");
            }
        }

        return text.ToString();
    }
}

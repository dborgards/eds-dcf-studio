using System.Globalization;
using System.Text;
using EdsDcfStudio.Core.Comparison;

namespace EdsDcfStudio.Core.Reports;

/// <summary>Writes a <see cref="ComparisonReport"/> as Markdown: the facts, a summary and a table with one row for each attribute.</summary>
internal static class ComparisonMarkdownReportWriter
{
    public static string Write(ComparisonReport report)
    {
        var text = new StringBuilder();
        text.Append("# Comparison: ").Append(Escape(report.Left.FileName)).Append(" and ").Append(Escape(report.Right.FileName)).Append("\n\n");
        text.Append("- **Left:** ").Append(Escape(report.Left.Description)).Append('\n');
        text.Append("- **Right:** ").Append(Escape(report.Right.Description)).Append('\n');
        if (report.LeftOut.Length > 0)
        {
            text.Append("- **Not shown:** ").Append(report.LeftOut).Append('\n');
        }

        foreach (string note in report.Notes)
        {
            text.Append("- **Note:** ").Append(note).Append('\n');
        }

        text.Append("- **Tool:** ").Append(Escape(report.ToolName)).Append(' ').Append(Escape(report.ToolVersion)).Append('\n');
        text.Append("- **Generated:** ").Append(report.GeneratedAtText).Append("\n\n");
        text.Append("**Summary:** ").Append(report.Summary).Append('\n');
        if (report.CompatibilitySummary is { } compatibility)
        {
            text.Append("\n**Compatibility:** ").Append(Escape(compatibility)).Append('\n');
        }

        if (report.Configurations.Count > 0)
        {
            text.Append("\n| Configuration | Verdict |\n| --- | --- |\n");
            foreach (RatedConfiguration configuration in report.Configurations)
            {
                text.Append("| ").Append(Escape(configuration.Description)).Append(" | ").Append(Escape(report.VerdictOf(configuration))).Append(" |\n");
            }
        }

        if (report.Entries.Count == 0)
        {
            return text.ToString();
        }

        bool rated = report.Compatibility is not null;
        text.Append("\n| Difference | Index | Name | Attribute | Left | Right |").Append(rated ? " Rating | Why |\n" : "\n");
        text.Append("| --- | --- | --- | --- | --- | --- |").Append(rated ? " --- | --- |\n" : "\n");
        foreach (ComparisonEntry entry in report.Entries)
        {
            string start = $"| {ComparisonReport.KindText(entry.Kind)} | {entry.Address} | {Escape(ComparisonReport.NameText(entry))} | ";
            if (entry.Attributes.Count == 0)
            {
                text.Append(start).Append(" | | |").Append(Rating(entry, null)).Append('\n');
                continue;
            }

            // Every row names its object, so that it can be read, searched and quoted alone.
            foreach (AttributeDifference attribute in entry.Attributes)
            {
                text.Append(start).Append(Escape(ComparisonReport.AttributeText(attribute)))
                    .Append(" | ").Append(Escape(ComparisonReport.ValueText(attribute.Left)))
                    .Append(" | ").Append(Escape(ComparisonReport.ValueText(attribute.Right)))
                    .Append(" |").Append(Rating(entry, attribute)).Append('\n');
            }
        }

        return text.ToString();

        string Rating(ComparisonEntry entry, AttributeDifference? attribute)
        {
            (string rating, string reason) = report.RatingOf(entry, attribute);
            return rated ? $" {rating} | {Escape(reason)} |" : string.Empty;
        }
    }

    private static string Escape(string text) => MarkdownReportWriter.Escape(text);
}

/// <summary>Writes a <see cref="ComparisonReport"/> as one self-contained HTML page, in the style of the validation report.</summary>
internal static class ComparisonHtmlReportWriter
{
    public static string Write(ComparisonReport report)
    {
        string title = $"Comparison: {report.Left.FileName} and {report.Right.FileName}";
        var html = new StringBuilder();
        HtmlReportWriter.AppendStart(html, title);

        html.Append("<dl>\n");
        HtmlReportWriter.Fact(html, "Left", report.Left.Description);
        HtmlReportWriter.Fact(html, "Right", report.Right.Description);
        if (report.LeftOut.Length > 0)
        {
            HtmlReportWriter.Fact(html, "Not shown", report.LeftOut);
        }

        foreach (string note in report.Notes)
        {
            HtmlReportWriter.Fact(html, "Note", note);
        }

        HtmlReportWriter.Fact(html, "Tool", $"{report.ToolName} {report.ToolVersion}");
        HtmlReportWriter.Fact(html, "Generated", report.GeneratedAtText);
        html.Append("</dl>\n");
        html.Append("<p class=\"summary\">").Append(report.Summary).Append("</p>\n");
        if (report.CompatibilitySummary is { } compatibility)
        {
            html.Append("<p class=\"summary\">").Append(HtmlReportWriter.Encode(compatibility)).Append("</p>\n");
        }

        if (report.Configurations.Count > 0)
        {
            html.Append("<table>\n<thead>\n<tr><th>Configuration</th><th>Verdict</th></tr>\n</thead>\n<tbody>\n");
            foreach (RatedConfiguration configuration in report.Configurations)
            {
                html.Append("<tr><td>").Append(HtmlReportWriter.Encode(configuration.Description)).Append("</td><td>")
                    .Append(HtmlReportWriter.Encode(report.VerdictOf(configuration))).Append("</td></tr>\n");
            }

            html.Append("</tbody>\n</table>\n");
        }

        if (report.Entries.Count > 0)
        {
            html.Append("<table>\n<thead>\n<tr><th>Difference</th><th>Index</th><th>Name</th><th>Attribute</th><th>Left</th><th>Right</th>")
                .Append(report.Compatibility is null ? string.Empty : "<th>Rating</th><th>Why</th>").Append("</tr>\n</thead>\n");
            foreach (ComparisonEntry entry in report.Entries)
            {
                AppendEntry(html, report, entry);
            }

            html.Append("</table>\n");
        }

        html.Append("</body>\n</html>\n");
        return html.ToString();
    }

    // One table body for each entry; its first cells reach over the rows of its attributes.
    private static void AppendEntry(StringBuilder html, ComparisonReport report, ComparisonEntry entry)
    {
        string span = entry.Attributes.Count > 1
            ? string.Create(CultureInfo.InvariantCulture, $" rowspan=\"{entry.Attributes.Count}\"")
            : string.Empty;
        html.Append("<tbody>\n<tr><td").Append(span).Append('>').Append(ComparisonReport.KindText(entry.Kind)).Append("</td>")
            .Append("<td").Append(span).Append("><code>").Append(entry.Address).Append("</code></td>")
            .Append("<td").Append(span).Append('>').Append(HtmlReportWriter.Encode(ComparisonReport.NameText(entry))).Append("</td>");
        if (entry.Attributes.Count == 0)
        {
            html.Append("<td></td><td></td><td></td>").Append(Rating(null)).Append("</tr>\n");
        }

        for (int i = 0; i < entry.Attributes.Count; i++)
        {
            AttributeDifference attribute = entry.Attributes[i];
            html.Append(i == 0 ? string.Empty : "<tr>")
                .Append("<td>").Append(HtmlReportWriter.Encode(ComparisonReport.AttributeText(attribute))).Append("</td>")
                .Append("<td class=\"message\"><code>").Append(HtmlReportWriter.Encode(ComparisonReport.ValueText(attribute.Left))).Append("</code></td>")
                .Append("<td class=\"message\"><code>").Append(HtmlReportWriter.Encode(ComparisonReport.ValueText(attribute.Right))).Append("</code></td>")
                .Append(Rating(attribute)).Append("</tr>\n");
        }

        html.Append("</tbody>\n");

        string Rating(AttributeDifference? attribute)
        {
            (string rating, string reason) = report.RatingOf(entry, attribute);
            return rating.Length == 0 ? string.Empty : $"<td>{rating}</td><td class=\"message\">{HtmlReportWriter.Encode(reason)}</td>";
        }
    }
}

using System.Globalization;
using System.Net;
using System.Text;

namespace EdsDcfStudio.Core.Reports;

/// <summary>
/// Writes a <see cref="ValidationReport"/> as one self-contained HTML page: inline style, no
/// script, nothing loaded from elsewhere. It follows the reader's light or dark preference and
/// prints in black on white. Every text that comes from the file is HTML-encoded.
/// </summary>
public static class HtmlReportWriter
{
    internal const string Style = """
        :root { color-scheme: light dark; --bg: #ffffff; --fg: #1b1f24; --muted: #59636e; --line: #d1d9e0; --head: #f3f5f7; --error: #b3261e; --warning: #8a5a00; }
        @media (prefers-color-scheme: dark) { :root { --bg: #14171a; --fg: #e6e9ec; --muted: #9aa4af; --line: #343b43; --head: #1d2227; --error: #ff8a80; --warning: #f2c14e; } }
        body { margin: 2rem auto; max-width: 72rem; padding: 0 1rem; background: var(--bg); color: var(--fg); font: 15px/1.5 system-ui, -apple-system, "Segoe UI", sans-serif; }
        h1 { font-size: 1.5rem; margin: 0 0 1rem; }
        h2 { font-size: 1.15rem; margin: 1.5rem 0 0.5rem; }
        dl { display: grid; grid-template-columns: max-content 1fr; gap: 0.25rem 1rem; margin: 0 0 1rem; }
        dt { color: var(--muted); }
        dd { margin: 0; overflow-wrap: anywhere; }
        .summary { font-weight: 600; margin: 1rem 0; }
        table { border-collapse: collapse; width: 100%; }
        th, td { border: 1px solid var(--line); padding: 0.35rem 0.6rem; text-align: left; vertical-align: top; }
        th { background: var(--head); }
        td.message { white-space: pre-wrap; overflow-wrap: anywhere; }
        td.num { text-align: right; }
        code { font: 0.9em ui-monospace, "Cascadia Mono", Menlo, Consolas, monospace; }
        .error { color: var(--error); font-weight: 600; }
        .warning { color: var(--warning); font-weight: 600; }
        .title { color: var(--muted); }
        @media print { :root { --bg: #ffffff; --fg: #000000; --muted: #333333; --line: #999999; --head: #eeeeee; --error: #000000; --warning: #000000; } body { margin: 0; max-width: none; font-size: 11pt; } tr { break-inside: avoid; } }
        """;

    /// <summary>Renders the report. The text uses <c>\n</c> line endings and is English.</summary>
    public static string Write(ValidationReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var html = new StringBuilder();
        AppendStart(html, $"Validation report: {report.FileName}");

        html.Append("<dl>\n");
        Fact(html, "File", report.FilePath ?? report.FileName);
        if (report.DraftText is { } draft)
        {
            Fact(html, "State", draft);
        }

        Fact(html, "Format", report.FormatName);
        Fact(html, "Device profile", report.ProfileStatus);
        Fact(html, "Checks", string.Join(", ", report.ChecksRun));
        AppendProjectRules(html, report.ProjectRules);
        Fact(html, "Tool", $"{report.ToolName} {report.ToolVersion}");
        Fact(html, "Generated", report.GeneratedAtText);
        html.Append("</dl>\n");

        if (report.Findings.Count == 0)
        {
            html.Append("<p class=\"summary\">No findings.</p>\n</body>\n</html>\n");
            return html.ToString();
        }

        html.Append("<p class=\"summary\">").Append(Count(report.ErrorCount, "error")).Append(", ")
            .Append(Count(report.WarningCount, "warning")).Append(".</p>\n");
        AppendFindingsTable(html, report.Findings);
        html.Append("</body>\n</html>\n");
        return html.ToString();
    }

    /// <summary>Appends everything up to and including the heading, which is also the page's title.</summary>
    internal static void AppendStart(StringBuilder html, string title)
    {
        html.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n");
        html.Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\">\n");
        html.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n");
        html.Append("<title>").Append(Encode(title)).Append("</title>\n");
        html.Append("<style>\n").Append(Style.ReplaceLineEndings("\n")).Append("\n</style>\n</head>\n<body>\n");
        html.Append("<h1>").Append(Encode(title)).Append("</h1>\n");
    }

    /// <summary>Appends the table of findings that both the single and the folder report use.</summary>
    internal static void AppendFindingsTable(StringBuilder html, IReadOnlyList<ReportFinding> findings)
    {
        html.Append("<table>\n<thead>\n<tr><th>Severity</th><th>Rule</th><th>Location</th><th>Line</th><th>Message</th><th>Reference</th></tr>\n</thead>\n<tbody>\n");
        foreach (ReportFinding finding in findings)
        {
            bool error = finding.Severity == ReportSeverity.Error;
            html.Append("<tr><td class=\"").Append(error ? "error" : "warning").Append("\">").Append(error ? "Error" : "Warning").Append("</td>");
            html.Append("<td>");
            if (finding.HasCode)
            {
                html.Append("<code>").Append(Encode(finding.Code)).Append("</code>");
                if (finding.RuleTitle is { } title)
                {
                    html.Append("<br><span class=\"title\">").Append(Encode(title)).Append("</span>");
                }
            }

            html.Append("</td><td><code>").Append(Encode(finding.Location)).Append("</code></td>");
            html.Append("<td class=\"num\">").Append(finding.Line is { } line ? line.ToString(CultureInfo.InvariantCulture) : string.Empty).Append("</td>");
            html.Append("<td class=\"message\">").Append(Encode(finding.Message)).Append("</td>");
            html.Append("<td>").Append(Encode(finding.SpecReference ?? string.Empty)).Append("</td></tr>\n");
        }

        html.Append("</tbody>\n</table>\n");
    }

    /// <summary>Appends the facts about the project configuration; nothing when there is none.</summary>
    internal static void AppendProjectRules(StringBuilder html, Validation.ProjectRules rules)
    {
        if (!rules.Found)
        {
            return;
        }

        Fact(html, "Project configuration", ProjectRulesText.Describe(rules));
        if (rules.Changes.Count > 0)
        {
            Fact(html, "Rule changes", ProjectRulesText.Changes(rules));
        }
    }

    internal static void Fact(StringBuilder html, string name, string value)
        => html.Append("<dt>").Append(name).Append("</dt><dd>").Append(Encode(value)).Append("</dd>\n");

    internal static string Encode(string text) => WebUtility.HtmlEncode(text);

    internal static string Count(int count, string noun)
        => string.Create(CultureInfo.InvariantCulture, $"{count} {noun}{(count == 1 ? string.Empty : "s")}");
}

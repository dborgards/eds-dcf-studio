using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace EdsDcfStudio.Core.Reports;

/// <summary>Writes a <see cref="ValidationReport"/> as Markdown: a heading, the facts, a summary and a table of findings.</summary>
public static partial class MarkdownReportWriter
{
    /// <summary>Renders the report. The text uses <c>\n</c> line endings and is English.</summary>
    public static string Write(ValidationReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var text = new StringBuilder();
        text.Append("# Validation report: ").Append(Escape(report.FileName)).Append("\n\n");

        text.Append("- **File:** ").Append(Escape(report.FilePath ?? report.FileName)).Append('\n');
        if (report.DraftText is { } draft)
        {
            text.Append("- **State:** ").Append(draft).Append('\n');
        }

        text.Append("- **Format:** ").Append(report.FormatName).Append('\n');
        text.Append("- **Device profile:** ").Append(Escape(report.ProfileStatus)).Append('\n');
        text.Append("- **Checks:** ").Append(string.Join(", ", report.ChecksRun)).Append('\n');
        AppendProjectRules(text, report.ProjectRules);
        text.Append("- **Tool:** ").Append(Escape(report.ToolName)).Append(' ').Append(Escape(report.ToolVersion)).Append('\n');
        text.Append("- **Generated:** ").Append(report.GeneratedAtText).Append("\n\n");

        int errors = report.ErrorCount;
        int warnings = report.WarningCount;
        if (report.Findings.Count == 0)
        {
            text.Append("**Summary:** No findings.\n");
            return text.ToString();
        }

        text.Append("**Summary:** ")
            .Append(Count(errors, "error")).Append(", ").Append(Count(warnings, "warning")).Append(".\n\n");
        AppendFindingsTable(text, report.Findings);

        return text.ToString();
    }

    /// <summary>Appends the facts about the project configuration; nothing when there is none.</summary>
    internal static void AppendProjectRules(StringBuilder text, Validation.ProjectRules rules)
    {
        if (!rules.Found)
        {
            return;
        }

        text.Append("- **Project configuration:** ").Append(Escape(ProjectRulesText.Describe(rules))).Append('\n');
        if (rules.Changes.Count > 0)
        {
            text.Append("- **Rule changes:** ").Append(Escape(ProjectRulesText.Changes(rules))).Append('\n');
        }
    }

    /// <summary>Appends the table of findings that both the single and the folder report use.</summary>
    internal static void AppendFindingsTable(StringBuilder text, IReadOnlyList<ReportFinding> findings)
    {
        text.Append("| Severity | Rule | Location | Line | Message | Reference |\n");
        text.Append("| --- | --- | --- | --- | --- | --- |\n");
        foreach (ReportFinding finding in findings)
        {
            text.Append("| ").Append(finding.Severity == ReportSeverity.Error ? "Error" : "Warning")
                .Append(" | ").Append(RuleCell(finding))
                .Append(" | ").Append(Escape(finding.Location))
                .Append(" | ").Append(finding.Line is { } line ? line.ToString(CultureInfo.InvariantCulture) : string.Empty)
                .Append(" | ").Append(Escape(finding.Message))
                .Append(" | ").Append(Escape(finding.SpecReference ?? string.Empty))
                .Append(" |\n");
        }
    }

    /// <summary>
    /// Makes text safe for a Markdown table cell or line: backslash, backtick, <c>*</c>, <c>_</c>
    /// and <c>|</c> are escaped, <c>]</c> before <c>(</c> as well (so that no link or picture comes out
    /// of it), <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c> become entities (so that no HTML gets through),
    /// and line breaks become <c>&lt;br&gt;</c>.
    /// </summary>
    public static string Escape(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var escaped = new StringBuilder(text.Length + 8);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            switch (c)
            {
                case '\\' or '`' or '*' or '_' or '|':
                case ']' when i + 1 < text.Length && text[i + 1] == '(':
                    escaped.Append('\\').Append(c);
                    break;
                case '&':
                    escaped.Append("&amp;");
                    break;
                case '<':
                    escaped.Append("&lt;");
                    break;
                case '>':
                    escaped.Append("&gt;");
                    break;
                case '\r':
                    if (i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }

                    escaped.Append("<br>");
                    break;
                case '\n':
                    escaped.Append("<br>");
                    break;
                default:
                    escaped.Append(c);
                    break;
            }
        }

        return escaped.ToString();
    }

    private static string RuleCell(ReportFinding finding)
    {
        if (!finding.HasCode)
        {
            return string.Empty;
        }

        string code = PlainCode().IsMatch(finding.Code) ? $"`{finding.Code}`" : Escape(finding.Code);
        return finding.RuleTitle is { } title ? $"{code} {Escape(title)}" : code;
    }

    internal static string Count(int count, string noun)
        => string.Create(CultureInfo.InvariantCulture, $"{count} {noun}{(count == 1 ? string.Empty : "s")}");

    [GeneratedRegex("^[A-Za-z0-9_.-]+$")]
    private static partial Regex PlainCode();
}

using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EdsDcfStudio.Core.Reports;

/// <summary>Portable English reports from the same observation as the interactive matrix.</summary>
public static class TargetReportWriter
{
    /// <summary>Shared explanation for print and screen.</summary>
    public const string Legend = "Match = checked fields of identical bytes. Problem = structural issue or measured failure/difference. "
        + "Risk = warning or partial coverage. Unknown = no verdict. Related examples and vendor notes cannot certify this file.";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Serialize the versioned snapshot without device paths.</summary>
    public static string Json(TargetMatrix matrix) => JsonSerializer.Serialize(matrix, Options);

    /// <summary>Identification and limits of the observations.</summary>
    public static IEnumerable<(string Label, string Value)> Facts(TargetMatrix matrix)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        yield return ("File", $"{matrix.FileName} ({matrix.Format})" + (matrix.Unsaved ? " · unsaved" : ""));
        yield return ("SHA-256", matrix.Sha256 ?? "unavailable");
        yield return ("Generated", matrix.GeneratedAt.UtcDateTime.ToString("u", System.Globalization.CultureInfo.InvariantCulture));
        yield return ("Rules", $"{matrix.RuleSet} / EdsDcf Studio {matrix.StudioVersion}");
        yield return ("Catalog", matrix.Source);
        yield return ("Scope", "Offline checks only. Import results cover selected fields on Linux, UTF-8, node ID 17. No safety assessment.");
    }

    /// <summary>Addressed recommendations precede the original evidence for each target.</summary>
    public static IEnumerable<string> Details(TargetRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Target.Version is { Length: > 12 } revision)
        {
            yield return "Revision " + revision;
        }

        yield return row.Scope switch
        {
            "vendor" => "Untested import path. Check the original vendor notes and version limits.",
            "exact" => "Identical test file. Results cover selected fields only.",
            _ => "Related test files only. This file has not been tested.",
        };

        foreach (var cell in row.Cells)
        {
            foreach (var issue in cell.Issues)
            {
                var f = issue.Finding;
                string address = issue.Address is null ? "" : issue.Address + " ";
                yield return $"{cell.Feature} / {f.Kind} / {f.Code} [{f.Evidence}] {address}{issue.Recommendation}";
            }
        }

        foreach (var cell in row.Cells)
        {
            foreach (var reference in cell.References)
            {
                yield return string.Join("\n", new[] { $"{cell.Feature} / {reference.Id} / {reference.Status}",
                    reference.Details, reference.Sources }.Where(s => s.Length > 0));
            }
        }
    }

    /// <summary>Markdown with escaped device and catalog text, for bug trackers and pull requests.</summary>
    public static string Markdown(TargetMatrix matrix)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        StringBuilder text = new("# Target compatibility\n\n");
        foreach (var (label, value) in Facts(matrix))
        {
            text.Append("- **").Append(label).Append(":** ").Append(MarkdownReportWriter.Escape(value)).Append('\n');
        }

        text.Append('\n').Append(Legend).Append("\n\n| Target | ").AppendJoin(" | ", TargetMatrix.Features).Append(" |\n| --- |");
        text.Insert(text.Length, " --- |", TargetMatrix.Features.Count).Append('\n');
        foreach (var row in matrix.Rows)
        {
            text.Append("| ").Append(MarkdownReportWriter.Escape(row.Target.Name)).Append(" | ")
                .AppendJoin(" | ", row.Cells.Select(c => c.Status)).Append(" |\n");
        }

        foreach (var row in matrix.Rows)
        {
            text.Append("\n## ").Append(MarkdownReportWriter.Escape(row.Target.Name)).Append("\n\n");
            foreach (string line in Details(row))
            {
                text.Append("- ").Append(MarkdownReportWriter.Escape(line)).Append('\n');
            }
        }

        return text.ToString();
    }

    /// <summary>Self-contained HTML with escaped device and catalog text.</summary>
    public static string Html(TargetMatrix matrix)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        static string Encode(string value) => WebUtility.HtmlEncode(value);
        StringBuilder html = new("<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><title>Target compatibility</title><style>");
        html.Append(HtmlReportWriter.Style).Append("p {white-space:pre-wrap;overflow-wrap:anywhere} table {font-size:0.88em}")
            .Append("</style><body><h1>Target compatibility</h1><dl>");
        foreach (var (label, value) in Facts(matrix))
        {
            html.Append("<dt>").Append(label).Append("</dt><dd>").Append(Encode(value)).Append("</dd>");
        }

        html.Append("</dl><p>").Append(Legend).Append("</p><table><thead><tr><th>Target</th>");
        foreach (string feature in TargetMatrix.Features)
        {
            html.Append("<th>").Append(feature).Append("</th>");
        }

        html.Append("</tr></thead><tbody>");
        foreach (var row in matrix.Rows)
        {
            html.Append("<tr><th scope=\"row\"><a href=\"#").Append(Encode(row.Target.Key)).Append("\">")
                .Append(Encode(row.Target.Name)).Append("</a></th>");
            foreach (var cell in row.Cells)
            {
                string style = cell.Status switch { "problem" => "error", "risk" => "warning", _ => "" };
                html.Append("<td class=\"").Append(style).Append("\">").Append(Encode(cell.Status)).Append("</td>");
            }

            html.Append("</tr>");
        }

        html.Append("</tbody></table>");
        foreach (var row in matrix.Rows)
        {
            html.Append("<h2 id=\"").Append(Encode(row.Target.Key)).Append("\">").Append(Encode(row.Target.Name)).Append("</h2>");
            foreach (string line in Details(row))
            {
                html.Append("<p>").Append(Encode(line)).Append("</p>");
            }
        }

        return html.Append("</body></html>").ToString();
    }
}

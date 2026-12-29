using System.Globalization;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Folders;

namespace EdsDcfStudio.Core.Reports;

/// <summary>
/// A report as headings, texts and tables, for a writer that sets pages and is no text format. It
/// says what the HTML and Markdown of the same report say.
/// </summary>
/// <param name="Title">The title.</param>
/// <param name="Facts">What the report is about.</param>
/// <param name="Sections">What follows the facts.</param>
public sealed record ReportDocument(string Title, IReadOnlyList<(string Name, string Value)> Facts, IReadOnlyList<ReportSection> Sections)
{
    /// <summary>The document of a report that consists of facts and tables.</summary>
    /// <param name="title">The title.</param>
    /// <param name="facts">What the report is about.</param>
    /// <param name="tables">The tables.</param>
    /// <param name="empty">What it says without any table.</param>
    internal static ReportDocument OfTables(string title, IReadOnlyList<(string Name, string Value)> facts, IReadOnlyList<ReportTable> tables, string empty)
        => new(title, facts, tables.Count == 0
            ? [new ReportSection(string.Empty, [empty])]
            : [.. tables.Select(t => new ReportSection(t.Title, []) { Heads = t.Heads, Rows = [.. t.Rows] })]);
}

/// <summary>A part of a <see cref="ReportDocument"/>.</summary>
/// <param name="Title">Its heading; empty for none.</param>
/// <param name="Texts">The paragraphs above the table.</param>
public sealed record ReportSection(string Title, IReadOnlyList<string> Texts)
{
    /// <summary>The heads of the columns; empty without a table.</summary>
    public IReadOnlyList<string> Heads { get; init; } = [];

    /// <summary>The rows of the table, each with one text per column.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; init; } = [];
}

/// <summary>Turns the reports with a layout of their own into a <see cref="ReportDocument"/>.</summary>
internal static class ReportDocuments
{
    private static readonly string[] FindingHeads = ["Severity", "Rule", "Location", "Line", "Message", "Reference"];

    public static ReportDocument Of(ValidationReport report) => new(
        $"Validation report: {report.FileName}",
        [
            ("File", report.FilePath ?? report.FileName),
            .. report.DraftText is { } draft ? [("State", draft)] : Array.Empty<(string, string)>(),
            ("Format", report.FormatName),
            ("Device profile", report.ProfileStatus),
            ("Checks", string.Join(", ", report.ChecksRun)),
            .. report.ProjectRules.Found ? [("Project configuration", report.ProjectConfigurationText)] : Array.Empty<(string, string)>(),
            .. report.ProjectRules.Changes.Count > 0 ? [("Rule changes", ProjectRulesText.Changes(report.ProjectRules))] : Array.Empty<(string, string)>(),
            ("Tool", $"{report.ToolName} {report.ToolVersion}"),
            ("Generated", report.GeneratedAtText),
        ],
        [Findings(string.Empty, report)]);

    public static ReportDocument Of(FolderReport report)
    {
        (string, string)[] facts =
        [
            ("Folder", report.FolderPath),
            ("Checks", string.Join(", ", report.ChecksRun)),
            .. FolderReportFormats.ConfigurationLines(report).Select(line => ("Project configuration", line)),
            ("Tool", $"{report.ToolName} {report.ToolVersion}"),
            ("Generated", report.GeneratedAtText),
            .. report.SkippedFolders > 0 ? [("Skipped folders", $"{Number(report.SkippedFolders)} (links, or not readable)")] : Array.Empty<(string, string)>(),
            .. report.IsComplete ? Array.Empty<(string, string)>() : [("Scan", "cancelled; the files below are those reached so far")],
        ];
        return new ReportDocument($"Validation report: folder {report.FolderName}", facts, report.Files.Count == 0
            ? [new ReportSection(string.Empty, ["No device descriptions found."])]
            :
            [
                new ReportSection(string.Empty, [FolderReportFormats.TotalsLine(report.Totals)])
                {
                    Heads = ["File", "Format", "Device profile", "Errors", "Warnings", "State"],
                    Rows =
                    [
                        .. report.Files.Select(f => new[]
                        {
                            f.File.RelativePath, f.Format.ToString().ToUpperInvariant(), FolderReportFormats.ProfileText(f),
                            Number(f.ErrorCount), Number(f.WarningCount), FolderReportFormats.StatusText(f.Status),
                        }),
                    ],
                },
                .. report.Networks.Count > 0 ? [Networks(report.Networks)] : Array.Empty<ReportSection>(),
                .. report.Files.Where(f => f.Status != FolderFileStatus.Clean).Select(File),
            ]);
    }

    public static ReportDocument Of(ComparisonReport report)
    {
        bool rated = report.Compatibility is not null;
        var sections = new List<ReportSection>
        {
            new(string.Empty, [report.Summary, .. report.CompatibilitySummary is { } compatibility ? [compatibility] : Array.Empty<string>()]),
        };
        if (report.Configurations.Count > 0)
        {
            sections.Add(new ReportSection(string.Empty, [])
            {
                Heads = ["Configuration", "Verdict"],
                Rows = [.. report.Configurations.Select(c => new[] { c.Description, report.VerdictOf(c) })],
            });
        }

        if (report.Entries.Count > 0)
        {
            sections.Add(new ReportSection(string.Empty, [])
            {
                Heads = ["Difference", "Index", "Name", "Attribute", "Left", "Right", .. rated ? ["Rating", "Why"] : Array.Empty<string>()],
                Rows = [.. report.Entries.SelectMany(e => Rows(report, e, rated))],
            });
        }

        return new ReportDocument(
            $"Comparison: {report.Left.FileName} and {report.Right.FileName}",
            [
                ("Left", report.Left.Description),
                ("Right", report.Right.Description),
                .. report.LeftOut.Length > 0 ? [("Not shown", report.LeftOut)] : Array.Empty<(string, string)>(),
                .. report.Notes.Select(n => ("Note", n)),
                ("Tool", $"{report.ToolName} {report.ToolVersion}"),
                ("Generated", report.GeneratedAtText),
            ],
            sections);
    }

    // Every row names its object, as in Markdown: a page may begin with any of them.
    private static IEnumerable<string[]> Rows(ComparisonReport report, ComparisonEntry entry, bool rated)
    {
        string[] start = [ComparisonReport.KindText(entry.Kind), entry.Address, ComparisonReport.NameText(entry)];
        return entry.Attributes.Count == 0
            ? [[.. start, string.Empty, string.Empty, string.Empty, .. Rating(null)]]
            : entry.Attributes.Select(string[] (a) =>
            [
                .. start, ComparisonReport.AttributeText(a), ComparisonReport.ValueText(a.Left), ComparisonReport.ValueText(a.Right), .. Rating(a),
            ]);

        string[] Rating(AttributeDifference? attribute)
        {
            (string rating, string reason) = report.RatingOf(entry, attribute);
            return rated ? [rating, reason] : [];
        }
    }

    private static ReportSection Networks(IReadOnlyList<FolderNetwork> networks)
    {
        string[][] conflicts =
        [
            .. from conflict in networks.SelectMany(n => n.Conflicts)
               from place in conflict.Places
               select new[] { FolderReportFormats.ConflictText(conflict), place.Node.File.RelativePath, place.Detail(conflict.Kind) ?? string.Empty },
        ];
        return new ReportSection("Devices in the same network", [.. networks.Select(FolderReportFormats.NetworkLine)])
        {
            Heads = conflicts.Length > 0 ? ["Conflict", "File", "Object"] : [],
            Rows = conflicts,
        };
    }

    private static ReportSection File(FolderFileResult file)
    {
        string title = file.File.RelativePath;
        return file switch
        {
            { IsExcluded: true } => new ReportSection(title, [$"Excluded by the project configuration {file.ProjectRules.ConfigurationPath}; not checked."]),
            { Report: { } report } => Findings(title, report),
            _ => new ReportSection(title, [$"Could not be read ({FolderReportFormats.FailureKind(file)}): {file.FailureMessage}"]),
        };
    }

    private static ReportSection Findings(string title, ValidationReport report) => report.Findings.Count == 0
        ? new ReportSection(title, ["No findings."])
        : new ReportSection(title, [$"{HtmlReportWriter.Count(report.ErrorCount, "error")}, {HtmlReportWriter.Count(report.WarningCount, "warning")}."])
        {
            Heads = FindingHeads,
            Rows =
            [
                .. report.Findings.Select(f => new[]
                {
                    f.Severity == ReportSeverity.Error ? "Error" : "Warning",
                    f.RuleTitle is { } rule ? $"{f.Code}\n{rule}" : f.Code,
                    f.Location, f.Line is { } line ? Number(line) : string.Empty, f.Message, f.SpecReference ?? string.Empty,
                }),
            ],
        };

    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);
}

using System.Globalization;
using EdsDcfNet.Compatibility;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Reports;

/// <summary>One of the two documents a <see cref="ComparisonReport"/> is about.</summary>
/// <param name="FileName">The file name without directory.</param>
/// <param name="FilePath">The full path; <see langword="null"/> for a new document that has no file yet.</param>
/// <param name="Format">The format of the document.</param>
/// <param name="HasUnsavedChanges">Whether the comparison saw changes that are not in the file.</param>
public sealed record ComparedDocument(string FileName, string? FilePath, DeviceDescriptionFormat Format, bool HasUnsavedChanges = false)
{
    /// <summary>The path, the format and, when there are any, a word about the unsaved changes.</summary>
    internal string Description
        => $"{FilePath ?? FileName} ({Format.ToString().ToUpperInvariant()}{(HasUnsavedChanges ? ", with unsaved changes" : string.Empty)})";
}

/// <summary>What the differences mean for one configuration of the device.</summary>
/// <param name="FilePath">The full path of the configuration.</param>
/// <param name="Compatibility">The ratings for it; <see langword="null"/> when the file cannot be used.</param>
/// <param name="ReadError">Why the file could not be read; <see langword="null"/> when it was read.</param>
/// <param name="IsOfOtherDevice">Whether the configuration is of another vendor or product than the left document.</param>
/// <param name="HasUnsavedChanges">Whether the rating saw changes that are not in the file.</param>
public sealed record RatedConfiguration(
    string FilePath,
    CompatibilityAssessment? Compatibility,
    string? ReadError = null,
    bool IsOfOtherDevice = false,
    bool HasUnsavedChanges = false)
{
    /// <summary>The path and, when there are any, a word about the unsaved changes.</summary>
    internal string Description => HasUnsavedChanges ? $"{FilePath} (with unsaved changes)" : FilePath;
}

/// <summary>
/// What a report says about the comparison of two documents. A plain model without a culture, like
/// <see cref="ValidationReport"/>; the reports are English (docs/reports.md).
/// </summary>
/// <param name="Left">The left document.</param>
/// <param name="Right">The right document.</param>
/// <param name="AllEntries">All differences, as <see cref="DocumentComparison"/> found them.</param>
/// <param name="Filter">Which of them are wanted; the report names what it leaves out.</param>
/// <param name="ToolName">The name of the tool that made the report.</param>
/// <param name="ToolVersion">The tool's version.</param>
/// <param name="GeneratedAt">When the report was made; passed in, so that a report is reproducible.</param>
/// <param name="Compatibility">What the differences mean when the right document replaces the left one; <see langword="null"/> when that is not asked for.</param>
public sealed record ComparisonReport(
    ComparedDocument Left,
    ComparedDocument Right,
    IReadOnlyList<ComparisonEntry> AllEntries,
    ComparisonFilter Filter,
    string ToolName,
    string ToolVersion,
    DateTimeOffset GeneratedAt,
    CompatibilityAssessment? Compatibility = null)
{
    /// <summary>The differences the filter lets through, which are the ones the report lists; with a rating, the most severe first.</summary>
    public IReadOnlyList<ComparisonEntry> Entries { get; } = Compatibility?.Sort(Filter.Apply(AllEntries)) ?? Filter.Apply(AllEntries);

    /// <summary>The path of the configuration the rows are rated for, one of <see cref="Configurations"/>; <see langword="null"/> for any use of the device.</summary>
    public string? RatedFor { get; init; }

    /// <summary>The configurations the differences were rated for; the report has the verdict for each, or why there is none.</summary>
    public IReadOnlyList<RatedConfiguration> Configurations { get; init; } = [];

    /// <summary>The verdict and the number of differences of each rating, whatever the filter leaves out; <see langword="null"/> without a rating.</summary>
    internal string? CompatibilitySummary
    {
        get
        {
            const string Sides = "The left file is the one in use, the right one is to replace it.";
            return Configurations.FirstOrDefault(c => c.FilePath == RatedFor) is { } chosen
                ? $"For {Path.GetFileName(chosen.FilePath)}: {VerdictOf(chosen)} {Sides}"
                : Compatibility is { } compatibility ? $"{SummaryOf(compatibility)} {Sides}" : null;
        }
    }

    /// <summary>What the differences come to for a configuration, or why that cannot be said.</summary>
    internal string VerdictOf(RatedConfiguration configuration)
        => configuration.Compatibility is not { } compatibility
            ? $"Not rated: {configuration.ReadError ?? "the file does not hold the configuration of a node."}"
            : configuration.IsOfOtherDevice
                ? $"{SummaryOf(compatibility)} The configuration is of another vendor or product than the left file."
                : SummaryOf(compatibility);

    /// <summary>The verdict and the number of differences of each rating.</summary>
    private string SummaryOf(CompatibilityAssessment compatibility)
    {
        ILookup<CompatibilityImpact, ComparisonEntry> byImpact = AllEntries.ToLookup(compatibility.ImpactOf);
        int breaking = byImpact[CompatibilityImpact.Breaking].Count();
        int review = byImpact[CompatibilityImpact.Review].Count();
        string verdict = breaking > 0 ? "Not compatible" : review > 0 ? "Review needed" : "Compatible";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{verdict}: {breaking} breaking, {review} to review, {byImpact[CompatibilityImpact.Extension].Count()} extension, {byImpact[CompatibilityImpact.Editorial].Count()} editorial.");
    }

    /// <summary>The rating of a row and the reasons for it; empty without a rating.</summary>
    internal (string Rating, string Reason) RatingOf(ComparisonEntry entry, AttributeDifference? attribute)
        => Compatibility?.RulesFor(entry, attribute) is { } rules
            ? (ImpactText(rules[0].Impact), string.Join(' ', rules.Select(r => $"{r.Title}. {r.Reason}")))
            : (string.Empty, string.Empty);

    private static string ImpactText(CompatibilityImpact impact) => impact switch
    {
        CompatibilityImpact.Breaking => "Breaking",
        CompatibilityImpact.Review => "To review",
        CompatibilityImpact.Extension => "Extension",
        _ => "Editorial",
    };

    /// <summary>The time of <see cref="GeneratedAt"/> in UTC as ISO 8601.</summary>
    public string GeneratedAtText => GeneratedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>The kinds of difference the filter leaves out, in words; empty when it leaves out none.</summary>
    internal string LeftOut => string.Join(", ", new[]
    {
        Filter.Values ? null : "values",
        Filter.Structure ? null : "structure",
        Filter.Descriptions ? null : "descriptive text",
        Filter.SafetyObjects is null ? null : "everything that is not safety-relevant",
    }.Where(kind => kind is not null));

    /// <summary>What a comparison of two different formats does not look at; one sentence each.</summary>
    internal IEnumerable<string> Notes
    {
        get
        {
            if (Left.Format.IsIni() != Right.Format.IsIni())
            {
                yield return "Only what both file formats can express is compared.";
            }

            if (Left.Format.IsConfiguration() != Right.Format.IsConfiguration())
            {
                yield return "Configured values are compared with the default values; the commissioning data is left out.";
            }
        }
    }

    /// <summary>The sentence below the facts: how many differences there are, or that there are none.</summary>
    internal string Summary
        => Entries.Count > 0
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"{Count(DifferenceKind.Removed)} only left, {Count(DifferenceKind.Added)} only right, {Count(DifferenceKind.Changed)} changed.")
            : AllEntries.Count > 0 ? "No differences of the kinds shown." : "No differences.";

    private int Count(DifferenceKind kind) => Entries.Count(e => e.Kind == kind);

    internal static string KindText(DifferenceKind kind) => kind switch
    {
        DifferenceKind.Added => "Only right",
        DifferenceKind.Removed => "Only left",
        _ => "Changed",
    };

    /// <summary>The name of the entry, with the number of sub-objects that come or go with it.</summary>
    internal static string NameText(ComparisonEntry entry)
        => entry.SubObjectCount > 0
            ? $"{entry.Name} ({MarkdownReportWriter.Count(entry.SubObjectCount, "sub-object")})"
            : entry.Name;

    internal static string AttributeText(AttributeDifference attribute)
        => attribute.Name == AttributeDifference.ObjectList ? "Object list" : attribute.Name;

    /// <summary>A value as the reports show it: a dash for one that is not there.</summary>
    internal static string ValueText(string value) => value.Length > 0 ? value : "–";
}

/// <summary>Renders a <see cref="ComparisonReport"/> in one of the formats it has.</summary>
public static class ComparisonReportFormats
{
    /// <summary>The formats of a comparison report, both for people.</summary>
    public static IReadOnlyList<ReportFormat> All { get; } = [ReportFormat.Html, ReportFormat.Markdown, ReportFormat.Pdf];

    /// <summary>Renders <paramref name="report"/> in <paramref name="format"/>: text with <c>\n</c> line endings.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is no text format of <see cref="All"/>.</exception>
    public static string Render(ComparisonReport report, ReportFormat format)
    {
        ArgumentNullException.ThrowIfNull(report);

        return format switch
        {
            ReportFormat.Html => ComparisonHtmlReportWriter.Write(report),
            ReportFormat.Markdown => ComparisonMarkdownReportWriter.Write(report),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
        };
    }

    /// <summary>The same report for the PDF, which is no text and has its writer in the application.</summary>
    public static ReportDocument Document(ComparisonReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return ReportDocuments.Of(report);
    }
}

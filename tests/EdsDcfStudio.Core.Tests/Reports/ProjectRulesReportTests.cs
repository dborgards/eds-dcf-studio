using System.Text.Json;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Reports;

public sealed class ProjectRulesReportTests
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 21, 9, 30, 15, TimeSpan.Zero);
    private static readonly ReportFormat[] AllFormats = [ReportFormat.Html, ReportFormat.Markdown, ReportFormat.Sarif, ReportFormat.Json];

    public static TheoryData<ReportFormat> Formats => [.. AllFormats];

    // The configuration files of these tests need not exist: the loader reads them from text.
    private static string ProjectFolder => Path.Join(Path.GetTempPath(), "EdsDcfStudio.ReportTests", "project");

    private static string ConfigPath => Path.Join(ProjectFolder, "edsdcf-check.json");

    private const string AppliedJson = """{ "severity": { "VAL005": "none", "INI003": "error" }, "exclude": [ "vendor/**" ] }""";

    private static ProjectRulesResolver Resolver(string? json = AppliedJson, Exception? failure = null)
        => new(new FixedLoader(ConfigPath, json, failure));

    private static async Task<ValidationReport> SingleAsync(ProjectRules rules)
    {
        var service = new DeviceDocumentService();
        DeviceDocument document = await service.OpenAsync(TestFiles.SampleDcf, TestContext.Current.CancellationToken);
        return DocumentChecker.CreateReport(document, service, SourceValidationOptions.All, "0.4.0", Stamp, rules);
    }

    private static ProjectRules RulesFor(string relativePath, ProjectRulesResolver resolver)
        => resolver.Resolve(Path.Join(ProjectFolder, relativePath.Replace('/', Path.DirectorySeparatorChar)));

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    [Theory]
    [MemberData(nameof(Formats))]
    public async Task A_report_without_a_configuration_says_nothing_about_one(ReportFormat format)
    {
        ValidationReport report = await SingleAsync(ProjectRules.None);

        string text = ReportFormats.Render(report, format);

        text.Should().NotContain("Project configuration").And.NotContain("edsdcf-check.json");
        if (format == ReportFormat.Json)
        {
            Parse(text).GetProperty("projectConfiguration").GetProperty("status").GetString().Should().Be("none");
        }

        if (format == ReportFormat.Sarif)
        {
            Parse(text).GetProperty("runs")[0].GetProperty("properties").TryGetProperty("projectConfiguration", out _).Should().BeFalse();
        }
    }

    [Theory]
    [InlineData(ReportFormat.Html)]
    [InlineData(ReportFormat.Markdown)]
    public async Task The_text_reports_name_the_configuration_and_its_changes_for_the_file(ReportFormat format)
    {
        ValidationReport report = await SingleAsync(RulesFor("a.dcf", Resolver()));

        string text = ReportFormats.Render(report, format);

        // Each writer escapes the path its own way; on Windows the Markdown writer doubles every backslash.
        string path = format == ReportFormat.Markdown ? MarkdownReportWriter.Escape(ConfigPath) : System.Net.WebUtility.HtmlEncode(ConfigPath);
        text.Should().Contain("Project configuration").And.Contain(path).And.Contain("applied, 2 rules changed for this file");
        text.Should().Contain("INI003=error, VAL005=none");
    }

    [Fact]
    public async Task The_json_report_has_the_configuration_with_status_path_and_changes()
    {
        ValidationReport report = await SingleAsync(RulesFor("a.dcf", Resolver()));

        JsonElement rules = Parse(ReportFormats.Render(report, ReportFormat.Json)).GetProperty("projectConfiguration");

        rules.GetProperty("status").GetString().Should().Be("applied");
        rules.GetProperty("path").GetString().Should().Be(ConfigPath);
        rules.GetProperty("error").ValueKind.Should().Be(JsonValueKind.Null);
        rules.GetProperty("excludesFile").GetBoolean().Should().BeFalse();
        rules.GetProperty("ruleChanges").EnumerateArray()
            .Select(c => (c.GetProperty("code").GetString(), c.GetProperty("severity").GetString()))
            .Should().Equal(("INI003", "error"), ("VAL005", "none"));
    }

    [Fact]
    public async Task The_sarif_report_names_the_configuration_in_the_run_properties_and_stays_a_2_1_0_log()
    {
        ValidationReport report = await SingleAsync(RulesFor("a.dcf", Resolver()));

        JsonElement root = Parse(ReportFormats.Render(report, ReportFormat.Sarif));

        root.GetProperty("version").GetString().Should().Be("2.1.0");
        JsonElement rules = root.GetProperty("runs")[0].GetProperty("properties").GetProperty("projectConfiguration");
        rules.GetProperty("path").GetString().Should().Be(ConfigPath);
        rules.GetProperty("status").GetString().Should().Be("applied");
        rules.GetProperty("ruleChanges").GetProperty("VAL005").GetString().Should().Be("none");
        rules.GetProperty("ruleChanges").GetProperty("INI003").GetString().Should().Be("error");
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public async Task A_configuration_that_was_found_invalid_is_named_with_the_reason_in_every_format(ReportFormat format)
    {
        ProjectRules invalid = RulesFor("a.dcf", Resolver("{ not json"));
        invalid.Status.Should().Be(ProjectRulesStatus.Invalid);
        ValidationReport report = await SingleAsync(invalid);

        string text = ReportFormats.Render(report, format);

        text.Should().Contain("edsdcf-check.json");
        if (format is ReportFormat.Html or ReportFormat.Markdown)
        {
            text.Should().Contain("invalid, not applied");
        }
        else
        {
            JsonElement rules = format == ReportFormat.Json
                ? Parse(text).GetProperty("projectConfiguration")
                : Parse(text).GetProperty("runs")[0].GetProperty("properties").GetProperty("projectConfiguration");
            rules.GetProperty("status").GetString().Should().Be("invalid");
            rules.GetProperty("error").GetString().Should().NotBeNullOrWhiteSpace();
        }
    }

    private static FolderReport FolderReportOf(ProjectRulesResolver resolver)
    {
        FolderFileResult Read(string relativePath)
        {
            string full = Path.Join(ProjectFolder, relativePath.Replace('/', Path.DirectorySeparatorChar));
            var file = new FolderFile(full, relativePath);
            ProjectRules rules = resolver.Resolve(full);
            var single = new ValidationReport(Path.GetFileName(full), full, DeviceDescriptionFormat.Dcf, null, false, true, true, false, "EdsDcf Studio", "0.4.0", Stamp, [], rules.Found ? rules : null);
            return FolderFileResult.Read(file, DeviceDescriptionFormat.Dcf, single);
        }

        FolderFileResult Excluded(string relativePath)
        {
            string full = Path.Join(ProjectFolder, relativePath.Replace('/', Path.DirectorySeparatorChar));
            return FolderFileResult.Excluded(new FolderFile(full, relativePath), DeviceDescriptionFormat.Dcf, resolver.Resolve(full));
        }

        return new FolderReport(ProjectFolder, "EdsDcf Studio", "0.4.0", Stamp, true, true, true, 0, [Read("a.dcf"), Read("b.dcf"), Excluded("vendor/x.dcf")]);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void The_folder_report_counts_and_lists_the_excluded_files_and_names_the_configuration(ReportFormat format)
    {
        FolderReport report = FolderReportOf(Resolver());

        string text = FolderReportFormats.Render(report, format);

        report.Totals.ExcludedFiles.Should().Be(1);
        report.Totals.Files.Should().Be(3);
        text.Should().Contain("vendor").And.Contain("edsdcf-check.json");
        switch (format)
        {
            case ReportFormat.Html or ReportFormat.Markdown:
                text.Should().Contain("1 excluded").And.Contain("Excluded").And.Contain("not checked").And.Contain("applied to 3 files");
                break;
            case ReportFormat.Json:
                JsonElement json = Parse(text);
                json.GetProperty("summary").GetProperty("excludedFiles").GetInt32().Should().Be(1);
                json.GetProperty("summary").GetProperty("unreadableFiles").GetInt32().Should().Be(0);
                json.GetProperty("projectConfigurations").EnumerateArray().Should().ContainSingle()
                    .Which.GetProperty("files").GetInt32().Should().Be(3);
                JsonElement excluded = json.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == "vendor/x.dcf");
                excluded.GetProperty("status").GetString().Should().Be("excluded");
                excluded.GetProperty("projectConfiguration").GetProperty("excludesFile").GetBoolean().Should().BeTrue();
                excluded.TryGetProperty("error", out _).Should().BeFalse("an excluded file is not an error");
                break;
            default:
                JsonElement run = Parse(text).GetProperty("runs")[0];
                run.GetProperty("properties").GetProperty("excludedFiles").GetInt32().Should().Be(1);
                run.GetProperty("properties").GetProperty("projectConfigurations")[0].GetProperty("path").GetString().Should().Be(ConfigPath);
                run.GetProperty("results").GetArrayLength().Should().Be(0, "an excluded file is neither a finding nor a failure");
                run.GetProperty("artifacts").EnumerateArray().Should().HaveCount(3);
                run.GetProperty("artifacts")[2].GetProperty("properties").GetProperty("excludedByProjectConfiguration").GetBoolean().Should().BeTrue();
                break;
        }
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void The_folder_report_names_an_invalid_configuration_with_the_reason(ReportFormat format)
    {
        FolderReport report = FolderReportOf(Resolver("{ not json"));

        string text = FolderReportFormats.Render(report, format);

        report.ConfigurationFiles.Should().ContainSingle().Which.Status.Should().Be(ProjectRulesStatus.Invalid);
        report.Totals.ExcludedFiles.Should().Be(0, "an invalid configuration excludes nothing");
        text.Should().Contain("edsdcf-check.json").And.Contain("invalid");
        report.ConfigurationFiles[0].Error.Should().NotBeNullOrWhiteSpace();
        if (format == ReportFormat.Json)
        {
            Parse(text).GetProperty("projectConfigurations")[0].GetProperty("error").GetString().Should().Be(report.ConfigurationFiles[0].Error);
        }
    }

    [Fact]
    public async Task The_PDF_says_the_same()
    {
        ValidationReport single = await SingleAsync(RulesFor("a.dcf", Resolver()));
        FolderReport folder = FolderReportOf(Resolver());

        ReportFormats.Document(single).ShouldSayWhat(ReportFormats.Render(single, ReportFormat.Markdown));
        FolderReportFormats.Document(folder).ShouldSayWhat(FolderReportFormats.Render(folder, ReportFormat.Markdown));
    }
}

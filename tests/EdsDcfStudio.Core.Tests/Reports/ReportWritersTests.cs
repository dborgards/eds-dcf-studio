using System.Text.Json;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Reports;

public sealed class ReportWritersTests
{
    // A rooted path of the platform the tests run on, and the file URI it must become: a path
    // that is rooted on Linux is not a file path on Windows.
    private static readonly string Root = OperatingSystem.IsWindows() ? @"C:\tmp" : "/tmp";
    private static readonly string RootUri = OperatingSystem.IsWindows() ? "file:///C:/tmp" : "file:///tmp";

    private static string Rooted(params string[] segments) => Path.Join([Root, .. segments]);

    private static readonly DateTimeOffset Stamp = new(2026, 12, 21, 9, 30, 15, TimeSpan.FromHours(2));

    private static ValidationReport Report(string? filePath, params ReportFinding[] findings)
        => new(
            filePath is null ? "node.dcf" : Path.GetFileName(filePath),
            filePath,
            DeviceDescriptionFormat.Dcf,
            401,
            true,
            true,
            true,
            false,
            "EdsDcf Studio",
            "0.4.0",
            Stamp,
            findings);

    private static ReportFinding[] SomeFindings() =>
    [
        ReportFinding.Create(ReportSeverity.Error, "OBJ005", "Object 0x1018 lacks a name.", "0x1018", 42, FindingOrigin.Text),
        ReportFinding.Create(ReportSeverity.Warning, null, "Something without a code.", "ObjectDictionary.Objects[0x6000]", null, FindingOrigin.Model),
        ReportFinding.Create(ReportSeverity.Warning, "INVALID_NODE_ID", "Node-ID replaced.", "[DeviceComissioning] NodeID", 7, FindingOrigin.Reader),
        ReportFinding.Create(ReportSeverity.Error, "OBJ005", "Again.", "0x1000", 3, FindingOrigin.Text),
    ];

    private static readonly ReportFormat[] AllFormats = [ReportFormat.Html, ReportFormat.Markdown, ReportFormat.Sarif, ReportFormat.Json];

    public static TheoryData<ReportFormat> Formats => [.. AllFormats];

    [Fact]
    public void Counts_and_texts_of_the_report_follow_from_its_findings()
    {
        ValidationReport report = Report(null, SomeFindings());

        report.ErrorCount.Should().Be(2);
        report.WarningCount.Should().Be(2);
        report.FormatName.Should().Be("DCF");
        report.ProfileName.Should().Be("CiA 401");
        report.ProfileStatus.Should().Be("CiA 401 (checked)");
        report.GeneratedAtText.Should().Be("2026-12-21T07:30:15Z");
        report.ChecksRun.Should().Equal("model validation", "text validation", "device profile");
        (report with { TextValidationRan = false, CanIdCheckRan = false, ProfileCheckRan = false, ReaderDiagnosticsRan = true, DataSheetPath = "/x/device.eds" }).ChecksRun
            .Should().Equal("model validation", "reader diagnostics", "EDS (device.eds)");
        (report with { Format = DeviceDescriptionFormat.Xdc, DataSheetPath = "/x/device.xdd" }).ChecksRun.Should().Contain("XDD (device.xdd)");
    }

    [Fact]
    public void A_finding_gets_the_title_and_reference_of_its_rule()
    {
        ReportFinding known = ReportFinding.Create(ReportSeverity.Error, " OBJ005 ", "m", "l", null, FindingOrigin.Text);
        ReportFinding unknown = ReportFinding.Create(ReportSeverity.Error, "NOPE999", "m", "l", null, FindingOrigin.Text);
        ReportFinding none = ReportFinding.Create(ReportSeverity.Error, null, "m", null, null, FindingOrigin.Model);

        known.Code.Should().Be("OBJ005");
        known.RuleTitle.Should().NotBeNullOrWhiteSpace();
        unknown.RuleTitle.Should().BeNull();
        unknown.HasCode.Should().BeTrue();
        none.HasCode.Should().BeFalse();
        none.Location.Should().BeEmpty();
    }

    [Theory]
    [InlineData("report.html", ReportFormat.Html)]
    [InlineData("REPORT.MD", ReportFormat.Markdown)]
    [InlineData("/tmp/a b/out.sarif", ReportFormat.Sarif)]
    [InlineData("out.json", ReportFormat.Json)]
    public void The_extension_tells_the_format(string path, ReportFormat expected)
    {
        ReportFormats.TryFromPath(path, out ReportFormat format).Should().BeTrue();

        format.Should().Be(expected);
        ReportFormats.TryFromPath("x" + ReportFormats.ExtensionOf(expected), out ReportFormat again).Should().BeTrue();
        again.Should().Be(expected);
    }

    [Theory]
    [InlineData("node.dcf")]
    [InlineData("report")]
    [InlineData("report.txt")]
    public void Any_other_extension_is_no_report_format(string path)
        => ReportFormats.TryFromPath(path, out _).Should().BeFalse();

    [Theory]
    [MemberData(nameof(Formats))]
    public void Every_writer_writes_findings_with_unix_line_endings_and_no_byte_order_mark(ReportFormat format)
    {
        string text = ReportFormats.Render(Report("/tmp/node.dcf", SomeFindings()), format);

        text.Should().Contain("OBJ005").And.Contain("Object 0x1018 lacks a name.").And.Contain("0x1018");
        text.Should().NotContain("\r");
        text.Should().EndWith("\n");
        text.Should().NotStartWith("\uFEFF");
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Every_writer_handles_a_document_without_findings(ReportFormat format)
    {
        string text = ReportFormats.Render(Report("/tmp/node.dcf"), format);

        text.Should().NotContain("\r");
        if (format is ReportFormat.Html or ReportFormat.Markdown)
        {
            text.Should().Contain("No findings.");
        }
    }

    [Fact]
    public void Markdown_has_heading_facts_summary_and_a_row_per_finding()
    {
        string text = MarkdownReportWriter.Write(Report("/tmp/node.dcf", SomeFindings()));

        string[] lines = text.Split('\n');
        lines[0].Should().Be("# Validation report: node.dcf");
        text.Should().Contain("- **Format:** DCF")
            .And.Contain("- **Device profile:** CiA 401 (checked)")
            .And.Contain("- **Checks:** model validation, text validation, device profile")
            .And.Contain("- **Tool:** EdsDcf Studio 0.4.0")
            .And.Contain("- **Generated:** 2026-12-21T07:30:15Z")
            .And.Contain("**Summary:** 2 errors, 2 warnings.");
        lines.Count(l => l.StartsWith("| Error ", StringComparison.Ordinal)).Should().Be(2);
        lines.Count(l => l.StartsWith("| Warning ", StringComparison.Ordinal)).Should().Be(2);
        text.Should().Contain("| Error | `OBJ005` ").And.Contain(" | 0x1018 | 42 | Object 0x1018 lacks a name. |");
    }

    [Fact]
    public void Markdown_says_so_when_there_are_no_findings()
    {
        string text = MarkdownReportWriter.Write(Report(null));

        text.Should().Contain("**Summary:** No findings.").And.NotContain("| Severity");
    }

    [Fact]
    public void Markdown_escapes_pipes_line_breaks_and_markup_in_cells()
    {
        ReportFinding finding = ReportFinding.Create(ReportSeverity.Error, null, "a | b\r\nsecond <script>x</script> *bold* a_b `c` \\", "[S] k|2", 1, FindingOrigin.Text);

        string text = MarkdownReportWriter.Write(Report(null, finding));

        string row = text.Split('\n').Single(l => l.StartsWith("| Error", StringComparison.Ordinal));
        row.Should().Contain("a \\| b<br>second &lt;script&gt;x&lt;/script&gt; \\*bold\\* a\\_b \\`c\\` \\\\");
        row.Should().Contain("[S] k\\|2");
        row.Should().NotContain("<script>");

        // One physical line per row: a table breaks on a raw line feed.
        text.Split('\n').Count(l => l.StartsWith('|')).Should().Be(3);
    }

    [Fact]
    public void Html_is_one_self_contained_page_without_script_or_external_resources()
    {
        string html = HtmlReportWriter.Write(Report("/tmp/node.dcf", SomeFindings()));

        html.Should().StartWith("<!DOCTYPE html>\n").And.Contain("<html lang=\"en\">").And.Contain("<meta charset=\"utf-8\">");
        html.Should().Contain("prefers-color-scheme: dark").And.Contain("@media print");
        html.Should().NotContain("<script").And.NotContain("src=").And.NotContain("href=").And.NotContain("http://").And.NotContain("https://");
        html.Should().Contain("<td class=\"error\">Error</td>").And.Contain("<td class=\"num\">42</td>");
        html.Should().Contain("2 errors, 2 warnings.");
    }

    [Fact]
    public void Html_encodes_everything_that_comes_from_the_file()
    {
        ValidationReport hostile = new(
            "<b>x</b>&.dcf",
            "/tmp/<img src=x onerror=alert(1)>/x.dcf",
            DeviceDescriptionFormat.Dcf,
            null,
            false,
            true,
            false,
            false,
            "EdsDcf Studio",
            "0.4.0",
            Stamp,
            [ReportFinding.Create(ReportSeverity.Error, "A<B>", "<script>alert('x')</script>", "[<i>] \"k\"", 1, FindingOrigin.Text)]);

        string html = HtmlReportWriter.Write(hostile);

        html.Should().NotContain("<script");
        html.Should().NotContain("<img").And.NotContain("<b>").And.NotContain("<i>");
        html.Should().Contain("&lt;script&gt;alert(&#39;x&#39;)&lt;/script&gt;");
        html.Should().Contain("&lt;b&gt;x&lt;/b&gt;&amp;.dcf");
        html.Should().Contain("<code>A&lt;B&gt;</code>");
    }

    [Fact]
    public void Html_says_so_when_there_are_no_findings()
    {
        string html = HtmlReportWriter.Write(Report(null));

        html.Should().Contain("<p class=\"summary\">No findings.</p>").And.NotContain("<table>");
    }

    [Fact]
    public void Sarif_has_the_structure_of_version_2_1_0()
    {
        string text = SarifReportWriter.Write(Report(Rooted("node.dcf"), SomeFindings()));

        using JsonDocument document = JsonDocument.Parse(text);
        JsonElement root = document.RootElement;
        root.GetProperty("$schema").GetString().Should().Be(SarifReportWriter.SchemaUri);
        root.GetProperty("version").GetString().Should().Be("2.1.0");
        JsonElement run = root.GetProperty("runs").EnumerateArray().Should().ContainSingle().Subject;

        JsonElement driver = run.GetProperty("tool").GetProperty("driver");
        driver.GetProperty("name").GetString().Should().Be("EdsDcf Studio");
        driver.GetProperty("version").GetString().Should().Be("0.4.0");
        driver.GetProperty("informationUri").GetString().Should().StartWith("https://");

        JsonElement[] rules = [.. driver.GetProperty("rules").EnumerateArray()];
        rules.Select(r => r.GetProperty("id").GetString()).Should().Equal("OBJ005", "NOCODE-MODEL", "INVALID_NODE_ID");
        rules[0].GetProperty("shortDescription").GetProperty("text").GetString().Should().Be(RuleCatalog.Find("OBJ005")!.Title);

        JsonElement[] results = [.. run.GetProperty("results").EnumerateArray()];
        results.Select(r => r.GetProperty("ruleId").GetString()).Should().Equal("OBJ005", "NOCODE-MODEL", "INVALID_NODE_ID", "OBJ005");
        results.Select(r => r.GetProperty("level").GetString()).Should().Equal("error", "warning", "warning", "error");
        results.Select(r => r.GetProperty("ruleIndex").GetInt32()).Should().Equal(0, 1, 2, 0);
        results[0].GetProperty("message").GetProperty("text").GetString().Should().Be("Object 0x1018 lacks a name.");

        JsonElement[] physical = [.. results.Select(r => r.GetProperty("locations")[0].GetProperty("physicalLocation"))];
        physical[0].GetProperty("region").GetProperty("startLine").GetInt32().Should().Be(42);
        physical[1].TryGetProperty("region", out _).Should().BeFalse("a finding without a line has no region");
        physical[2].GetProperty("region").GetProperty("startLine").GetInt32().Should().Be(7);
        physical[0].GetProperty("artifactLocation").GetProperty("uri").GetString().Should().Be(RootUri + "/node.dcf");
        results[0].GetProperty("locations")[0].GetProperty("logicalLocations")[0].GetProperty("fullyQualifiedName").GetString().Should().Be("0x1018");
    }

    [Fact]
    public void Sarif_without_findings_is_a_valid_log_with_no_results()
    {
        using JsonDocument document = JsonDocument.Parse(SarifReportWriter.Write(Report(null)));

        JsonElement run = document.RootElement.GetProperty("runs")[0];
        run.GetProperty("results").GetArrayLength().Should().Be(0);
        run.GetProperty("tool").GetProperty("driver").GetProperty("rules").GetArrayLength().Should().Be(0);
    }

    [Theory]
    [InlineData(FindingOrigin.Model, "NOCODE-MODEL")]
    [InlineData(FindingOrigin.Text, "NOCODE-TEXT")]
    [InlineData(FindingOrigin.Profile, "NOCODE-PROFILE")]
    [InlineData(FindingOrigin.Reader, "NOCODE-READER")]
    [InlineData(FindingOrigin.DataSheet, "NOCODE-DATASHEET")]
    public void Findings_without_a_code_get_a_placeholder_rule_per_origin(FindingOrigin origin, string expected)
    {
        SarifReportWriter.PlaceholderRuleId(origin).Should().Be(expected);

        string sarif = SarifReportWriter.Write(Report(null, ReportFinding.Create(ReportSeverity.Error, null, "No code.", "0x1000", null, origin)));

        sarif.Should().Contain(expected).And.Contain("Finding without a rule code (");
    }

    [Fact]
    public void The_sarif_uri_of_a_path_with_spaces_and_non_ASCII_characters_is_escaped()
    {
        string path = Rooted("Meine Geräte", "Größe #1 100%.dcf");
        ValidationReport report = Report(path, SomeFindings()[0]);

        string uri = SarifReportWriter.ArtifactUri(report);

        uri.Should().Be(RootUri + "/Meine%20Ger%C3%A4te/Gr%C3%B6%C3%9Fe%20%231%20100%25.dcf");
        new Uri(uri).LocalPath.Should().Be(path);
        using JsonDocument document = JsonDocument.Parse(SarifReportWriter.Write(report));
        document.RootElement.GetProperty("runs")[0].GetProperty("artifacts")[0].GetProperty("location").GetProperty("uri").GetString().Should().Be(uri);
    }

    [Fact]
    public void The_sarif_uri_of_a_document_without_a_file_is_its_escaped_name()
    {
        ValidationReport report = Report(null) with { FileName = "Neues Gerät #1.eds" };

        SarifReportWriter.ArtifactUri(report).Should().Be("Neues%20Ger%C3%A4t%20%231.eds");
    }

    [Fact]
    public void Json_has_the_documented_shape()
    {
        string text = JsonReportWriter.Write(Report("/tmp/node.dcf", SomeFindings()));

        using JsonDocument document = JsonDocument.Parse(text);
        JsonElement root = document.RootElement;
        root.GetProperty("schemaVersion").GetInt32().Should().Be(JsonReportWriter.SchemaVersion);
        root.GetProperty("tool").GetProperty("name").GetString().Should().Be("EdsDcf Studio");
        root.GetProperty("tool").GetProperty("version").GetString().Should().Be("0.4.0");
        root.GetProperty("generatedAt").GetString().Should().Be("2026-12-21T07:30:15Z");
        root.GetProperty("document").GetProperty("fileName").GetString().Should().Be("node.dcf");
        root.GetProperty("document").GetProperty("filePath").GetString().Should().Be("/tmp/node.dcf");
        root.GetProperty("document").GetProperty("format").GetString().Should().Be("DCF");
        root.GetProperty("profile").GetProperty("declared").GetInt32().Should().Be(401);
        root.GetProperty("profile").GetProperty("name").GetString().Should().Be("CiA 401");
        root.GetProperty("profile").GetProperty("hasRules").GetBoolean().Should().BeTrue();
        root.GetProperty("profile").GetProperty("checked").GetBoolean().Should().BeTrue();
        root.GetProperty("checks").GetProperty("text").GetBoolean().Should().BeTrue();
        root.GetProperty("checks").GetProperty("readerDiagnostics").GetBoolean().Should().BeFalse();
        root.GetProperty("summary").GetProperty("errors").GetInt32().Should().Be(2);
        root.GetProperty("summary").GetProperty("warnings").GetInt32().Should().Be(2);
        root.GetProperty("summary").GetProperty("total").GetInt32().Should().Be(4);

        JsonElement[] findings = [.. root.GetProperty("findings").EnumerateArray()];
        findings.Should().HaveCount(4);
        findings[0].GetProperty("severity").GetString().Should().Be("error");
        findings[0].GetProperty("code").GetString().Should().Be("OBJ005");
        findings[0].GetProperty("line").GetInt32().Should().Be(42);
        findings[0].GetProperty("origin").GetString().Should().Be("text");
        findings[0].GetProperty("ruleTitle").GetString().Should().Be(RuleCatalog.Find("OBJ005")!.Title);
        findings[1].GetProperty("code").ValueKind.Should().Be(JsonValueKind.Null);
        findings[1].GetProperty("line").ValueKind.Should().Be(JsonValueKind.Null);
        findings[1].GetProperty("origin").GetString().Should().Be("model");
        findings[2].GetProperty("origin").GetString().Should().Be("reader");
    }

    [Fact]
    public void Json_round_trips_text_that_needs_escaping_and_keeps_non_ASCII_readable()
    {
        const string message = "quote \" backslash \\ newline\numlaut ä <tag> 日本";
        ReportFinding finding = ReportFinding.Create(ReportSeverity.Warning, "X1", message, "[Ä] k", 2, FindingOrigin.Text);

        string text = JsonReportWriter.Write(Report("/tmp/ä.dcf", finding));

        using JsonDocument document = JsonDocument.Parse(text);
        document.RootElement.GetProperty("findings")[0].GetProperty("message").GetString().Should().Be(message);
        text.Should().Contain("ä").And.Contain("日本");
    }

    [Fact]
    public void Json_of_a_new_document_has_no_file_path_and_no_profile()
    {
        ValidationReport report = Report(null) with { DeviceProfile = null, ProfileHasRules = false, ProfileCheckRan = false };

        using JsonDocument document = JsonDocument.Parse(JsonReportWriter.Write(report));

        document.RootElement.GetProperty("document").GetProperty("filePath").ValueKind.Should().Be(JsonValueKind.Null);
        document.RootElement.GetProperty("profile").GetProperty("declared").ValueKind.Should().Be(JsonValueKind.Null);
        document.RootElement.GetProperty("profile").GetProperty("checked").GetBoolean().Should().BeFalse();
        document.RootElement.GetProperty("findings").GetArrayLength().Should().Be(0);
    }

    [Theory]
    [InlineData(null, true, true, "no device profile declared")]
    [InlineData((ushort)401, true, true, "CiA 401 (checked)")]
    [InlineData((ushort)410, false, true, "CiA 410 (no rule set in EdsDcfNet)")]
    [InlineData((ushort)401, true, false, "CiA 401 (not checked)")]
    public void The_profile_status_says_what_was_done(ushort? profile, bool hasRules, bool ran, string expected)
        => (Report(null) with { DeviceProfile = profile, ProfileHasRules = hasRules, ProfileCheckRan = ran }).ProfileStatus.Should().Be(expected);

    [Fact]
    public void The_PDF_says_the_same()
    {
        ValidationReport[] reports = [Report(null), Report(Rooted("node.dcf"), SomeFindings())];

        reports.Should().AllSatisfy(r => ReportFormats.Document(r).ShouldSayWhat(ReportFormats.Render(r, ReportFormat.Markdown)));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void A_report_about_unsaved_changes_says_so(ReportFormat format)
    {
        string path = Rooted("node.dcf");
        string saved = ReportFormats.Render(Report(path), format);
        string draft = ReportFormats.Render(Report(path) with { IsUnsaved = true }, format);
        string isNew = ReportFormats.Render(Report(null) with { IsUnsaved = true }, format);

        if (format is ReportFormat.Json or ReportFormat.Sarif)
        {
            saved.Should().Contain("\"unsavedChanges\": false");
            draft.Should().Contain("\"unsavedChanges\": true");
            isNew.Should().Contain("\"unsavedChanges\": true");
        }
        else
        {
            saved.Should().NotContain("Draft");
            draft.Should().Contain("Draft — the document has unsaved changes");
            isNew.Should().Contain("Draft — the document was never saved");
        }
    }

    [Fact]
    public void The_PDF_says_that_changes_are_unsaved()
    {
        ValidationReport report = Report(Rooted("node.dcf")) with { IsUnsaved = true };

        ReportFormats.Document(report).ShouldSayWhat(MarkdownReportWriter.Write(report));
    }

    [Theory]
    [InlineData("[here](https://example.com)", "[here\\](https://example.com)")]
    [InlineData("[DeviceInfo] ProductName", "[DeviceInfo] ProductName")]
    public void Markdown_makes_no_link_from_text_of_a_file(string text, string escaped)
        => MarkdownReportWriter.Escape(text).Should().Be(escaped);
}

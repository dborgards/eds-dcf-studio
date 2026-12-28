using System.Text.Json;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Reports;

public sealed class FolderReportWriterTests
{
    // A rooted path of the platform the tests run on, and the file URI it must become.
    private static readonly string Root = OperatingSystem.IsWindows() ? @"C:\tmp" : "/tmp";
    private static readonly string RootUri = OperatingSystem.IsWindows() ? "file:///C:/tmp" : "file:///tmp";

    private static readonly DateTimeOffset Stamp = new(2026, 12, 21, 9, 30, 15, TimeSpan.FromHours(2));
    private static readonly ReportFormat[] AllFormats = [ReportFormat.Html, ReportFormat.Markdown, ReportFormat.Sarif, ReportFormat.Json];

    public static TheoryData<ReportFormat> Formats => [.. AllFormats];

    private static string Folder => Path.Join(Root, "my devices");

    private static FolderFile File(string relativePath)
        => new(Path.Join(Folder, relativePath.Replace('/', Path.DirectorySeparatorChar)), relativePath);

    private static ValidationReport Single(FolderFile file, DeviceDescriptionFormat format, ushort? profile, params ReportFinding[] findings)
        => new(
            Path.GetFileName(file.FullPath),
            file.FullPath,
            format,
            profile,
            profile is 401,
            format.IsIni(),
            format.IsIni(),
            false,
            "EdsDcf Studio",
            "0.4.0",
            Stamp,
            findings);

    private static FolderFileResult Read(string relativePath, DeviceDescriptionFormat format, ushort? profile, params ReportFinding[] findings)
    {
        FolderFile file = File(relativePath);
        return FolderFileResult.Read(file, format, Single(file, format, profile, findings));
    }

    private static ReportFinding Error(string code, string message, string location = "0x1018", int? line = 42)
        => ReportFinding.Create(ReportSeverity.Error, code, message, location, line, FindingOrigin.Text);

    private static ReportFinding Warning(string? code, string message)
        => ReportFinding.Create(ReportSeverity.Warning, code, message, "0x1000", null, FindingOrigin.Model);

    private static FolderReport Sample(bool complete = true, int skipped = 0, params FolderFileResult[] files)
        => new(Folder, "EdsDcf Studio", "0.4.0", Stamp, true, false, complete, skipped, files.Length == 0 ? SampleFiles() : files);

    private static FolderFileResult[] SampleFiles() =>
    [
        Read("clean.eds", DeviceDescriptionFormat.Eds, 401),
        Read("sub dir/nöde #1.dcf", DeviceDescriptionFormat.Dcf, 401, Error("OBJ005", "Object 0x1018 lacks a name."), Warning(null, "No code here.")),
        Read("warn_only|x*.xdd", DeviceDescriptionFormat.Xdd, null, Warning("OBJ009", "A warning <b>in</b> a file.")),
        FolderFileResult.Unreadable(File("sub dir/broken.xdc"), DeviceDescriptionFormat.Xdc, DeviceDocumentError.Malformed, "Unexpected end <of> file & more"),
        FolderFileResult.Unreadable(File("locked.eds"), DeviceDescriptionFormat.Eds, DeviceDocumentError.Unreadable, "Access denied"),
    ];

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    [Theory]
    [MemberData(nameof(Formats))]
    public void Every_format_is_english_text_with_unix_line_endings_and_a_final_line_feed(ReportFormat format)
    {
        string text = FolderReportFormats.Render(Sample(), format);

        text.Should().NotContain("\r").And.EndWith("\n").And.NotStartWith("\uFEFF");
        text.Should().Contain(format == ReportFormat.Sarif ? "my%20devices" : "my devices");
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void An_empty_folder_gives_a_report_without_files(ReportFormat format)
    {
        var report = new FolderReport(Folder, "EdsDcf Studio", "0.4.0", Stamp, true, true, true, 0, []);

        string text = FolderReportFormats.Render(report, format);

        text.Should().NotBeEmpty();
        if (format is ReportFormat.Html or ReportFormat.Markdown)
        {
            text.Should().Contain("No device descriptions found.");
        }
    }

    [Fact]
    public void The_totals_follow_from_the_files()
    {
        FolderTotals totals = Sample().Totals;

        totals.Should().Be(new FolderTotals(5, 1, 1, 1, 2, 1, 2));
        Sample().FolderName.Should().Be("my devices");
        Sample().ChecksRun.Should().Equal("model validation", "text validation (EDS, DCF)", "CAN-IDs (XDD, XDC)", "device profile");
        (Sample() with { ProfileCheckRan = false, ReaderDiagnosticsRan = true, DataSheetCheckRan = true }).ChecksRun
            .Should().Equal("model validation", "text validation (EDS, DCF)", "CAN-IDs (XDD, XDC)", "reader diagnostics (EDS, DCF)", "EDS of each DCF, XDD of each XDC");
    }

    [Fact]
    public void Markdown_has_the_facts_a_summary_table_and_the_findings_of_each_file_that_has_some()
    {
        string text = FolderMarkdownReportWriter.Write(Sample(skipped: 2));

        text.Should().StartWith("# Validation report: folder my devices\n\n");
        text.Should().Contain("- **Folder:** " + MarkdownReportWriter.Escape(Folder) + "\n")
            .And.Contain("- **Generated:** 2026-12-21T07:30:15Z\n")
            .And.Contain("- **Skipped folders:** 2 (links, or not readable)\n");
        text.Should().Contain("**Summary:** 5 files: 1 with errors, 1 with warnings only, 1 clean, 2 unreadable. 1 error, 2 warnings.\n");
        text.Should().Contain("| File | Format | Device profile | Errors | Warnings | State |\n| --- | --- | --- | --- | --- | --- |\n");
        text.Should().Contain("| clean.eds | EDS | CiA 401 (checked) | 0 | 0 | Clean |\n");
        text.Should().Contain("| sub dir/nöde #1.dcf | DCF | CiA 401 (checked) | 1 | 1 | Errors |\n");
        text.Should().Contain("| sub dir/broken.xdc | XDC | unknown (file not read) | 0 | 0 | Unreadable |\n");

        // One section for every file with findings or a failure; none for the clean one.
        text.Should().Contain("\n## sub dir/nöde #1.dcf\n\n**Summary:** 1 error, 1 warning.\n\n| Severity |");
        text.Should().NotContain("## clean.eds");
        text.Should().Contain("\n## sub dir/broken.xdc\n\nCould not be read (malformed): Unexpected end &lt;of&gt; file &amp; more\n");
        text.Should().Contain("Could not be read (unreadable): Access denied");
    }

    [Fact]
    public void Markdown_escapes_what_comes_from_the_file_names_and_messages()
    {
        string text = FolderMarkdownReportWriter.Write(Sample());

        text.Should().Contain("warn\\_only\\|x\\*.xdd");
        text.Should().Contain("A warning &lt;b&gt;in&lt;/b&gt; a file.");
        text.Should().NotContain("<b>");
    }

    [Fact]
    public void A_cancelled_run_says_so_in_every_human_format()
    {
        FolderMarkdownReportWriter.Write(Sample(complete: false)).Should().Contain("- **Scan:** cancelled; the files below are those reached so far");
        FolderHtmlReportWriter.Write(Sample(complete: false)).Should().Contain("<dt>Scan</dt><dd>cancelled; the files below are those reached so far</dd>");
        FolderMarkdownReportWriter.Write(Sample()).Should().NotContain("cancelled");
    }

    [Fact]
    public void Html_is_one_self_contained_page_with_the_table_and_encoded_texts()
    {
        string html = FolderHtmlReportWriter.Write(Sample(skipped: 1));

        html.Should().StartWith("<!DOCTYPE html>\n<html lang=\"en\">\n");
        html.Should().Contain("default-src 'none'; style-src 'unsafe-inline'").And.NotContain("<script");
        html.Should().Contain("<title>Validation report: folder my devices</title>");
        html.Should().Contain("<tr><th>File</th><th>Format</th><th>Device profile</th><th>Errors</th><th>Warnings</th><th>State</th></tr>");
        html.Should().Contain("<tr><td><code>clean.eds</code></td><td>EDS</td><td>CiA 401 (checked)</td><td class=\"num\">0</td><td class=\"num\">0</td><td class=\"\">Clean</td></tr>");
        html.Should().Contain("<td class=\"error\">Errors</td>").And.Contain("<td class=\"warning\">Warnings</td>").And.Contain("<td class=\"error\">Unreadable</td>");
        html.Should().Contain("<code>sub dir/n&#246;de #1.dcf</code>");
        html.Should().Contain("<h2>sub dir/n&#246;de #1.dcf</h2>").And.NotContain("<h2>clean.eds</h2>");
        html.Should().Contain("A warning &lt;b&gt;in&lt;/b&gt; a file.").And.NotContain("<b>");
        html.Should().Contain("<p class=\"error\">Could not be read (malformed): Unexpected end &lt;of&gt; file &amp; more</p>");
        html.Should().Contain("<dt>Skipped folders</dt><dd>1 (links, or not readable)</dd>");
    }

    [Fact]
    public void Json_has_the_documented_shape_and_reuses_the_shape_of_a_single_report_for_every_file()
    {
        JsonElement root = Parse(FolderJsonReportWriter.Write(Sample(skipped: 3)));

        root.GetProperty("schemaVersion").GetInt32().Should().Be(1);
        root.GetProperty("kind").GetString().Should().Be("folder");
        root.GetProperty("tool").GetProperty("name").GetString().Should().Be("EdsDcf Studio");
        root.GetProperty("generatedAt").GetString().Should().Be("2026-12-21T07:30:15Z");
        root.GetProperty("folder").GetProperty("path").GetString().Should().Be(Folder);
        root.GetProperty("folder").GetProperty("complete").GetBoolean().Should().BeTrue();
        root.GetProperty("folder").GetProperty("skippedFolders").GetInt32().Should().Be(3);
        root.GetProperty("checks").GetProperty("profile").GetBoolean().Should().BeTrue();
        root.GetProperty("checks").GetProperty("readerDiagnostics").GetBoolean().Should().BeFalse();

        JsonElement summary = root.GetProperty("summary");
        summary.GetProperty("files").GetInt32().Should().Be(5);
        summary.GetProperty("filesWithErrors").GetInt32().Should().Be(1);
        summary.GetProperty("filesWithWarningsOnly").GetInt32().Should().Be(1);
        summary.GetProperty("cleanFiles").GetInt32().Should().Be(1);
        summary.GetProperty("unreadableFiles").GetInt32().Should().Be(2);
        summary.GetProperty("errors").GetInt32().Should().Be(1);
        summary.GetProperty("warnings").GetInt32().Should().Be(2);

        JsonElement[] files = [.. root.GetProperty("files").EnumerateArray()];
        files.Select(f => f.GetProperty("path").GetString()).Should().Equal("clean.eds", "sub dir/nöde #1.dcf", "warn_only|x*.xdd", "sub dir/broken.xdc", "locked.eds");
        files.Select(f => f.GetProperty("status").GetString()).Should().Equal("clean", "errors", "warnings", "unreadable", "unreadable");

        // The shape of a single report: document, profile, checks, summary, findings.
        JsonElement errors = files[1];
        errors.GetProperty("document").GetProperty("fileName").GetString().Should().Be("nöde #1.dcf");
        errors.GetProperty("document").GetProperty("format").GetString().Should().Be("DCF");
        errors.GetProperty("profile").GetProperty("declared").GetInt32().Should().Be(401);
        errors.GetProperty("summary").GetProperty("total").GetInt32().Should().Be(2);
        errors.GetProperty("findings").GetArrayLength().Should().Be(2);
        errors.GetProperty("findings")[0].GetProperty("code").GetString().Should().Be("OBJ005");
        errors.GetProperty("findings")[0].GetProperty("line").GetInt32().Should().Be(42);

        JsonElement unreadable = files[3];
        unreadable.GetProperty("error").GetProperty("kind").GetString().Should().Be("malformed");
        unreadable.GetProperty("error").GetProperty("message").GetString().Should().Be("Unexpected end <of> file & more");
        unreadable.GetProperty("document").GetProperty("format").GetString().Should().Be("XDC");
        unreadable.TryGetProperty("findings", out _).Should().BeFalse();
        files[4].GetProperty("error").GetProperty("kind").GetString().Should().Be("unreadable");
    }

    [Fact]
    public void Json_of_a_cancelled_run_says_it_is_incomplete()
        => Parse(FolderJsonReportWriter.Write(Sample(complete: false))).GetProperty("folder").GetProperty("complete").GetBoolean().Should().BeFalse();

    [Theory]
    [InlineData("a b/c#d%e.eds", "a%20b/c%23d%25e.eds")]
    [InlineData("Geräte/ü ö.eds", "Ger%C3%A4te/%C3%BC%20%C3%B6.eds")]
    [InlineData("plain.eds", "plain.eds")]
    [InlineData("x/y+z&q=1.dcf", "x/y%2Bz%26q%3D1.dcf")]
    public void A_relative_uri_percent_encodes_every_segment_as_utf8(string relative, string expected)
        => FolderSarifReportWriter.RelativeUri(relative).Should().Be(expected);

    [Fact]
    public void The_base_uri_is_the_folder_as_a_file_uri_with_a_closing_slash()
    {
        FolderSarifReportWriter.BaseUri(Folder).Should().Be(RootUri + "/my%20devices/");
        FolderSarifReportWriter.BaseUri(Folder + Path.DirectorySeparatorChar).Should().Be(RootUri + "/my%20devices/");
        FolderSarifReportWriter.BaseUri("relative/folder").Should().BeNull();
    }

    [Fact]
    public void Sarif_is_one_run_whose_results_point_to_the_files_relative_to_the_named_folder()
    {
        JsonElement root = Parse(FolderSarifReportWriter.Write(Sample(skipped: 1)));

        root.GetProperty("version").GetString().Should().Be("2.1.0");
        root.GetProperty("$schema").GetString().Should().Be(SarifReportWriter.SchemaUri);
        JsonElement run = root.GetProperty("runs").EnumerateArray().Should().ContainSingle().Subject;

        run.GetProperty("originalUriBaseIds").GetProperty("SCANROOT").GetProperty("uri").GetString()
            .Should().Be(RootUri + "/my%20devices/");

        JsonElement[] artifacts = [.. run.GetProperty("artifacts").EnumerateArray()];
        artifacts.Select(a => a.GetProperty("location").GetProperty("uri").GetString())
            .Should().Equal("clean.eds", "sub%20dir/n%C3%B6de%20%231.dcf", "warn_only%7Cx%2A.xdd", "sub%20dir/broken.xdc", "locked.eds");
        artifacts.Should().OnlyContain(a => a.GetProperty("location").GetProperty("uriBaseId").GetString() == "SCANROOT");
        artifacts[1].GetProperty("properties").GetProperty("deviceProfile").GetString().Should().Be("CiA 401");

        JsonElement[] results = [.. run.GetProperty("results").EnumerateArray()];
        results.Should().HaveCount(5, "two findings of one file, one of another, and one result for each unreadable file");
        foreach (JsonElement result in results)
        {
            JsonElement location = result.GetProperty("locations")[0].GetProperty("physicalLocation").GetProperty("artifactLocation");
            location.GetProperty("uriBaseId").GetString().Should().Be("SCANROOT");
            int index = location.GetProperty("index").GetInt32();
            artifacts[index].GetProperty("location").GetProperty("uri").GetString().Should().Be(location.GetProperty("uri").GetString());
        }

        JsonElement first = results[0];
        first.GetProperty("ruleId").GetString().Should().Be("OBJ005");
        first.GetProperty("level").GetString().Should().Be("error");
        first.GetProperty("locations")[0].GetProperty("physicalLocation").GetProperty("artifactLocation").GetProperty("uri").GetString()
            .Should().Be("sub%20dir/n%C3%B6de%20%231.dcf");
        first.GetProperty("locations")[0].GetProperty("physicalLocation").GetProperty("region").GetProperty("startLine").GetInt32().Should().Be(42);

        JsonElement[] rules = [.. run.GetProperty("tool").GetProperty("driver").GetProperty("rules").EnumerateArray()];
        foreach (JsonElement result in results)
        {
            rules[result.GetProperty("ruleIndex").GetInt32()].GetProperty("id").GetString().Should().Be(result.GetProperty("ruleId").GetString());
        }

        results.Select(r => r.GetProperty("ruleId").GetString()).Should().Equal("OBJ005", "NOCODE-MODEL", "OBJ009", "FOLDER-MALFORMED", "FOLDER-UNREADABLE");
        results[3].GetProperty("message").GetProperty("text").GetString().Should().Be("Unexpected end <of> file & more");
        results[3].GetProperty("level").GetString().Should().Be("error");

        run.GetProperty("invocations")[0].GetProperty("executionSuccessful").GetBoolean().Should().BeTrue();
        run.GetProperty("properties").GetProperty("skippedFolders").GetInt32().Should().Be(1);
    }

    [Fact]
    public void Sarif_of_a_cancelled_run_is_not_a_successful_execution()
        => Parse(FolderSarifReportWriter.Write(Sample(complete: false))).GetProperty("runs")[0].GetProperty("invocations")[0]
            .GetProperty("executionSuccessful").GetBoolean().Should().BeFalse();

    [Fact]
    public void The_single_file_writers_still_write_what_they_wrote()
    {
        FolderFileResult file = SampleFiles()[1];

        // The folder writers reuse the building blocks; the single-file formats must not change.
        JsonReportWriter.Write(file.Report!).Should().Contain("\"fileName\": \"nöde #1.dcf\"").And.Contain("\"total\": 2");
        MarkdownReportWriter.Write(file.Report!).Should().Contain("| Severity | Rule | Location | Line | Message | Reference |");
        SarifReportWriter.Write(file.Report!).Should().Contain(SarifReportWriter.ArtifactUri(file.Report!));
    }

    [Fact]
    public void The_PDF_says_the_same()
    {
        FolderReport[] reports =
        [
            Sample(), Sample(complete: false, skipped: 2),
            new FolderReport(Folder, "EdsDcf Studio", "0.4.0", Stamp, true, true, true, 0, []),
        ];

        reports.Should().AllSatisfy(r => FolderReportFormats.Document(r).ShouldSayWhat(FolderReportFormats.Render(r, ReportFormat.Markdown)));
    }
}

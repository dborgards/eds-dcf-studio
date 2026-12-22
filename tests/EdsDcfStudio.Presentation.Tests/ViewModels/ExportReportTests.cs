using System.Text;
using System.Text.Json;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class ExportReportTests : IDisposable
{
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public ExportReportTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string Target(string fileName) => Path.Join(_directory, fileName);

    // A copy of a test file, so that "the device file is untouched" can be checked on a file nothing else uses.
    private string CopyOf(string testFile)
    {
        string copy = Path.Join(_directory, "device files", testFile);
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.Copy(Harness.TestFile(testFile), copy);
        return copy;
    }

    // The sample node without vendor and product name: findings of the mandatory-entry rules.
    private string BrokenCopy()
    {
        string copy = Path.Join(_directory, "device files", "broken-node.dcf");
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.WriteAllLines(
            copy,
            File.ReadLines(Harness.TestFile("sample-node.dcf"))
                .Where(l => !l.StartsWith("VendorName=", StringComparison.Ordinal) && !l.StartsWith("ProductName=", StringComparison.Ordinal)));
        return copy;
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);

    private async Task<Harness> OpenedAsync(string? reportTo, string? device = null)
    {
        var harness = new Harness(reportTo: reportTo, time: new FixedClock(Now));
        await harness.Main.OpenFileAsync(device ?? CopyOf("sample-node.dcf"));
        return harness;
    }

    [Theory]
    [InlineData("report.html", "<!DOCTYPE html>")]
    [InlineData("report.md", "# Validation report:")]
    [InlineData("report.sarif", "\"version\": \"2.1.0\"")]
    [InlineData("report.json", "\"schemaVersion\": 1")]
    public async Task The_extension_of_the_chosen_file_picks_the_format(string fileName, string expected)
    {
        string target = Target(fileName);
        Harness harness = await OpenedAsync(target);

        await harness.Main.ExportReportCommand.ExecuteAsync(null);

        File.ReadAllText(target).Should().Contain(expected).And.Contain("sample-node.dcf");
        harness.Main.StatusText.Should().Be($"Report written to {fileName}");
        harness.FilePicker.SuggestedReportName.Should().Be("sample-node-report");
    }

    [Fact]
    public async Task The_file_is_UTF8_without_a_byte_order_mark_and_has_unix_line_endings()
    {
        string target = Target("report.md");
        Harness harness = await OpenedAsync(target);

        await harness.Main.ExportReportCommand.ExecuteAsync(null);

        byte[] bytes = File.ReadAllBytes(target);
        bytes.Take(3).Should().NotEqual(Encoding.UTF8.GetPreamble());
        Encoding.UTF8.GetString(bytes).Should().NotContain("\r").And.Contain("- **Generated:** 2026-12-21T08:00:00Z");
    }

    [Fact]
    public async Task The_report_names_the_version_of_the_application_and_holds_all_findings_even_when_a_filter_hides_some()
    {
        string target = Target("report.json");
        Harness harness = await OpenedAsync(target, BrokenCopy());
        DocumentViewModel document = harness.Document;
        int all = document.Issues.Count;
        all.Should().BeGreaterThan(0, "the sample has findings to export");
        document.ShowErrors = false;
        document.ShowWarnings = false;
        document.VisibleIssues.Should().BeEmpty();

        await harness.Main.ExportReportCommand.ExecuteAsync(null);

        using JsonDocument json = JsonDocument.Parse(File.ReadAllText(target));
        json.RootElement.GetProperty("findings").GetArrayLength().Should().Be(all);
        json.RootElement.GetProperty("summary").GetProperty("total").GetInt32().Should().Be(all);
        json.RootElement.GetProperty("tool").GetProperty("version").GetString().Should().Be(Harness.Info.Version);
        json.RootElement.GetProperty("document").GetProperty("fileName").GetString().Should().Be("broken-node.dcf");
        json.RootElement.GetProperty("checks").GetProperty("profile").GetBoolean().Should().BeTrue("profile checking is on by default");
    }

    [Fact]
    public async Task The_device_file_is_never_the_target()
    {
        string device = CopyOf("sample-node.dcf");
        string before = File.ReadAllText(device);
        Harness harness = await OpenedAsync(device, device);

        await harness.Main.ExportReportCommand.ExecuteAsync(null);

        File.ReadAllText(device).Should().Be(before);
        harness.Main.StatusText.Should().Be("Report not written: sample-node.dcf is an open device description. Choose another file.");
    }

    [Fact]
    public async Task Another_open_device_file_is_not_a_target_either()
    {
        string other = CopyOf("sample-device.eds");
        string before = File.ReadAllText(other);
        Harness harness = await OpenedAsync(other);
        await harness.Main.OpenFileAsync(other);
        harness.Main.ActiveDocument = harness.Main.Documents.Single(d => d.Title == "sample-node.dcf");

        await harness.Main.ExportReportCommand.ExecuteAsync(null);

        File.ReadAllText(other).Should().Be(before);
        harness.Main.StatusText.Should().Contain("Report not written");
    }

    [Theory]
    [InlineData("report")]
    [InlineData("report.txt")]
    public async Task An_extension_that_is_no_report_format_writes_nothing(string fileName)
    {
        string target = Target(fileName);
        Harness harness = await OpenedAsync(target);

        await harness.Main.ExportReportCommand.ExecuteAsync(null);

        File.Exists(target).Should().BeFalse();
        harness.Main.StatusText.Should().Be($"Report not written: {fileName} must end in .html, .md, .sarif or .json");
    }

    [Fact]
    public async Task A_failure_to_write_is_reported_in_the_status_line_and_does_not_throw()
    {
        string target = Path.Join(_directory, "no such folder", "report.html");
        Harness harness = await OpenedAsync(target);

        Func<Task> export = () => harness.Main.ExportReportCommand.ExecuteAsync(null);

        await export.Should().NotThrowAsync();
        harness.Main.StatusText.Should().StartWith("Could not write the report report.html: ");
        harness.Main.HasDocument.Should().BeTrue();
    }

    [Fact]
    public async Task Cancelling_the_dialog_changes_nothing()
    {
        Harness harness = await OpenedAsync(reportTo: null);
        string status = harness.Main.StatusText;

        await harness.Main.ExportReportCommand.ExecuteAsync(null);

        harness.Main.StatusText.Should().Be(status);
        Directory.EnumerateFiles(_directory, "*", SearchOption.TopDirectoryOnly).Should().BeEmpty();
    }

    [Fact]
    public async Task The_command_needs_an_open_document_and_is_offered_by_the_palette()
    {
        var harness = new Harness(reportTo: Target("report.html"));
        harness.Main.ExportReportCommand.CanExecute(null).Should().BeFalse();

        await harness.Main.OpenFileAsync(CopyOf("sample-node.dcf"));

        harness.Main.ExportReportCommand.CanExecute(null).Should().BeTrue();
        harness.Main.Palette.Open();
        harness.Main.Palette.Results.Select(r => r.Title).Should().Contain("Export report…");
    }

    [Fact]
    public async Task A_new_document_can_be_exported_too()
    {
        string target = Target("new.json");
        var harness = new Harness(reportTo: target, time: new FixedClock(Now));
        harness.Main.NewCommand.Execute(null);
        harness.Main.NewDevice.VendorName = "Test Vendor";
        harness.Main.NewDevice.CreateCommand.Execute(null);
        harness.Document.IsNew.Should().BeTrue();

        await harness.Main.ExportReportCommand.ExecuteAsync(null);

        using JsonDocument json = JsonDocument.Parse(File.ReadAllText(target));
        json.RootElement.GetProperty("document").GetProperty("filePath").ValueKind.Should().Be(JsonValueKind.Null);
    }
}

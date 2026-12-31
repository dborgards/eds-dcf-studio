using System.Text;
using System.Text.Json;
using EdsDcfStudio.Core.Reports;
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
    public async Task A_PDF_is_written_from_the_same_report()
    {
        string target = Target("report.PDF");
        Harness harness = await OpenedAsync(target, BrokenCopy());

        await harness.Main.ExportReportCommand.ExecuteAsync(null);

        File.ReadAllText(target).Should().Be("%PDF-Validation report: broken-node.dcf");
        harness.Pdf.Last!.Facts.Should().Contain(("Generated", "2026-12-21T08:00:00Z"));
        harness.Pdf.Last.Sections.Should().ContainSingle().Which.Rows.Should().HaveCount(harness.Document.Issues.Count);
        harness.Main.StatusText.Should().Be("Report written to report.PDF");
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
        harness.Main.StatusText.Should().Be($"Report not written: {fileName} must end in .html, .md, .pdf, .sarif or .json");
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

    private static void Link(string link, string target)
    {
        try
        {
            File.CreateSymbolicLink(link, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("This account cannot create symbolic links: " + ex.Message);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_link_to_an_open_device_file_is_not_a_target(bool openedThroughTheLink)
    {
        string device = CopyOf("sample-device.eds");
        byte[] before = File.ReadAllBytes(device);
        string report = Target("report.json");
        Link(report, device);
        string alias = Target("alias.eds");
        Link(alias, device);
        Harness harness = await OpenedAsync(report, openedThroughTheLink ? alias : device);

        await harness.Main.ExportReportCommand.ExecuteAsync(null);

        File.ReadAllBytes(device).Should().Equal(before);
        new FileInfo(report).LinkTarget.Should().Be(device);
        harness.Main.StatusText.Should().Be("Report not written: report.json is an open device description. Choose another file.");
    }

    [Fact]
    public async Task A_relative_way_to_an_open_device_file_is_not_a_target()
    {
        string device = CopyOf("sample-node.dcf");
        byte[] before = File.ReadAllBytes(device);
        string folder = Path.GetDirectoryName(device)!;
        Harness harness = await OpenedAsync(Path.Join(folder, "..", "device files", "sample-node.dcf"), device);

        await harness.Main.ExportReportCommand.ExecuteAsync(null);

        File.ReadAllBytes(device).Should().Equal(before);
        harness.Main.StatusText.Should().Contain("is an open device description");
    }

    [Fact]
    public async Task A_link_to_a_file_that_is_not_open_is_replaced_and_not_followed()
    {
        string closed = CopyOf("sample-device.eds");
        byte[] before = File.ReadAllBytes(closed);
        string report = Target("report.json");
        Link(report, closed);
        Harness harness = await OpenedAsync(report);

        await harness.Main.ExportReportCommand.ExecuteAsync(null);

        File.ReadAllBytes(closed).Should().Equal(before);
        new FileInfo(report).LinkTarget.Should().BeNull();
        File.ReadAllText(report).Should().Contain("sample-node.dcf");
    }

    [Fact]
    public async Task A_second_name_of_an_open_device_file_is_replaced_and_the_device_file_stays()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("The hard link is made with ln.");
        }

        string device = CopyOf("sample-device.eds");
        byte[] before = File.ReadAllBytes(device);
        string report = Target("report.json");
        using (var ln = System.Diagnostics.Process.Start("ln", [device, report]))
        {
            await ln.WaitForExitAsync(TestContext.Current.CancellationToken);
            ln.ExitCode.Should().Be(0);
        }

        Harness harness = await OpenedAsync(report, device);

        await harness.Main.ExportReportCommand.ExecuteAsync(null);

        File.ReadAllBytes(device).Should().Equal(before);
        File.ReadAllText(report).Should().Contain("\"schemaVersion\"");
    }

    [Fact]
    public async Task An_existing_report_is_replaced_and_nothing_else_is_left_behind()
    {
        string report = Target("report.md");
        File.WriteAllText(report, "an older report");
        Harness harness = await OpenedAsync(report);

        await harness.Main.ExportReportCommand.ExecuteAsync(null);

        File.ReadAllText(report).Should().StartWith("# Validation report:");
        Directory.GetFiles(_directory).Should().Equal(report);
    }

    [Fact]
    public async Task A_write_protected_report_stays_as_it_is()
    {
        string report = Target("report.md");
        File.WriteAllText(report, "kept");
        File.SetAttributes(report, FileAttributes.ReadOnly);
        try
        {
            Harness harness = await OpenedAsync(report);

            await harness.Main.ExportReportCommand.ExecuteAsync(null);

            File.ReadAllText(report).Should().Be("kept");
            harness.Main.StatusText.Should().StartWith("Could not write the report report.md: ");
            Directory.GetFiles(_directory).Should().Equal(report);
        }
        finally
        {
            File.SetAttributes(report, FileAttributes.Normal);
        }
    }

    [Theory]
    [InlineData("dictionary.html", "<!DOCTYPE html>")]
    [InlineData("dictionary.md", "# Object dictionary: sample-device.eds")]
    [InlineData("dictionary.csv", "Index,Sub-index,Name")]
    [InlineData("dictionary.json", null)]
    public async Task The_object_dictionary_is_exported_whole(string fileName, string? expected)
    {
        string directory = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;
        try
        {
            string target = Path.Join(directory, fileName);
            Harness harness = new(reportTo: target);
            harness.Main.ExportDictionaryCommand.CanExecute(null).Should().BeFalse("no document is open");
            await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
            harness.Document.SearchText = "1000";

            await harness.Main.ExportDictionaryCommand.ExecuteAsync(null);

            harness.FilePicker.SuggestedReportName.Should().Be("sample-device-object-dictionary");
            harness.FilePicker.OfferedReportFormats.Should().Equal(DictionaryReportFormats.All);
            if (expected is null)
            {
                File.Exists(target).Should().BeFalse();
                harness.Main.StatusText.Should().Be($"Report not written: {fileName} must end in .html, .md, .pdf or .csv");
            }
            else
            {
                File.ReadAllText(target).Should().StartWith(expected).And.Contain("0x1018", "the search does not narrow the export");
                harness.Main.StatusText.Should().Be($"Report written to {fileName}");
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("1234", true)]
    [InlineData("much too much", false)]
    public async Task Typed_text_is_applied_before_the_dictionary_is_exported(string typed, bool isWritten)
    {
        string target = Target("dictionary.csv");
        Harness harness = await OpenedAsync(target);
        harness.Document.GoTo(0x1017, null);
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = typed;

        await harness.Main.ExportDictionaryCommand.ExecuteAsync(null);

        field.IsEditing.Should().Be(!isWritten);
        File.Exists(target).Should().Be(isWritten);
        if (isWritten)
        {
            File.ReadAllLines(target).Should().Contain(l => l.StartsWith("0x1017,", StringComparison.Ordinal) && l.Contains(",1234,", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Without_a_document_nothing_is_exported()
    {
        var harness = new Harness(reportTo: Target("report.md"));

        await harness.Main.ExportReportCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedReportName.Should().BeNull();
    }

    // The report is about what the user sees, and says that it is not saved.
    [Theory]
    [InlineData("1234", true)]
    [InlineData("much too much", false)]
    public async Task Typed_text_is_applied_before_the_findings_are_exported(string typed, bool isWritten)
    {
        string target = Target("report.md");
        Harness harness = await OpenedAsync(target);
        harness.Document.GoTo(0x1017, null);
        ObjectFieldViewModel field = harness.Document.SelectedEntry!.DefaultValueField;
        field.BeginEdit();
        field.EditText = typed;

        await harness.Main.ExportReportCommand.ExecuteAsync(null);

        field.IsEditing.Should().Be(!isWritten);
        harness.Document.IsModified.Should().Be(isWritten);
        File.Exists(target).Should().Be(isWritten);
        if (isWritten)
        {
            File.ReadAllText(target).Should().Contain("Draft");
        }
    }
}

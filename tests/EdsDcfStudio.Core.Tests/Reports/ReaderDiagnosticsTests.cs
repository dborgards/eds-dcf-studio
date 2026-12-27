using System.Text.Json;
using EdsDcfNet.Diagnostics;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Core.Tests.Reports;

public sealed class ReaderDiagnosticsTests
{
    private static DeviceReview Review(DeviceDocument doc, bool modified = false)
        => new(doc, ValidationReport.Create(doc, null, [], "1.4.0", DateTimeOffset.UnixEpoch), modified, null);

    [Theory]
    [InlineData("sample-device.eds", "AccessType=ro", "UNKNOWN_ACCESS_TYPE_TOKEN")]
    [InlineData("sample-node.dcf", "AccessType=ro", "UNKNOWN_ACCESS_TYPE_TOKEN")]
    [InlineData("convert-device.xdd", "accessType=\"ro\"", "XDD_UNKNOWN_ACCESS_TYPE")]
    [InlineData("roundtrip/crlf.xdc", "accessType=\"ro\"", "XDD_UNKNOWN_ACCESS_TYPE")]
    public async Task Original_reader_repairs_survive_edits_and_file_replacement(string sample, string token, string code)
    {
        var cancellation = TestContext.Current.CancellationToken;
        string original = await File.ReadAllTextAsync(TestFiles.PathOf(sample), cancellation);
        int start = original.IndexOf(token, StringComparison.Ordinal);
        string broken = original.Remove(start, token.Length)
            .Insert(start, token.Replace("ro", "banana", StringComparison.Ordinal));
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Join(folder.FullName, Path.GetFileName(sample));
            await File.WriteAllTextAsync(path, broken, cancellation);
            var doc = await new DeviceDocumentService().OpenAsync(path, cancellation);
            await File.WriteAllTextAsync(path, original, cancellation);
            doc.DeviceInfo.ProductName = "Edited";
            var review = Review(doc, modified: true);
            using var json = JsonDocument.Parse(review.Render(ReviewExport.Archive, ReportFormat.Json));
            json.RootElement.TryGetProperty("sha256", out _).Should().BeFalse();
            var validation = json.RootElement.GetProperty("validation");
            validation.GetProperty("readerSource").GetString().Should().Be("lastSavedSource");
            var repair = validation.GetProperty("reader").EnumerateArray().Single(d => d.GetProperty("code").GetString() == code);
            repair.GetProperty("rawValue").GetString().Should().Be("banana");
            repair.GetProperty("coercedTo").GetString().Should().Be("ro");
            repair.GetProperty("severity").GetString().Should().Be("warning");
            string markdown = review.Render(ReviewExport.Supplier, ReportFormat.Markdown);
            markdown.Should().Contain("last saved source").And.Contain("banana");
            review.Render(ReviewExport.Supplier, ReportFormat.Html).Should().Contain(code).And.Contain("banana");
            review.Document(ReviewExport.Supplier).ShouldSayWhat(markdown);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Reader_repairs_change_the_supplier_decision_even_without_validation_findings()
    {
        var doc = await new DeviceDocumentService().OpenAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken);
        doc.ObjectDictionary.Objects[0x1018].SubObjects[3] = new CanOpenSubObject { SubIndex = 3, DefaultValue = "0x00010002" };
        var validation = ValidationReport.Create(doc, null, [], "1.4.0", DateTimeOffset.UnixEpoch)
            with
        { ProfileCheckRan = true, ProfileHasRules = true };
        var targets = new TargetMatrix(doc.FileName, "eds", false, null, "1.4.0", DateTimeOffset.UnixEpoch, []);
        string Decide() => new DeviceReview(doc, validation, false, targets).Decision;

        doc.ReaderDiagnostics = [];
        Decide().Should().Be("Passed within checked scope");
        doc.ReaderDiagnostics = [new ParseDiagnostic(ParseSeverity.Warning, "REPAIR", "1000", "Coerced value")];
        Decide().Should().Be("Review required");
        doc.ReaderDiagnostics = [new ParseDiagnostic(ParseSeverity.Error, "LOSS", "1000", "Incomplete model")];
        Decide().Should().Be("Rework required");
    }

    [Fact]
    public async Task Saving_a_new_device_distinguishes_a_clean_read_from_no_source()
    {
        var doc = DeviceDocument.ForNewDataSheet("new.eds", new ElectronicDataSheet());
        using var snapshot = JsonDocument.Parse(Review(doc).Render(ReviewExport.Archive, ReportFormat.Json));
        snapshot.RootElement.GetProperty("validation").TryGetProperty("reader", out _).Should().BeFalse();
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var saved = await new DeviceDocumentService().SaveAsync(doc, Path.Join(folder.FullName, doc.FileName), TestContext.Current.CancellationToken);
            using var json = JsonDocument.Parse(Review(saved).Render(ReviewExport.Archive, ReportFormat.Json));
            json.RootElement.GetProperty("validation").GetProperty("reader").GetArrayLength().Should().Be(0);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}

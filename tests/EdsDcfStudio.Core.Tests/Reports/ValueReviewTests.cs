using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Reports;

public sealed class ValueReviewTests
{
    [Theory]
    [InlineData("OBJ003", "Error", "No findings")]
    [InlineData("VAL001", "Error", "No findings")]
    [InlineData("VAL005", "Warning", "No findings")]
    [InlineData("OBJ001", "No findings", "Error")]
    [InlineData(null, "Error", "No findings")]
    public async Task Value_failures_are_distinct_from_structure_in_every_report(string? code, string values, string syntax)
    {
        var file = await new DeviceDocumentService().OpenAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken);
        var issue = code is null
            ? DocumentFinding.FromModel(new ValidationIssue("ObjectDictionary.Objects[0x1000].DefaultValue", "Out of range")).ToReportFinding()
            : ReportFinding.Create(code == "VAL005" ? ReportSeverity.Warning : ReportSeverity.Error,
                code, "Check field", "0x1000", 27, FindingOrigin.Text);
        var review = new DeviceReview(file, ValidationReport.Create(file, null, [issue], "1.4.0", DateTimeOffset.UnixEpoch), false, null);
        var pdf = review.Document(ReviewExport.Supplier);
        var rows = pdf.Sections.First().Rows.ToDictionary(r => r[0], r => r[1]);
        rows["Data types and value ranges"].Should().Be(values);
        rows["Structure and syntax"].Should().Be(syntax);
        pdf.ShouldSayWhat(review.Render(ReviewExport.Supplier, ReportFormat.Markdown));
        review.Render(ReviewExport.Supplier, ReportFormat.Html).Should().Contain("Data types and value ranges").And.Contain("0x1000");
    }

    [Theory]
    [InlineData("ObjectDictionary.Objects[0x1000].LowLimit", "Error")]
    [InlineData(null, "Not assessed")]
    public async Task Public_addressed_findings_keep_the_original_field_or_leave_scope_unknown(string? path, string expected)
    {
        var file = await new DeviceDocumentService().OpenAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken);
        var issue = ReportFinding.Create(ReportSeverity.Error, null, "Check field", "0x1000", 27, FindingOrigin.Model, path);
        var review = new DeviceReview(file, ValidationReport.Create(file, null, [issue], "1.4.0", DateTimeOffset.UnixEpoch), false, null);
        review.Document(ReviewExport.Supplier).Sections.First().Rows.Single(r => r[0] == "Data types and value ranges")[1]
            .Should().Be(expected);
        review.Document(ReviewExport.Supplier).Sections.First().Rows.Single(r => r[0] == "Structure and syntax")[1]
            .Should().Be(path is null ? "Not assessed" : "No findings");
    }

    [Fact]
    public async Task Absent_text_checks_do_not_imply_a_pass()
    {
        var file = await new DeviceDocumentService().OpenAsync(TestFiles.PathOf("convert-device.xdd"), TestContext.Current.CancellationToken);
        var review = new DeviceReview(file, ValidationReport.Create(file, null, [], "1.4.0", DateTimeOffset.UnixEpoch), false, null);
        review.Document(ReviewExport.Supplier).Sections.First().Rows.Single(r => r[0] == "Data types and value ranges")[1]
            .Should().Be("Not assessed");
    }
}

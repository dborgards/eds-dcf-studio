using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Core.Tests.Reports;

public sealed class ConversionReportTests
{
    private static ConversionReport Report(params NamedConversionLoss[] losses) => new(
        new ComparedDocument("valve.eds", "/devices/valve.eds", DeviceDescriptionFormat.Eds, true),
        new ComparedDocument("valve.xdd", null, DeviceDescriptionFormat.Xdd),
        losses,
        "EdsDcf Studio", "1.3.0", new DateTimeOffset(2026, 12, 25, 9, 0, 0, TimeSpan.Zero));

    private static readonly NamedConversionLoss[] Losses =
    [
        new(new(ConversionLossKind.Dropped, ConversionLoss.CommentsPlace, Before: "2"), ""),
        new(new(ConversionLossKind.Dropped, "[DeviceInfo]", "CompactPDO", "0x5"), ""),
        new(new(ConversionLossKind.Altered, "[2000]", "AccessType", "rww", "rw", 0x2000), "Valve | position"),
        new(new(ConversionLossKind.Dropped, "[Tool1]"), ""),
        new(new(ConversionLossKind.Added, "[1003sub1]", Index: 0x1003, SubIndex: 1), "Error field / Entry 1"),
        new(new(ConversionLossKind.Added, "[FileInfo]", "CreatedBy", After: "<me>"), ""),
    ];

    [Fact]
    public void Markdown_has_a_table_for_each_kind_of_difference()
        => ConversionReportFormats.Render(Report(Losses), ReportFormat.Markdown).Should().Be("""
            # Conversion: valve.eds to XDD

            - **Source:** /devices/valve.eds (EDS, with unsaved changes)
            - **Converted to:** XDD
            - **New file:** valve.xdd (XDD)
            - **Note:** The differences are those at the conversion. Later changes to either file are not in this report.
            - **Tool:** EdsDcf Studio 1.3.0
            - **Generated:** 2026-12-25T09:00:00Z

            ## Result

            | Difference | Number |
            | --- | --- |
            | Not carried over | 3 |
            | Changed | 1 |
            | Added | 2 |

            ## Not carried over

            | Object | Name | Place | Entry | Value in the EDS |
            | --- | --- | --- | --- | --- |
            | – | – | Comments of the file | Number of comments | 2 |
            | – | – | [DeviceInfo] | CompactPDO | 0x5 |
            | – | – | [Tool1] | (all of it) | – |

            ## Changed

            | Object | Name | Place | Entry | Value in the EDS | Value in the XDD |
            | --- | --- | --- | --- | --- | --- |
            | 0x2000 | Valve \| position | [2000] | AccessType | rww | rw |

            ## Added

            | Object | Name | Place | Entry | Value in the XDD |
            | --- | --- | --- | --- | --- |
            | 0x1003:01 | Error field / Entry 1 | [1003sub1] | (all of it) | – |
            | – | – | [FileInfo] | CreatedBy | &lt;me&gt; |

            """.ReplaceLineEndings("\n"));

    [Fact]
    public void Html_is_one_page_with_the_same_tables_and_encoded_values()
    {
        string html = ConversionReportFormats.Render(Report(Losses), ReportFormat.Html);

        html.Should().StartWith("<!DOCTYPE html>").And.Contain("<h2>Not carried over</h2>").And.Contain("<h2>Changed</h2>").And.Contain("<h2>Added</h2>")
            .And.Contain("<td>Valve | position</td>").And.Contain("&lt;me&gt;").And.NotContain("<me>");
    }

    [Fact]
    public void A_kind_without_differences_has_no_table()
        => ConversionReportFormats.Render(Report(Losses[2]), ReportFormat.Markdown).Should().Contain("## Changed")
            .And.NotContain("Not carried over").And.NotContain("Added");

    [Theory]
    [InlineData(ReportFormat.Html)]
    [InlineData(ReportFormat.Markdown)]
    public void Without_differences_it_says_that_everything_was_carried_over(ReportFormat format)
        => ConversionReportFormats.Render(Report(), format).Should().Contain("Everything was carried over.").And.NotContain("Result");

    [Theory]
    [InlineData(ReportFormat.Sarif)]
    [InlineData(ReportFormat.Json)]
    public void It_is_for_people_only(ReportFormat format)
    {
        Action render = () => ConversionReportFormats.Render(Report(), format);

        render.Should().Throw<ArgumentOutOfRangeException>();
        ConversionReportFormats.All.Should().NotContain(format);
    }

    [Fact]
    public void Names_come_from_the_document_that_has_the_object()
    {
        DeviceDocument source = Device("Old name", 1), converted = Device("New name", 2);
        ConversionLoss[] losses =
        [
            new(ConversionLossKind.Dropped, "[2000]", Index: 0x2000),
            new(ConversionLossKind.Dropped, "[2000sub1]", Index: 0x2000, SubIndex: 1),
            new(ConversionLossKind.Added, "[2000sub2]", Index: 0x2000, SubIndex: 2),
            new(ConversionLossKind.Dropped, "[2000sub9]", Index: 0x2000, SubIndex: 9),
            new(ConversionLossKind.Dropped, "[3000]", Index: 0x3000),
            new(ConversionLossKind.Dropped, "[Tool1]"),
        ];

        ConversionReport.NameLosses(losses, source, converted).Select(l => l.ObjectName)
            .Should().Equal("Old name", "Old name / Sub 1", "New name / Sub 2", "Old name", "", "");
    }

    private static DeviceDocument Device(string name, byte sub)
    {
        var sheet = new ElectronicDataSheet();
        var o = new CanOpenObject { Index = 0x2000, ParameterName = name };
        o.SubObjects[sub] = new CanOpenSubObject { SubIndex = sub, ParameterName = $"Sub {sub}" };
        sheet.ObjectDictionary.Objects[0x2000] = o;
        return DeviceDocument.ForNewDataSheet("device.eds", sheet, DeviceDescriptionFormat.Eds);
    }

    [Fact]
    public void The_PDF_says_the_same()
    {
        ConversionReportFormats.All.Should().Contain(ReportFormat.Pdf);
        ConversionReportFormats.Document(Report(Losses)).ShouldSayWhat(ConversionReportFormats.Render(Report(Losses), ReportFormat.Markdown));
        ConversionReportFormats.Document(Report()).ShouldSayWhat(ConversionReportFormats.Render(Report(), ReportFormat.Markdown));
    }
}

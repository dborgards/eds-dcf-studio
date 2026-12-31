using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Core.Tests.Reports;

public sealed class DictionaryReportTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 22, 11, 30, 0, TimeSpan.FromHours(1));

    private static ElectronicDataSheet Sheet()
    {
        ElectronicDataSheet sheet = new();
        (sheet.DeviceInfo.ProductName, sheet.DeviceInfo.VendorNumber) = ("Valve", 0x2E1);
        CanOpenObject outputs = new() { Index = 0x6200, ObjectType = CanOpenObjectType.Array, ParameterName = "Outputs" };
        outputs.SubObjects[1] = new CanOpenSubObject
        {
            SubIndex = 1,
            ObjectType = CanOpenObjectType.Var,
            ParameterName = "1 to 8, \"left\" | right",
            DataType = CanOpenDataType.Unsigned8,
            AccessType = AccessType.ReadWriteOutput,
            DefaultValue = "0",
            HighLimit = "0x7F",
            PdoMapping = true,
        };
        outputs.SubObjects[0] = new CanOpenSubObject
        {
            SubIndex = 0,
            ObjectType = CanOpenObjectType.Var,
            ParameterName = "Highest",
            DataType = CanOpenDataType.Unsigned8,
            AccessType = AccessType.ReadOnly,
            DefaultValue = "1",
        };
        sheet.ObjectDictionary.Objects[0x6200] = outputs;
        sheet.ObjectDictionary.Objects[0x1017] = new CanOpenObject
        {
            Index = 0x1017,
            ObjectType = CanOpenObjectType.Var,
            ParameterName = "<b>Heartbeat</b>",
            DataType = CanOpenDataType.Unsigned16,
            AccessType = AccessType.ReadWrite,
            DefaultValue = "$NODEID+1",
            LowLimit = "0",
            HighLimit = "1000",
        };
        return sheet;
    }

    private static string Render(ReportFormat format, ElectronicDataSheet? sheet = null)
        => DictionaryReportFormats.Render(new DictionaryReport(DeviceDocument.ForNewDataSheet("valve.eds", sheet ?? Sheet()), true, "EdsDcf Studio", "1.6.0", At), format);

    [Fact]
    public void Markdown_has_a_table_per_area_in_the_order_of_the_indices()
        => Render(ReportFormat.Markdown).Should().Be("""
            # Object dictionary: valve.eds

            - **File:** valve.eds (EDS, with unsaved changes)
            - **Product:** Valve
            - **Identity:** vendor-ID 0x000002E1, product code 0x00000000, revision 0x00000000
            - **Tool:** EdsDcf Studio 1.6.0
            - **Generated:** 2026-12-22T10:30:00Z

            ## Communication profile (0x1000–0x1FFF)

            | Object | Name | Object type | Data type | Access | Default value | Limits | PDO mapping |
            | --- | --- | --- | --- | --- | --- | --- | --- |
            | 0x1017 | &lt;b&gt;Heartbeat&lt;/b&gt; | VAR | UNSIGNED16 | rw | $NODEID+1 | 0 … 1000 | no |

            ## Device profile (0x6000–0x9FFF)

            | Object | Name | Object type | Data type | Access | Default value | Limits | PDO mapping |
            | --- | --- | --- | --- | --- | --- | --- | --- |
            | 0x6200 | Outputs | ARRAY |  |  |  |  |  |
            | 0x6200:00 | Highest | VAR | UNSIGNED8 | ro | 1 |  | no |
            | 0x6200:01 | 1 to 8, "left" \| right | VAR | UNSIGNED8 | rww | 0 | ≤ 0x7F | yes |

            """.ReplaceLineEndings("\n"));

    [Fact]
    public void Html_holds_the_same_and_encodes_the_names()
        => Render(ReportFormat.Html).Should().StartWith("<!DOCTYPE html>").And.EndWith("</html>\n")
            .And.Contain("<h2>Device profile (0x6000–0x9FFF)</h2>")
            .And.Contain("<td>0x1017</td><td>&lt;b&gt;Heartbeat&lt;/b&gt;</td>")
            .And.NotContain("<b>");

    [Fact]
    public void Csv_is_one_table_a_spreadsheet_reads()
        => Render(ReportFormat.Csv).Should().Be(
            "\uFEFFIndex,Sub-index,Name,Object type,Data type,Access,Default value,Configured value,Low limit,High limit,PDO mapping\r\n"
            + "0x1017,,<b>Heartbeat</b>,VAR,UNSIGNED16,rw,$NODEID+1,,0,1000,no\r\n"
            + "0x6200,,Outputs,ARRAY,,,,,,,\r\n"
            + "0x6200,0x00,Highest,VAR,UNSIGNED8,ro,1,,,,no\r\n"
            + "0x6200,0x01,\"1 to 8, \"\"left\"\" | right\",VAR,UNSIGNED8,rww,0,,,0x7F,yes\r\n");

    [Fact]
    public void A_configuration_has_a_column_for_its_values()
    {
        DeviceConfigurationFile node = CanOpenFile.Dcf.ReadFile(Path.Join(AppContext.BaseDirectory, "TestData", "sample-node.dcf"));
        node.ObjectDictionary.Objects[0x1000].ParameterValue = "0x1234";

        string text = DictionaryReportFormats.Render(
            new DictionaryReport(DeviceDocument.ForNewConfiguration("node.dcf", node), false, "Tool", "1", At), ReportFormat.Markdown);

        text.Should().Contain("| Default value | Configured value | Limits |").And.Contain("| 0x1234 |").And.Contain("- **Node-ID:** ");
    }

    [Fact]
    public void An_empty_dictionary_says_so()
        => Render(ReportFormat.Markdown, new ElectronicDataSheet()).Should().EndWith("\nThe object dictionary is empty.\n");

    [Fact]
    public void Csv_is_no_format_of_a_validation_report()
    {
        ReportFormats.All.Should().Equal(ReportFormat.Html, ReportFormat.Markdown, ReportFormat.Pdf, ReportFormat.Sarif, ReportFormat.Json);
        FluentActions.Invoking(() => Render(ReportFormat.Json)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void The_PDF_says_the_same()
    {
        var report = new DictionaryReport(DeviceDocument.ForNewDataSheet("valve.eds", Sheet()), true, "EdsDcf Studio", "1.6.0", At);

        DictionaryReportFormats.Document(report).ShouldSayWhat(DictionaryReportFormats.Render(report, ReportFormat.Markdown));
    }

    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("-5", "-5")]
    [InlineData("-1.5E-3", "-1.5E-3")]
    [InlineData("-A1", "'-A1")]
    public void Csv_has_no_formula_from_a_file(string value, string cell)
    {
        ElectronicDataSheet sheet = Sheet();
        sheet.ObjectDictionary.Objects[0x1017].DefaultValue = value;

        Render(ReportFormat.Csv, sheet).Should().Contain($",rw,{cell},,");
    }
}

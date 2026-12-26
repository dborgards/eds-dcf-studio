using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Core.Tests.Reports;

public sealed class PdoReportTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 22, 9, 30, 0, TimeSpan.FromHours(1));

    private static ElectronicDataSheet Drive() => CanOpenFile.Eds.ReadFile(Path.Join(AppContext.BaseDirectory, "TestData", "pdo-drive.eds"));

    private static string Render(ElectronicDataSheet sheet, ReportFormat format, bool unsaved = false)
        => PdoReportFormats.Render(new PdoReport(DeviceDocument.ForNewDataSheet("drive.eds", sheet), unsaved, "EdsDcf Studio", "1.5.0", At), format);

    [Fact]
    public void Markdown_has_a_table_of_the_PDOs_and_one_of_the_objects()
    {
        string text = Render(Drive(), ReportFormat.Markdown, unsaved: true);

        text.Should().StartWith("""
            # PDO mapping: drive.eds

            - **File:** drive.eds (EDS, with unsaved changes)
            - **Tool:** EdsDcf Studio 1.5.0
            - **Generated:** 2026-12-22T08:30:00Z

            ## PDOs

            | PDO | Parameters | COB-ID | Transmission type | Inhibit time | Event timer | Mapped |
            | --- | --- | --- | --- | --- | --- | --- |
            """.ReplaceLineEndings("\n"));
        string[] lines = text.Split('\n');
        lines.Should().Contain([
            "| RPDO 2 | 0x1401, 0x1601 | $NODEID+0x80000300 (switched off) | 1 (with the next SYNC) | – | – | nothing |",
            "| TPDO 1 | 0x1800, 0x1A00 | $NODEID+0x40000180 | 255 (event-driven) | 10 ms | 500 ms | 64 of 64 bits |",
            "| TPDO 2 | 0x1801, 0x1A01 | $NODEID+0x280 | 4 (with SYNC, cycle 4) | not used | not used | 80 bits, more than a frame carries |",
            "| TPDO 5 | 0x1804 | 0x20012345 (0x12345) | 252 (on request (RTR)) | – | – | not stated |",
            "| TPDO 6 | 0x1A05 | – | – | – | – | multiplexed (MPDO) |",
            "| PDO | Entry | Bits | Bytes | Object | Name | Data type | Access |",
            "| RPDO 1 | 2 | 16–47 | 2–5 | 0x607A:00 | Target position | INTEGER32 | rww |",
            "| RPDO 3 | 2 | 1 | 0 | 0x2001:00 | Lamp 2 | BOOLEAN | rww |",
            "| RPDO 3 | 3 | 2–9 | 0–1 | 0x0005:00 | gap | UNSIGNED8 | – |",
            "| RPDO 3 | 4 | 10–25 | 1–3 | 0x6071:00 | not in the object dictionary | – | – |",
        ]);
        text.Should().NotContain("0x6061:00", "sub-index 0 does not count it");
    }

    [Fact]
    public void Html_holds_the_same_and_encodes_the_names()
    {
        ElectronicDataSheet sheet = Drive();
        sheet.ObjectDictionary.Objects[0x6040].ParameterName = "<b>Control</b>";

        string html = Render(sheet, ReportFormat.Html);

        html.Should().StartWith("<!DOCTYPE html>").And.EndWith("</html>\n")
            .And.Contain("<h2>PDOs</h2>").And.Contain("<h2>Mapped objects</h2>")
            .And.Contain("<td>0x6040:00</td><td>&lt;b&gt;Control&lt;/b&gt;</td>")
            .And.NotContain("<b>");
    }

    [Theory]
    [InlineData(ReportFormat.Html)]
    [InlineData(ReportFormat.Markdown)]
    public void A_file_without_PDOs_says_so(ReportFormat format)
        => Render(new ElectronicDataSheet(), format).Should().Contain("The file describes no PDO.").And.NotContain("Mapped objects");

    [Fact]
    public void A_sub_object_is_named_with_its_object_and_a_configuration_with_its_node()
    {
        CanOpenObject holder = new() { Index = 0x6200, ObjectType = CanOpenObjectType.Array, ParameterName = "Outputs" };
        holder.SubObjects[1] = new CanOpenSubObject { SubIndex = 1, ParameterName = "1 to 8", DataType = CanOpenDataType.Unsigned8, AccessType = AccessType.ReadWrite };
        CanOpenObject mapping = new() { Index = 0x1600, ObjectType = CanOpenObjectType.Record, ParameterName = "Mapping" };
        mapping.SubObjects[0] = new CanOpenSubObject { SubIndex = 0, DefaultValue = "0", ParameterValue = "1" };
        mapping.SubObjects[1] = new CanOpenSubObject { SubIndex = 1, ParameterValue = "0x62000108" };
        DeviceConfigurationFile configuration = new();
        configuration.DeviceCommissioning.NodeId = 5;
        (configuration.ObjectDictionary.Objects[0x6200], configuration.ObjectDictionary.Objects[0x1600]) = (holder, mapping);

        string text = PdoReportFormats.Render(new PdoReport(DeviceDocument.ForNewConfiguration("node.dcf", configuration), false, "Tool", "1", At), ReportFormat.Markdown);

        text.Should().Contain("- **Node-ID:** 5\n").And.Contain("| RPDO 1 | 1 | 0–7 | 0 | 0x6200:01 | Outputs / 1 to 8 | UNSIGNED8 | rw |");
    }

    [Fact]
    public void A_number_of_entries_that_is_not_defined_is_not_a_missing_one()
    {
        ElectronicDataSheet sheet = Drive();
        sheet.ObjectDictionary.Objects[0x1600].SubObjects[0].DefaultValue = "65";

        Render(sheet, ReportFormat.Markdown).Should().Contain("| – | invalid number of entries |");
    }

    [Fact]
    public void There_are_no_formats_for_machines()
        => FluentActions.Invoking(() => Render(Drive(), ReportFormat.Json)).Should().Throw<ArgumentOutOfRangeException>();

    [Fact]
    public void The_PDF_says_the_same()
    {
        var report = new PdoReport(DeviceDocument.ForNewDataSheet("drive.eds", Drive()), true, "EdsDcf Studio", "1.5.0", At);

        PdoReportFormats.Document(report).ShouldSayWhat(PdoReportFormats.Render(report, ReportFormat.Markdown));
    }
}

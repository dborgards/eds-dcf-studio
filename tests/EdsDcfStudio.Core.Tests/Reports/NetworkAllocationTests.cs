using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Core.Tests.Reports;

public sealed class NetworkAllocationTests
{
    private static FolderFileResult Node(string name, byte id, string direction = "TX", bool extended = false,
        ulong network = 1, Assessment state = Assessment.Active, DeviceDescriptionFormat format = DeviceDescriptionFormat.Dcf)
    {
        var file = new FolderFile("/private/location/" + name, name);
        return new FolderFileResult(file, format, null, null, null)
        {
            Node = new NetworkDevice(file, format, id, "Example", network, []),
            Assignments = [new Assignment(0x1800, 1, "TPDO", direction, "0x185", 0x185, extended, state)],
        };
    }

    [Fact]
    public void Only_active_producers_on_one_network_and_frame_format_collide()
    {
        var report = new NetworkAllocation([
            Node("a.dcf", 1), Node("a.xdc", 1, format: DeviceDescriptionFormat.Xdc),
            Node("b.dcf", 2), Node("c.dcf", 3, "RX"), Node("d.dcf", 4, extended: true),
            Node("e.dcf", 5, network: ulong.MaxValue), Node("=f.dcf", 6, state: Assessment.Disabled),
        ], incomplete: true);
        report.Rows.Should().HaveCount(6);
        report.Rows.Where(r => r.Entry.Status == Assessment.Conflict).Select(r => r.NodeId).Should().Equal(1, 2);
        report.Render(ReportFormat.Json).Should().Contain("18446744073709551615").And.NotContain("private/location");
        report.Render(ReportFormat.Csv).Should().Contain("'=f.dcf").And.Contain("0x1800:01");
        report.Document().Sections.Single().Rows.Should().HaveCount(6);
        report.Document().Facts.Single().Value.Should().Contain("Incomplete");
    }
}

using System.Text.Json;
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

    private static FolderFileResult Assigning(string name, byte id, string node, params uint[] identifiers)
    {
        FolderFileResult result = Node(name, id, format: name.EndsWith(".xdc", StringComparison.Ordinal) ? DeviceDescriptionFormat.Xdc : DeviceDescriptionFormat.Dcf);
        return result with
        {
            Node = result.Node! with { NodeName = node },
            Assignments = [.. identifiers.Select((i, n) => new Assignment((ushort)(0x1800 + n), 1, "TPDO", "TX", $"{name} {i}", i, false, Assessment.Active))],
        };
    }

    private static string[] Lines(NetworkAllocation report)
        => [.. report.Rows.Select(r => $"{r.File.RelativePath} {r.Entry.Identifier:X} {r.Entry.Status}")];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Two_formats_of_a_device_that_contradict_each_other_are_both_listed(bool isReversed)
    {
        FolderFileResult[] files = [Assigning("same.dcf", 5, "Drive", 0x181, 0x281), Assigning("same.xdc", 5, "Drive", 0x181, 0x282), Assigning("other.dcf", 6, "Pump", 0x286)];

        var report = new NetworkAllocation(isReversed ? files.Reverse() : files, incomplete: false);

        // What both say is there once; whose format that is depends on the order of the files.
        Lines(report).Should().Equal(isReversed ? "same.xdc 181 Active" : "same.dcf 181 Active", "same.dcf 281 Unresolved", "same.xdc 282 Unresolved", "other.dcf 286 Active");
        (report.Incomplete, report.IsPartialScan).Should().Be((true, false));
        report.ContradictoryFiles.Select(f => f.RelativePath).Should().Equal("same.dcf", "same.xdc");
        report.Document().Facts.Select(f => f.Value).Should().Equal("Configured devices in the scanned folder", "same.dcf, same.xdc");
        using JsonDocument json = JsonDocument.Parse(report.Render(ReportFormat.Json));
        json.RootElement.GetProperty("incomplete").GetBoolean().Should().BeTrue();
        json.RootElement.GetProperty("contradictoryFiles").EnumerateArray().Select(f => f.GetString()).Should().Equal("same.dcf", "same.xdc");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_collision_within_one_version_shows_at_what_both_say(bool isReversed)
    {
        FolderFileResult[] files = [Assigning("same.dcf", 5, "Drive", 0x185, 0x285), Assigning("same.xdc", 5, "Drive", 0x185, 0x185)];

        Lines(new NetworkAllocation(isReversed ? files.Reverse() : files, incomplete: false))
            .Should().BeEquivalentTo(isReversed ? "same.xdc 185 Conflict" : "same.dcf 185 Conflict", "same.xdc 185 Conflict", "same.dcf 285 Unresolved");
    }

    [Fact]
    public void An_assignment_that_only_one_version_switches_off_is_disputed_there_and_stays_off_here()
    {
        FolderFileResult off = Assigning("same.xdc", 5, "Drive", 0x181);
        off = off with { Assignments = [off.Assignments[0] with { Status = Assessment.Disabled }] };

        Lines(new NetworkAllocation([Assigning("same.dcf", 5, "Drive", 0x181), off, Assigning("twin.dcf", 6, "Pump", 0x186, 0x186)], incomplete: false))
            .Should().Equal("same.dcf 181 Unresolved", "same.xdc 181 Disabled", "twin.dcf 186 Conflict", "twin.dcf 186 Conflict");
    }

    [Fact]
    public void Either_version_can_collide_with_another_device_but_not_with_the_other_version()
    {
        // The two PDOs are swapped in the XDC.
        var report = new NetworkAllocation(
            [Assigning("same.dcf", 5, "Drive", 0x181, 0x281, 0x381), Assigning("same.xdc", 5, "Drive", 0x281, 0x181, 0x382), Assigning("other.dcf", 6, "Pump", 0x382)], incomplete: false);

        Lines(report).Should().Equal(
            "same.dcf 181 Unresolved", "same.xdc 181 Unresolved", "same.dcf 281 Unresolved", "same.xdc 281 Unresolved",
            "same.dcf 381 Unresolved", "same.xdc 382 Conflict", "other.dcf 382 Conflict");
    }

    [Fact]
    public void A_conversion_that_says_the_same_in_another_notation_is_one_device()
    {
        var report = new NetworkAllocation([Assigning("same.dcf", 5, "Drive", 0x181), Assigning("same.xdc", 5, "Drive", 0x181)], incomplete: false);

        Lines(report).Should().Equal("same.dcf 181 Active");
        report.Incomplete.Should().BeFalse();
        report.ContradictoryFiles.Should().BeEmpty();
    }
}

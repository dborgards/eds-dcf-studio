using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Tests.Mapping;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>A DCF without a node-ID is not the configuration of node 1, although the reader takes 1 for it.</summary>
public sealed class StatedNodeIdTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("eds-node-id-").FullName;
    private readonly DeviceDocumentService _service = new(TimeProvider.System);

    private string Path => System.IO.Path.Join(_directory, "node.dcf");

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    // The sample node with another line for its node-ID; "-" for none.
    private async Task<DeviceDocument> OpenAsync(string nodeIdLine, string newLine = "\n")
    {
        string text = await File.ReadAllTextAsync(TestFiles.PathOf("sample-node.dcf"), TestContext.Current.CancellationToken);
        string[] lines = [.. SourceMap.SplitLines(text).Select(l => l.StartsWith("NodeID=", StringComparison.Ordinal) ? nodeIdLine : l).Where(l => l != "-")];
        await File.WriteAllTextAsync(Path, string.Join(newLine, lines) + newLine, TestContext.Current.CancellationToken);
        return await _service.OpenAsync(Path, TestContext.Current.CancellationToken);
    }

    private async Task<string[]> SavedAsync(DeviceDocument document)
    {
        await _service.SaveAsync(document, Path, TestContext.Current.CancellationToken);
        return [.. (await File.ReadAllLinesAsync(Path, TestContext.Current.CancellationToken)).Where(l => l.StartsWith("NodeID", StringComparison.Ordinal))];
    }

    [Theory]
    [InlineData("-", null)]
    [InlineData("NodeID=", null)]
    [InlineData("NodeID=none", null)]
    [InlineData("NodeID=0", null)]
    [InlineData("NodeID=200", null)]
    [InlineData("NodeID=1", (byte)1)]
    [InlineData("NodeID=0x05", (byte)5)]
    public async Task Only_a_node_ID_the_file_states_is_the_node(string line, byte? expected)
    {
        DeviceDocument document = await OpenAsync(line);
        DeviceDocument sheet = await _service.OpenAsync(TestFiles.PathOf("sample-device.eds"), TestContext.Current.CancellationToken);

        document.NodeId.Should().Be(expected);
        sheet.NodeId.Should().BeNull();
        DcfMigration.HasNodeId(document).Should().Be(expected is not null);
        DbcFile.NodeIdOf(document).Should().Be(expected);
        NetworkDevice.Of(new FolderFile(Path, "node.dcf"), document)?.NodeId.Should().Be(expected);
        ParameterValues.Of(document).NodeId.Should().Be(expected);
        if (expected is null)
        {
            FluentActions.Invoking(() => DcfMigration.Analyze(document, null, sheet, [])).Should().Throw<ArgumentException>();
        }
    }

    [Fact]
    public async Task Reports_leave_a_missing_node_ID_out()
    {
        DeviceDocument without = await OpenAsync("-");
        new DictionaryReport(without, false, "Tool", "1", DateTimeOffset.UnixEpoch).Facts.Should().NotContain(f => f.Name == "Node-ID");
        new PdoReport(without, false, "Tool", "1", DateTimeOffset.UnixEpoch).Facts.Should().NotContain(f => f.Name == "Node-ID");
        new SrdoReport(without, false, "Tool", "1", DateTimeOffset.UnixEpoch).Facts.Should().NotContain(f => f.Name == "Node-ID");

        DeviceDocument with = await OpenAsync("NodeID=1");
        new DictionaryReport(with, false, "Tool", "1", DateTimeOffset.UnixEpoch).Facts.Should().Contain(("Node-ID", "1"));
        new PdoReport(with, false, "Tool", "1", DateTimeOffset.UnixEpoch).Facts.Should().Contain(("Node-ID", "1"));
        new SrdoReport(with, false, "Tool", "1", DateTimeOffset.UnixEpoch).Facts.Should().Contain(("Node-ID", "1"));
    }

    [Theory]
    [InlineData("-")]
    [InlineData("NodeID=")]
    [InlineData("NodeID=none")]
    public async Task A_change_elsewhere_does_not_write_a_node_ID(string line)
    {
        DeviceDocument document = await OpenAsync(line);
        document.Commissioning!.NodeName = "Pump 9";

        (await SavedAsync(document)).Should().Equal(line == "-" ? [] : [line]);
    }

    [Theory]
    [InlineData("-", 1)]
    [InlineData("NodeID=", 1)]
    [InlineData("NodeID=none", 1)]
    [InlineData("-", 7)]
    [InlineData("NodeID=5", 1)]
    public async Task A_node_ID_that_is_entered_is_written(string line, byte nodeId)
    {
        DeviceDocument document = await OpenAsync(line);
        StatedNodeId.Set(document.Commissioning!, nodeId);
        document.NodeId.Should().Be(nodeId);

        (await SavedAsync(document)).Should().Equal($"NodeID={nodeId}");
        (await _service.OpenAsync(Path, TestContext.Current.CancellationToken)).NodeId.Should().Be(nodeId);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task One_that_was_saved_and_is_taken_back_is_gone_from_the_file(string newLine)
    {
        DeviceDocument document = await OpenAsync("-", newLine);
        StatedNodeId.Set(document.Commissioning!, 7);
        DeviceDocument saved = await _service.SaveAsync(document, Path, TestContext.Current.CancellationToken);

        StatedNodeId.Set(saved.Commissioning!, 1, isAssumed: true);

        DeviceDocument undone = await _service.SaveAsync(saved, Path, TestContext.Current.CancellationToken);
        (await SavedAsync(undone)).Should().Equal(["NodeID="], "also when it is saved once more");
        (await _service.OpenAsync(Path, TestContext.Current.CancellationToken)).NodeId.Should().BeNull();
    }

    [Theory]
    [InlineData("-", true)]
    [InlineData("NodeID=1", false)]
    public async Task An_XDC_cannot_leave_it_out_and_the_report_says_that_it_was_added(string line, bool isAdded)
    {
        ConversionResult result = _service.Convert(await OpenAsync(line));

        result.Losses.Any(l => l is { Kind: ConversionLossKind.Added, Item: "NodeID", After: "1" }).Should().Be(isAdded);
    }

    [Fact]
    public async Task Copied_objects_do_not_bring_a_node_ID()
    {
        DeviceDocument document = await OpenAsync("-");

        ObjectGroup.Of([document.ObjectDictionary.Objects[0x1000]], "group.dcf", document.Configuration).NodeId.Should().BeNull();
    }

    [Fact]
    public async Task A_formula_has_no_number_without_a_node_ID()
    {
        DeviceDocument document = await OpenAsync("-");
        DeviceDocument safety = SafetyDevice.Dcf();
        StatedNodeId.Set(safety.Commissioning!, 1, StatedNodeId.IsAssumed(document.Commissioning!));
        safety.Sub(0x1301, 5).ParameterValue = "0xFF+2*$NODEID";

        safety.Srdo(1).PlainCobId!.Number.Should().BeNull();
        safety.Srdo(1).SignatureState.Should().NotBe(SrdoSignatureState.Matches);

        StatedNodeId.Set(safety.Commissioning!, 1);
        safety.Srdo(1).PlainCobId!.Number.Should().Be(0x101);
    }
}

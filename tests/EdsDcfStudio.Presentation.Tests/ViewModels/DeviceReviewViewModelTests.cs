using System.Text.Json;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class DeviceReviewViewModelTests
{
    [Fact]
    public async Task Assignments_can_be_filtered_reset_and_located()
    {
        var harness = new Harness();
        harness.Main.InspectDevice().Should().BeNull();
        await harness.Main.OpenFileAsync(Harness.TestFile("pdo-drive.eds"));
        var view = harness.Main.InspectDevice()!;
        view.Bands.Count(b => !b.Extended).Should().Be(16);
        view.Assignments.Should().NotBeEmpty();
        view.SelectBand(view.Bands[0]);
        view.FormatIndex.Should().Be(1);
        view.SelectedBand.Should().Contain("0x000");
        view.SelectBand(null);
        view.Filter = "unmatched-xyz";
        view.Empty.Should().BeTrue();
        view.Filter = "tpdo";
        view.Empty.Should().BeFalse();
        view.Locate(view.Pdos.First());
        harness.Document.SelectedEntry!.Index.Should().Be(view.Pdos.First().Index);
        view.Locate(view.Identity[0]);
        harness.Document.SelectedEntry!.Index.Should().Be(0x1018);
    }

    [Theory]
    [InlineData("sample-device.eds")]
    [InlineData("sample-node.dcf")]
    [InlineData("convert-device.xdd")]
    [InlineData("roundtrip/crlf.xdc")]
    [InlineData("safety-encoder.eds")]
    public async Task Archive_describes_the_open_file_and_preserves_a_file_digest(string name)
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var harness = new Harness(reportTo: path);
            await harness.Main.OpenFileAsync(Harness.TestFile(name));
            var view = harness.Main.InspectDevice()!;
            await harness.Main.ExportReviewAsync(view, ReviewExport.Archive);
            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
            json.RootElement.GetProperty("sha256").GetString().Should().HaveLength(64);
            json.RootElement.GetProperty("fileName").GetString().Should().Be(Path.GetFileName(name));
            json.RootElement.GetProperty("validation").GetProperty("findings").ValueKind.Should().Be(JsonValueKind.Array);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

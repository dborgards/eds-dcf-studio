using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>A changed <c>[DeviceInfo]</c> changes its own lines and nothing else.</summary>
public sealed class SaveDeviceInfoTests : IDisposable
{
    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset Now = new(2027, 3, 4, 15, 6, 0, TimeSpan.Zero);
    private readonly DeviceDocumentService _service = new(new FixedTime(Now));

    public SaveDeviceInfoTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Theory]
    [InlineData("sample-device.eds")]
    [InlineData("sample-node.dcf")]
    public async Task Changed_entries_change_their_lines_and_the_modification_date_and_time(string name)
    {
        string path = Path.Join(_directory, name);
        File.Copy(TestFiles.PathOf(name), path);
        string[] before = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        opened.DeviceInfo.VendorNumber = 0x1AB;
        opened.DeviceInfo.ProductName = "Another product";
        opened.DeviceInfo.SupportedBaudRates.BaudRate800 = true;
        opened.DeviceInfo.LssSupported = true;
        opened.DeviceInfo.NrOfRxPdo = 4;

        await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        string[] after = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);
        after.Should().HaveSameCount(before);
        before.Zip(after).Where(p => p.First != p.Second).Select(p => p.Second).Should().BeEquivalentTo(
            [
                // A changed number is written in hexadecimal without padding; RevisionNumber=0x00010002, which did not change, stays.
                "VendorNumber=0x1AB", "ProductName=Another product", "BaudRate_800=1", "LSS_Supported=1", "NrOfRXPDO=4",
                "ModificationTime=03:06PM", "ModificationDate=03-04-2027",
            ]);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}

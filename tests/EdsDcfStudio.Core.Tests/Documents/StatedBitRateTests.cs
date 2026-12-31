using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Tests.Migration;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>A DCF without a bit rate states none, although the reader takes 250 kbit/s for it.</summary>
public sealed class StatedBitRateTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("eds-bit-rate-").FullName;
    private readonly DeviceDocumentService _service = new(TimeProvider.System);

    private string Path => System.IO.Path.Join(_directory, "node.dcf");

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    // The sample node with another line for its bit rate; "-" for none.
    private async Task<DeviceDocument> OpenAsync(string rateLine)
    {
        string[] lines = await File.ReadAllLinesAsync(TestFiles.PathOf("sample-node.dcf"), TestContext.Current.CancellationToken);
        await File.WriteAllLinesAsync(
            Path,
            lines.Select(l => l.StartsWith("Baudrate=", StringComparison.Ordinal) ? rateLine : l).Where(l => l != "-"),
            TestContext.Current.CancellationToken);
        return await _service.OpenAsync(Path, TestContext.Current.CancellationToken);
    }

    private async Task<string[]> SavedAsync(DeviceDocument document)
    {
        await _service.SaveAsync(document, Path, TestContext.Current.CancellationToken);
        return [.. (await File.ReadAllLinesAsync(Path, TestContext.Current.CancellationToken)).Where(l => l.StartsWith("Baudrate", StringComparison.Ordinal))];
    }

    [Theory]
    [InlineData("-", null)]
    [InlineData("Baudrate=", null)]
    [InlineData("Baudrate=fast", null)]
    [InlineData("Baudrate=250", (ushort)250)]
    [InlineData("Baudrate=0x1F4", (ushort)500)]
    public async Task Only_a_bit_rate_the_file_states_is_the_bit_rate(string line, ushort? expected)
        => StatedBitRate.Of((await OpenAsync(line)).Commissioning!).Should().Be(expected);

    [Theory]
    [InlineData("-")]
    [InlineData("Baudrate=")]
    [InlineData("Baudrate=fast")]
    public async Task Saving_another_change_leaves_its_line_alone(string line)
    {
        DeviceDocument document = await OpenAsync(line);
        document.Commissioning!.NodeName = "Pump 9";

        (await SavedAsync(document)).Should().Equal(line == "-" ? [] : [line]);
    }

    [Theory]
    [InlineData("-")]
    [InlineData("Baudrate=fast")]
    public async Task One_that_is_chosen_is_written_and_gone_when_it_is_taken_back(string line)
    {
        DeviceDocument document = await OpenAsync(line);
        StatedBitRate.Set(document.Commissioning!, 250);
        (await SavedAsync(document)).Should().Equal("Baudrate=250");

        DeviceDocument saved = await _service.OpenAsync(Path, TestContext.Current.CancellationToken);
        StatedBitRate.Set(saved.Commissioning!, 250, isAssumed: true);
        (await SavedAsync(saved)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("-", 1)]
    [InlineData("Baudrate=250", 0)]
    public async Task The_conversion_to_XDC_says_once_that_it_was_added(string line, int times)
    {
        ConversionResult result = _service.Convert(await OpenAsync(line));

        result.Losses.Count(l => l is { Kind: ConversionLossKind.Added, Item: "Baudrate", After: "250" }).Should().Be(times);
    }

    [Fact]
    public async Task Copied_objects_do_not_bring_a_bit_rate()
    {
        DeviceDocument document = await OpenAsync("-");

        DeviceDocument group = ObjectGroup.Of([document.ObjectDictionary.Objects[0x1000]], "group.dcf", document.Configuration);

        StatedBitRate.Of(group.Commissioning!).Should().BeNull();
    }

    [Fact]
    public void A_migrated_DCF_states_none_either_and_there_is_nothing_to_say_about_it()
    {
        MigrationDevice device = new MigrationDevice().Var(0x2000, 0x0006, "5"), next = new MigrationDevice().Var(0x2000, 0x0006, "5");
        next.Sheet.DeviceInfo.SupportedBaudRates.BaudRate500 = true;
        DeviceDocument dcf = device.Dcf();
        StatedBitRate.Set(dcf.Commissioning!, 250, isAssumed: true);

        DcfMigration migration = DcfMigration.Analyze(dcf, device.Eds(), next.Eds(), []);

        migration.Notes.Should().NotContain(n => n.Kind == MigrationNoteKind.BitRateNotSupported);
        StatedBitRate.Of(migration.Create(_service, new Dictionary<ParameterAddress, MigrationDecision>()).Commissioning!).Should().BeNull();
    }
}

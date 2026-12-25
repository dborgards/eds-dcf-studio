using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Core.Objects;
using static EdsDcfStudio.Core.Tests.Migration.MigrationDevice;

namespace EdsDcfStudio.Core.Tests.Migration;

/// <summary>An XDC goes to another XDD without a detour through DCF and EDS.</summary>
public sealed class XdcMigrationTests : IDisposable
{
    private static readonly Dictionary<ParameterAddress, MigrationDecision> NothingDecided = [];
    private static readonly string Xdd = File.ReadAllText(Path.Join(AppContext.BaseDirectory, "TestData", "convert-device.xdd"));

    private readonly DeviceDocumentService _service = new();
    private readonly string _directory = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private async Task<DeviceDocument> OpenAsync(string name, string text)
    {
        string path = Path.Join(_directory, name);
        await File.WriteAllTextAsync(path, text, Token);
        return await _service.OpenAsync(path, Token);
    }

    private async Task<DeviceDocument> ConfiguredAsync(DeviceDocument xdd, string name = "device.xdc")
    {
        DeviceDocument xdc = _service.CreateConfiguration(xdd, new DcfOptions(5, 500, "Valve"));
        xdc.Format.Should().Be(DeviceDescriptionFormat.Xdc);
        xdc.FileName.Should().Be("device.xdc");
        xdc.FileInfo.LastEds.Should().BeNullOrEmpty("an XDC has no entry for it");
        Set(xdc, "0x1017", "1000");
        Set(xdc, "0x2000", "77");
        xdc.ObjectDictionary.Objects[0x2000].Denotation = "Setpoint of line 4";
        string path = Path.Join(_directory, name);
        await _service.SaveAsync(xdc, path, Token);
        return await _service.OpenAsync(path, Token);
    }

    [Fact]
    public async Task The_new_XDC_has_the_content_of_the_new_XDD_and_the_values_of_the_old_XDC()
    {
        DeviceDocument old = await OpenAsync("device.xdd", Xdd);
        DeviceDocument next = await OpenAsync("device-2.xdd", Xdd.Replace("Setpoint of", "Target of", StringComparison.Ordinal).Replace("The setpoint", "The target", StringComparison.Ordinal));
        DeviceDocument xdc = await ConfiguredAsync(old);

        DcfMigration migration = DcfMigration.Analyze(xdc, old, next, []);
        migration.NodeId.Should().Be(5);
        migration.Notes.Should().BeEmpty();
        migration.Items.Should().NotContain(i => i.NeedsDecision);
        DeviceDocument made = migration.Create(_service, NothingDecided);

        (made.Format, made.FileName, made.IsNew).Should().Be((DeviceDescriptionFormat.Xdc, "device-migrated.xdc", true));
        string path = Path.Join(_directory, made.FileName);
        await _service.SaveAsync(made, path, Token);
        DeviceDocument read = await _service.OpenAsync(path, Token);
        (Get(read, "0x1017"), Get(read, "0x2000")).Should().Be(("1000", "77"));
        read.ObjectDictionary.Objects[0x2000].Denotation.Should().Be("Setpoint of line 4");
        DeviceCommissioning node = read.Commissioning!;
        (node.NodeId, node.Baudrate, node.NodeName).Should().Be(((byte)5, (ushort)500, "Valve"));
        (await File.ReadAllTextAsync(path, Token)).Should().Contain("The target of the valve", "the parameters of the XDD come along");
    }

    [Fact]
    public async Task The_old_version_is_the_XDD_with_the_name_of_the_XDC()
    {
        DeviceDocument old = await OpenAsync("device.xdd", Xdd);
        DeviceDocument xdc = await ConfiguredAsync(old);
        DcfMigration.FindOldSheet(xdc).Should().Be(old.FilePath);

        DcfMigration.FindOldSheet(await ConfiguredAsync(old, "other.xdc")).Should().BeNull();
        DcfMigration.FindOldSheet(_service.CreateConfiguration(old, new DcfOptions(5, 500))).Should().BeNull("it was never saved");
    }

    [Fact]
    public async Task Without_its_folder_there_is_no_old_version()
    {
        string folder = Directory.CreateDirectory(Path.Join(_directory, "gone")).FullName;
        DeviceDocument old = await OpenAsync("device.xdd", Xdd);
        DeviceDocument xdc = await ConfiguredAsync(old, Path.Join("gone", "device.xdc"));
        Directory.Delete(folder, recursive: true);

        DcfMigration.FindOldSheet(xdc).Should().BeNull();
    }

    [Fact]
    public async Task Values_beside_the_objects_are_named()
    {
        DeviceDocument old = await OpenAsync("device.xdd", Xdd);
        DeviceDocument xdc = await ConfiguredAsync(old);
        xdc.Configuration!.ApplicationProcess!.ParameterList[0].ActualValue = new ApParameterValue { Value = "3" };

        DcfMigration.Analyze(xdc, old, old, []).Notes.Should().Equal(new MigrationNote(MigrationNoteKind.ParameterValuesDropped));
    }

    [Fact]
    public async Task DCF_and_XDD_do_not_go_together()
    {
        DeviceDocument xdd = await OpenAsync("device.xdd", Xdd);
        DeviceDocument xdc = await ConfiguredAsync(xdd);
        MigrationDevice device = new MigrationDevice().Var(0x2000, U16, "1");

        DcfMigration.IsVersionFor(xdc, xdd).Should().BeTrue();
        DcfMigration.IsVersionFor(xdc, device.Eds()).Should().BeFalse();
        DcfMigration.IsVersionFor(device.Dcf(), device.Eds()).Should().BeTrue();
        foreach (Action analyze in new Action[]
        {
            () => DcfMigration.Analyze(xdc, null, device.Eds(), []),
            () => DcfMigration.Analyze(xdc, device.Eds(), xdd, []),
            () => DcfMigration.Analyze(device.Dcf(), null, xdd, []),
        })
        {
            analyze.Should().Throw<ArgumentException>();
        }
    }

    [Theory]
    [InlineData("machine.dcf", "machine-migrated.dcf")]
    [InlineData("/a/b/Machine.4711.XDC", "Machine.4711-migrated.xdc")]
    public void The_new_file_is_named_after_the_old_one(string name, string expected)
        => DcfMigration.MigratedName(name).Should().Be(expected);
}

using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Examples;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests;

public sealed class DriveExampleTests
{
    [Fact]
    public async Task Drive_example_declares_profile_velocity_with_command_and_feedback()
    {
        var file = ExampleProject.Create("Drive").Single();
        try
        {
            var drive = await new DeviceDocumentService().OpenAsync(file, TestContext.Current.CancellationToken);
            DeviceProfiles.GetDeviceProfile(drive).Should().Be(402);
            var pdos = PdoReader.Read(drive);
            pdos.Should().HaveCount(2).And.OnlyContain(p => p.UsedBits == 48 && p.MappedCount == 2);
            pdos.SelectMany(p => p.Entries).Select(e => e.Raw).Should().Equal(
                "0x60400010", "0x60FF0020", "0x60410010", "0x606C0020");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, true);
        }
    }
}

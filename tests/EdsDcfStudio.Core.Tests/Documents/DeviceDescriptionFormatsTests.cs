using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Tests.Documents;

public sealed class DeviceDescriptionFormatsTests
{
    [Theory]
    [InlineData("device.eds", DeviceDescriptionFormat.Eds)]
    [InlineData("DEVICE.EDS", DeviceDescriptionFormat.Eds)]
    [InlineData("/some/dir/node.dcf", DeviceDescriptionFormat.Dcf)]
    [InlineData("device.xdd", DeviceDescriptionFormat.Xdd)]
    [InlineData("node.Xdc", DeviceDescriptionFormat.Xdc)]
    public void A_supported_extension_determines_the_format(string path, DeviceDescriptionFormat expected)
    {
        DeviceDescriptionFormats.TryFromPath(path, out DeviceDescriptionFormat format).Should().BeTrue();
        format.Should().Be(expected);
    }

    [Theory]
    [InlineData("device.txt")]
    [InlineData("device")]
    [InlineData("device.eds.bak")]
    public void Any_other_extension_is_rejected(string path)
        => DeviceDescriptionFormats.TryFromPath(path, out _).Should().BeFalse();

    [Theory]
    [InlineData(DeviceDescriptionFormat.Eds, false)]
    [InlineData(DeviceDescriptionFormat.Xdd, false)]
    [InlineData(DeviceDescriptionFormat.Dcf, true)]
    [InlineData(DeviceDescriptionFormat.Xdc, true)]
    public void Only_dcf_and_xdc_describe_a_configured_node(DeviceDescriptionFormat format, bool expected)
        => format.IsConfiguration().Should().Be(expected);
}

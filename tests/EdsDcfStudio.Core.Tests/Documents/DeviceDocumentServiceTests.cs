using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Tests.Documents;

public sealed class DeviceDocumentServiceTests
{
    private readonly DeviceDocumentService _service = new();

    [Fact]
    public async Task An_eds_file_opens_as_a_data_sheet()
    {
        DeviceDocument document = await _service.OpenAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken);

        document.Format.Should().Be(DeviceDescriptionFormat.Eds);
        document.FileName.Should().Be("sample-device.eds");
        document.DataSheet.Should().NotBeNull();
        document.Configuration.Should().BeNull();
        document.Commissioning.Should().BeNull();
        document.DeviceInfo.ProductName.Should().Be("Sample Valve Controller");
        document.ObjectDictionary.Objects.Should().HaveCount(7);
        document.ObjectDictionary.Objects[0x1018].SubObjects.Should().HaveCount(3);
    }

    [Fact]
    public async Task A_dcf_file_opens_as_a_configuration_with_commissioning_data()
    {
        DeviceDocument document = await _service.OpenAsync(TestFiles.SampleDcf, TestContext.Current.CancellationToken);

        document.Format.Should().Be(DeviceDescriptionFormat.Dcf);
        document.Configuration.Should().NotBeNull();
        document.DataSheet.Should().BeNull();
        document.Commissioning!.NodeId.Should().Be(5);
        document.Commissioning.Baudrate.Should().Be(250);
        document.ObjectDictionary.Objects[0x1017].ParameterValue.Should().Be("500");
    }

    [Fact]
    public async Task An_unsupported_extension_is_reported_as_such()
    {
        Func<Task> open = () => _service.OpenAsync("readme.txt", TestContext.Current.CancellationToken);

        (await open.Should().ThrowAsync<DeviceDocumentException>())
            .Which.Error.Should().Be(DeviceDocumentError.UnsupportedFormat);
    }

    [Fact]
    public async Task A_missing_file_is_reported_as_unreadable()
    {
        Func<Task> open = () => _service.OpenAsync(TestFiles.PathOf("does-not-exist.eds"), TestContext.Current.CancellationToken);

        (await open.Should().ThrowAsync<DeviceDocumentException>())
            .Which.Error.Should().Be(DeviceDocumentError.Unreadable);
    }

    [Fact]
    public async Task Content_that_is_not_a_device_description_is_reported_as_malformed()
    {
        Func<Task> open = () => _service.OpenAsync(TestFiles.MalformedXdd, TestContext.Current.CancellationToken);

        (await open.Should().ThrowAsync<DeviceDocumentException>())
            .Which.Error.Should().Be(DeviceDocumentError.Malformed);
    }

    [Fact]
    public async Task The_sample_device_passes_validation_without_errors()
    {
        DeviceDocument document = await _service.OpenAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken);

        _service.Validate(document)
            .Where(i => i.Severity == EdsDcfNet.Validation.ValidationSeverity.Error)
            .Should().BeEmpty();
    }

    [Fact]
    public async Task A_missing_mandatory_object_is_an_error()
    {
        DeviceDocument document = await _service.OpenAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken);
        document.ObjectDictionary.Objects.Remove(0x1001);
        document.ObjectDictionary.MandatoryObjects.Remove(0x1001);

        _service.Validate(document).Should().ContainSingle(i => i.Severity == EdsDcfNet.Validation.ValidationSeverity.Error)
            .Which.Path.Should().Be("ObjectDictionary.Objects[0x1001]");
    }

    [Fact]
    public async Task An_object_without_a_name_is_an_error()
    {
        DeviceDocument document = await _service.OpenAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken);
        document.ObjectDictionary.Objects[0x1018].SubObjects[1].ParameterName = string.Empty;

        _service.Validate(document).Should().ContainSingle(i => i.Severity == EdsDcfNet.Validation.ValidationSeverity.Error)
            .Which.Path.Should().Be("ObjectDictionary.Objects[0x1018].SubObjects[0x01].ParameterName");
    }

    [Fact]
    public async Task The_sample_configuration_passes_validation_without_errors()
    {
        DeviceDocument document = await _service.OpenAsync(TestFiles.SampleDcf, TestContext.Current.CancellationToken);

        _service.Validate(document)
            .Where(i => i.Severity == EdsDcfNet.Validation.ValidationSeverity.Error)
            .Should().BeEmpty();
    }
}

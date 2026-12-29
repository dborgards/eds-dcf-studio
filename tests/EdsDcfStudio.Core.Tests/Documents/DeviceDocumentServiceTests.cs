using EdsDcfNet;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Templates;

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

    [Theory]
    [InlineData("sample-device.eds")]
    [InlineData("sample-node.dcf")]
    public async Task An_opened_ini_file_keeps_its_text_exactly_as_it_is_on_disk(string fileName)
    {
        DeviceDocument document = await _service.OpenAsync(TestFiles.PathOf(fileName), TestContext.Current.CancellationToken);

        document.SourceText.Should().Be(await File.ReadAllTextAsync(TestFiles.PathOf(fileName), TestContext.Current.CancellationToken));
        _service.GetSourceText(document).Should().BeSameAs(document.SourceText);
    }

    [Fact]
    public async Task The_text_of_an_xml_file_is_kept_as_well()
    {
        string path = Path.Join(Path.GetTempPath(), $"studio-{Guid.NewGuid():N}.xdd");
        DeviceDocument created = _service.CreateFromTemplate(DeviceTemplates.Generic, new NewDeviceOptions("Vendor", "Product"));
        try
        {
            await CanOpenFile.Xdd.WriteFileAsync(created.DataSheet!, path, TestContext.Current.CancellationToken);

            DeviceDocument document = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

            document.SourceText.Should().Be(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
            document.SourceText.Should().StartWith("<?xml");
            _service.ValidateSource(document, document.SourceText!).Should().BeEmpty("the INI validator does not apply to XML");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Text_that_is_not_utf8_is_decoded_as_the_library_does_and_the_byte_order_mark_is_dropped()
    {
        string content = await File.ReadAllTextAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken);
        string latin = Path.Join(Path.GetTempPath(), $"studio-{Guid.NewGuid():N}.eds");
        string bom = Path.Join(Path.GetTempPath(), $"studio-{Guid.NewGuid():N}.eds");
        try
        {
            await File.WriteAllBytesAsync(latin, System.Text.Encoding.Latin1.GetBytes(content.Replace("Example Vendor", "Fabrikat Müller", StringComparison.Ordinal)), TestContext.Current.CancellationToken);
            await File.WriteAllBytesAsync(bom, [.. System.Text.Encoding.UTF8.GetPreamble(), .. System.Text.Encoding.UTF8.GetBytes(content)], TestContext.Current.CancellationToken);

            DeviceDocument fromLatin = await _service.OpenAsync(latin, TestContext.Current.CancellationToken);
            DeviceDocument fromBom = await _service.OpenAsync(bom, TestContext.Current.CancellationToken);

            fromLatin.SourceText.Should().Contain("Fabrikat Müller");
            fromLatin.DeviceInfo.VendorName.Should().Be("Fabrikat Müller");
            fromBom.SourceText.Should().Be(content);
        }
        finally
        {
            File.Delete(latin);
            File.Delete(bom);
        }
    }

    [Fact]
    public async Task A_default_value_that_does_not_fit_its_type_is_reported_at_its_line()
    {
        string content = (await File.ReadAllTextAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken))
            .Replace("DefaultValue=2\r\nPDOMapping=0", "DefaultValue=300\r\nPDOMapping=0", StringComparison.Ordinal)
            .Replace("DefaultValue=2\nPDOMapping=0", "DefaultValue=300\nPDOMapping=0", StringComparison.Ordinal);
        string path = Path.Join(Path.GetTempPath(), $"studio-{Guid.NewGuid():N}.eds");
        try
        {
            await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken);
            DeviceDocument document = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

            IReadOnlyList<IniValidationIssue> issues = _service.ValidateSource(document, document.SourceText!);

            int expected = Array.FindIndex(SourceMap.SplitLines(content), l => l == "DefaultValue=300") + 1;
            expected.Should().BeGreaterThan(0);
            issues.Should().Contain(i => i.Line == expected && i.Severity == IniValidationSeverity.Error);
            issues.Should().OnlyContain(i => i.Line > 0);
            var map = SourceMap.Parse(document.SourceText!);
            map.TryGetObject(expected, out SourceObject owner).Should().BeTrue();
            owner.Should().Be(new SourceObject(0x1018, 0));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task A_clean_file_has_no_line_findings_of_the_error_kind()
    {
        DeviceDocument document = await _service.OpenAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken);

        _service.ValidateSource(document, document.SourceText!).Should().NotContain(i => i.Severity == IniValidationSeverity.Error);
    }

    [Fact]
    public void A_document_without_file_text_is_rendered_in_its_own_format()
    {
        DeviceDocument template = _service.CreateFromTemplate(DeviceTemplates.Generic, new NewDeviceOptions("Vendor", "Product"));

        // What a save leaves behind when the written file could not be read back.
        var xdd = DeviceDocument.ForDataSheet("device.xdd", DeviceDescriptionFormat.Xdd, template.DataSheet!);

        _service.GetSourceText(xdd).Should().StartWith("<").And.NotContain("[FileInfo]");
    }

    [Fact]
    public void A_new_document_has_no_file_text_but_can_be_rendered_without_side_effects()
    {
        DeviceDocument document = _service.CreateFromTemplate(DeviceTemplates.Generic, new NewDeviceOptions("Vendor", "Product"));

        document.SourceText.Should().BeNull();
        string? first = _service.GetSourceText(document);
        first.Should().Contain("[FileInfo]").And.Contain("ProductName=Product");
        _service.GetSourceText(document).Should().Be(first);
        document.SourceText.Should().BeNull();
        document.IsNew.Should().BeTrue();
    }

    [Fact]
    public async Task After_saving_a_new_document_its_text_is_the_text_of_the_file()
    {
        DeviceDocument created = _service.CreateFromTemplate(DeviceTemplates.Generic, new NewDeviceOptions("Vendor", "Product"));
        string path = Path.Join(Path.GetTempPath(), $"studio-{Guid.NewGuid():N}.eds");
        try
        {
            DeviceDocument saved = await _service.SaveAsync(created, path, TestContext.Current.CancellationToken);

            saved.SourceText.Should().Be(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
            saved.IsNew.Should().BeFalse();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("new.eds")]
    [InlineData("new.xdd")]
    public async Task What_changes_while_a_new_document_is_written_is_not_in_the_file(string name)
    {
        string folder = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;
        try
        {
            string path = Path.Join(folder, name);
            DeviceDocument created = _service.CreateFromTemplate(DeviceTemplates.Generic, new NewDeviceOptions("Vendor", "Before"));

            // It stays editable meanwhile; the editor counts what is changed now as not saved.
            Task<DeviceDocument> saving = _service.SaveAsync(created, path, TestContext.Current.CancellationToken);
            created.DeviceInfo.ProductName = "Meanwhile";
            DeviceDocument saved = await saving;

            (await _service.OpenAsync(path, TestContext.Current.CancellationToken)).DeviceInfo.ProductName.Should().Be("Before");
            saved.SourceText.Should().Contain("Before").And.NotContain("Meanwhile");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}

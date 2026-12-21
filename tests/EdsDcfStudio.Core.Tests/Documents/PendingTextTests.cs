using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Documents;

public sealed class PendingTextTests
{
    private readonly DeviceDocumentService _service = new();

    public static TheoryData<string> Corpus()
        => [.. Directory.GetFiles(TestFiles.PathOf("roundtrip"))
            .Where(f => Path.GetExtension(f) is ".eds" or ".dcf")
            .Select(f => Path.GetFileName(f))
            .Order(StringComparer.Ordinal)];

    private Task<DeviceDocument> OpenAsync(string fileName)
        => _service.OpenAsync(TestFiles.PathOf(fileName), TestContext.Current.CancellationToken);

    [Theory]
    [MemberData(nameof(Corpus))]
    public async Task The_text_of_an_unchanged_file_is_the_text_it_was_read_from(string fileName)
    {
        DeviceDocument document = await OpenAsync(Path.Join("roundtrip", fileName));

        PendingText pending = _service.GetPendingText(document);

        pending.Error.Should().BeNull();
        document.SourceEncoding!.GetBytes(pending.Text!).Should().Equal(
            await File.ReadAllBytesAsync(TestFiles.PathOf(Path.Join("roundtrip", fileName)), TestContext.Current.CancellationToken));
        pending.Text.Should().Be(document.SourceText);
    }

    [Fact]
    public async Task One_change_changes_one_line_and_records_no_modification_time()
    {
        DeviceDocument document = await OpenAsync("sample-device.eds");
        document.DataSheet!.ObjectDictionary.Objects[0x1017].DefaultValue = "500";
        string modificationDate = document.FileInfo.ModificationDate;

        PendingText pending = _service.GetPendingText(document);

        string[] before = SourceMap.SplitLines(document.SourceText!);
        string[] after = SourceMap.SplitLines(pending.Text!);
        after.Should().HaveCount(before.Length);
        before.Zip(after).Where(p => p.First != p.Second).Should().ContainSingle()
            .Which.Should().Be(("DefaultValue=0", "DefaultValue=500"));
        document.FileInfo.ModificationDate.Should().Be(modificationDate);
    }

    [Fact]
    public async Task A_saved_document_without_the_text_it_was_read_from_is_shown_and_cannot_be_saved()
    {
        DeviceDocument opened = await OpenAsync("sample-device.eds");
        DeviceDocument document = DeviceDocument.ForDataSheet(opened.FilePath!, opened.Format, opened.DataSheet!);

        PendingText pending = _service.GetPendingText(document);

        pending.Text.Should().Contain("[1018]");
        pending.Error.Should().Be(DeviceDocumentError.SourceTextMissing, "a save updates the text the file was read from");
    }

    [Fact]
    public async Task A_text_the_library_refuses_to_produce_is_reported_not_thrown()
    {
        DeviceDocument document = await OpenAsync("sample-device.eds");
        document.DataSheet!.ObjectDictionary.Objects[0x1017].ParameterName = "a\u0001b";

        PendingText pending = _service.GetPendingText(document);

        pending.Text.Should().BeNull();
        pending.Error.Should().Be(DeviceDocumentError.Unwritable);
        pending.Reason.Should().Contain("U+0001");
    }

    [Fact]
    public async Task A_character_the_encoding_of_the_file_lacks_is_reported_with_the_text()
    {
        DeviceDocument document = await OpenAsync(Path.Join("roundtrip", "latin1.eds"));
        document.DataSheet!.DeviceInfo.ProductName = "\u0394";

        PendingText pending = _service.GetPendingText(document);

        pending.Error.Should().Be(DeviceDocumentError.UnencodableText);
        pending.Text.Should().Contain("ProductName=\u0394");
    }

    [Fact]
    public void A_new_document_has_the_text_its_source_shows()
    {
        DeviceDocument document = _service.CreateFromTemplate(DeviceTemplates.All[0], new NewDeviceOptions("Vendor", "Product"));

        _service.GetPendingText(document).Should().Be(new PendingText(_service.GetSourceText(document)));
        _service.ReadSavedState(document).Should().BeNull();
    }

    [Fact]
    public async Task The_saved_state_is_read_from_the_text_whatever_was_changed_since()
    {
        DeviceDocument document = await OpenAsync("sample-device.eds");
        document.DataSheet!.ObjectDictionary.Objects[0x1017].DefaultValue = "500";

        DeviceDocument saved = _service.ReadSavedState(document)!;

        saved.DataSheet!.ObjectDictionary.Objects[0x1017].DefaultValue.Should().Be("0");
        saved.FilePath.Should().Be(document.FilePath);
    }

    [Fact]
    public async Task The_check_of_a_given_text_takes_its_lines_and_findings_from_that_text()
    {
        DeviceDocument document = await OpenAsync("sample-device.eds");
        document.DataSheet!.ObjectDictionary.Objects[0x2000].DefaultValue = "2000";
        string text = _service.GetPendingText(document).Text!;

        DocumentCheck check = DocumentChecker.CheckText(document, _service, text, null, ProjectRules.None);

        DocumentFinding finding = check.Findings.Should().ContainSingle().Which;
        check.Analysis.Lines[finding.Line!.Value - 1].Should().Be("DefaultValue=2000");
    }
}

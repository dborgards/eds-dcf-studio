using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Validation;

public sealed class RuleCatalogTests
{
    [Fact]
    public void A_known_code_finds_its_rule()
    {
        RuleCatalog.TryGet("OBJ005", out ValidationRule? rule).Should().BeTrue();

        rule!.Id.Should().Be("OBJ005");
        rule.Title.Should().NotBeNullOrWhiteSpace();
        RuleCatalog.Find("OBJ005").Should().BeSameAs(rule);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("NOPE999")]
    public void An_empty_or_unknown_code_finds_nothing(string? code)
    {
        RuleCatalog.TryGet(code, out ValidationRule? rule).Should().BeFalse();

        rule.Should().BeNull();
        RuleCatalog.Find(code).Should().BeNull();
    }

    [Fact]
    public async Task Every_code_the_raw_validator_reports_for_a_broken_file_is_in_the_catalogue()
    {
        string content = (await File.ReadAllTextAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken))
            .Replace("DefaultValue=2\r\nPDOMapping=0", "DefaultValue=300\r\nPDOMapping=0", StringComparison.Ordinal)
            .Replace("DefaultValue=2\nPDOMapping=0", "DefaultValue=300\nPDOMapping=0", StringComparison.Ordinal)
            .Replace("AccessType=", "AccessTyp=", StringComparison.Ordinal);
        string path = Path.Join(Path.GetTempPath(), $"studio-{Guid.NewGuid():N}.eds");
        try
        {
            await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken);
            var service = new DeviceDocumentService();
            DeviceDocument document = await service.OpenAsync(path, TestContext.Current.CancellationToken);

            string[] codes = [.. service.ValidateSource(document, document.SourceText!).Select(i => i.Code).Distinct()];

            codes.Should().NotBeEmpty();
            codes.Where(c => RuleCatalog.Find(c) is null).Should().BeEmpty("every raw code is in the catalogue");
        }
        finally
        {
            File.Delete(path);
        }
    }
}

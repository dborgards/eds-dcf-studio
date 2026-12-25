using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

/// <summary>Where the text of a file holds the references no entry of the object dictionary does.</summary>
public sealed class ReferenceLineTests
{
    // A module that brings a mapping parameter of its own, as CiA 306 writes it.
    private const string FixedObjects = """
        [M1FixedObjects]
        NrOfEntries=2
        1=0x1A00
        2=0x3000

        [M1Fixed1A00]
        ParameterName=TPDO mapping parameter
        ObjectType=0x9
        SubNumber=2
        InvertedSRAD=0x300001

        [M1Fixed1A00sub0]
        ParameterName=Number of entries
        DataType=0x0005
        AccessType=ro
        DefaultValue=1

        [M1Fixed1A00sub1]
        ParameterName=First object
        DataType=0x0007
        AccessType=rw
        DefaultValue=0x30000110

        [M1Fixed3000]
        ParameterName=Input
        DataType=0x0003
        AccessType=ro

        """;

    private static async Task<(DeviceDocument Document, string[] Lines)> Open()
    {
        string path = Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".dcf");
        try
        {
            string text = await File.ReadAllTextAsync(TestFiles.PathOf("references.dcf"), TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(path, text.TrimEnd() + "\n\n" + FixedObjects, TestContext.Current.CancellationToken);
            DeviceDocument document = await new DeviceDocumentService().OpenAsync(path, TestContext.Current.CancellationToken);
            return (document, SourceMap.SplitLines(document.SourceText!));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string? LineOf(ObjectReference reference, string[] lines)
        => ReferenceLine.Find(reference, SourceMap.Parse(lines), lines) is { } line ? lines[line - 1] : null;

    [Fact]
    public async Task Every_place_without_an_entry_has_its_line()
    {
        (DeviceDocument document, string[] lines) = await Open();

        ObjectReferences.To(document, 0x3000, null).Select(r => $"{r.Place}: {LineOf(r, lines)}").Should().Equal(
            "[M1FixedObjects]: 2=0x3000",
            "DefaultValue: DefaultValue=0x30000110",
            "InvertedSRAD: InvertedSRAD=0x300001");
        ObjectReferences.To(document, 0x2000, null).Where(r => r.HolderIndex is null).Select(r => LineOf(r, lines)).Should().Equal(
            "Range1=0x2000-0x20FF", "1=0x2000");
    }

    [Theory]
    [InlineData("[M1FixedObjects]\nNrOfEntries=2\nnone\n1=what\n3=0x3000", 5)]
    [InlineData("[M1FixedObjects]\nNrOfEntries=0", 1)]
    [InlineData("[M2FixedObjects]\n1=0x3000", null)]
    public void A_list_without_the_object_has_its_header_and_a_text_without_the_list_no_line(string text, int? expected)
    {
        var reference = new ObjectReference(ObjectReferenceKind.Module, null, null, 1, "[M1FixedObjects]", 0x3000, null, 0x3000, null);
        string[] lines = SourceMap.SplitLines(text);

        ReferenceLine.Find(reference, SourceMap.Parse(lines), lines).Should().Be(expected);
    }

    [Theory]
    [InlineData("M1Fixed1A00sub1", 1, 2)]
    [InlineData("M1Fixed1A00sub01", 1, 2)]
    [InlineData("m1fixed1a00SUB0a", 10, 2)]
    [InlineData("M1Fixed1A00sub0", 1, null)]
    [InlineData("M1Fixed1A00sub10", 1, null)]
    public void The_sub_index_of_a_section_may_be_padded(string section, byte subIndex, int? expected)
    {
        var reference = new ObjectReference(ObjectReferenceKind.PdoMapping, 0x1A00, subIndex, 1, "DefaultValue", 0x3000, 1, 0x3000, 1);
        string[] lines = SourceMap.SplitLines($"[{section}]\nDefaultValue=0x30000110");

        ReferenceLine.Find(reference, SourceMap.Parse(lines), lines).Should().Be(expected);
    }

    [Fact]
    public void A_link_of_a_module_object_is_in_a_section_of_its_own()
    {
        var reference = new ObjectReference(ObjectReferenceKind.ObjectLink, 0x3000, null, 1, "ObjectLinks 2", 0x6000, null, 0x6000, null);
        string[] lines = SourceMap.SplitLines("[m1fixed3000objectlinks]\nObjectLinks=2\n1=0x2000\n2=0x6000");

        ReferenceLine.Find(reference, SourceMap.Parse(lines), lines).Should().Be(4);
    }
}

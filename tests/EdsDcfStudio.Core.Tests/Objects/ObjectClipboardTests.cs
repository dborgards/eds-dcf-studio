using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

public sealed class ObjectClipboardTests
{
    private readonly DeviceDocumentService _service = new();

    private Task<DeviceDocument> OpenAsync(string file)
        => _service.OpenAsync(Path.Join(AppContext.BaseDirectory, "TestData", file), TestContext.Current.CancellationToken);

    private static DeviceDocument Copy(DeviceDocument source, params ushort[] indexes)
        => ObjectClipboard.Read(ObjectClipboard.Write(source, indexes)) ?? throw new InvalidOperationException("Nothing was copied.");

    [Theory]
    [InlineData("sample-device.eds", DeviceDescriptionFormat.Eds)]
    [InlineData("sample-node.dcf", DeviceDescriptionFormat.Dcf)]
    [InlineData("convert-device.xdd", DeviceDescriptionFormat.Eds)]
    [InlineData("convert-device.eds", DeviceDescriptionFormat.Eds)]
    [InlineData("convert-node.dcf", DeviceDescriptionFormat.Dcf)]
    public async Task Every_object_survives_the_way_through_the_clipboard(string file, DeviceDescriptionFormat format)
    {
        DeviceDocument source = await OpenAsync(file);
        ushort[] indexes = [.. source.ObjectDictionary.Objects.Keys];

        DeviceDocument copied = Copy(source, indexes);

        copied.Format.Should().Be(format);
        copied.FileName.Should().Be(file);
        copied.ObjectDictionary.Objects.Keys.Should().BeEquivalentTo(indexes);
        foreach (CanOpenObject original in source.ObjectDictionary.Objects.Values)
        {
            CanOpenObject copy = copied.ObjectDictionary.Objects[original.Index];
            (copy.ParameterName, copy.ObjectType, copy.DefaultValue ?? "").Should().Be((original.ParameterName, original.ObjectType, original.DefaultValue ?? ""));
            copy.SubObjects.Keys.Should().BeEquivalentTo(original.SubObjects.Keys);
        }

        // Attribute by attribute, except the links, which are left out.
        if (source.Format == format)
        {
            DocumentComparison.Compare(source, copied).Where(e => e.Index is not null).SelectMany(e => e.Attributes.Select(a => a.Name))
                .Should().OnlyContain(name => name == "ObjectLinks");
        }
    }

    [Fact]
    public async Task Configured_values_come_along_and_object_links_do_not()
    {
        DeviceDocument source = await OpenAsync("sample-node.dcf");
        source.ObjectDictionary.Objects[0x1017].ObjectLinks.Add(0x2000);

        CanOpenObject copy = Copy(source, 0x1017).ObjectDictionary.Objects[0x1017];

        copy.ParameterValue.Should().Be("500");
        copy.ObjectLinks.Should().BeEmpty();
        source.ObjectDictionary.Objects[0x1017].ObjectLinks.Should().ContainSingle();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0x1017")]
    [InlineData("\nEDS")]
    [InlineData("XML\n<a/>")]
    [InlineData("EDS\n")]
    [InlineData("EDS\nno section")]
    [InlineData("DCF\n[MandatoryObjects]\nSupportedObjects=1\n1=0x1000\n[1000]\nObjectType=x")]
    public void Other_text_holds_no_objects(string? text)
        => ObjectClipboard.Read(text).Should().BeNull();

    [Fact]
    public async Task Text_without_a_file_name_still_holds_its_objects()
    {
        DeviceDocument source = await OpenAsync("sample-device.eds");
        string text = ObjectClipboard.Write(source, [0x1017]).Replace("FileName=sample-device.eds", "FileName=", StringComparison.Ordinal);

        ObjectClipboard.Read(text)!.ObjectDictionary.Objects.Keys.Should().Equal(0x1017);
    }

    [Fact]
    public async Task Objects_move_together_and_keep_their_distance()
    {
        DeviceDocument source = await OpenAsync("sample-node.dcf");
        DeviceDocument copied = Copy(source, 0x6000, 0x6040);
        ObjectClipboard.FirstIndex(copied).Should().Be(0x6000);

        ObjectClipboard.Check(source, copied, 0x6000).Should().Be((IndexProblem.Exists, 0x6000));
        ObjectClipboard.Check(source, copied, 0x1FC0).Should().Be((IndexProblem.Exists, 0x2000), "the second one would go there");
        ObjectClipboard.Check(source, copied, 0x0FFF).Problem.Should().Be(IndexProblem.OutOfRange);
        ObjectClipboard.Check(source, copied, 0xFFC0).Should().Be((IndexProblem.OutOfRange, 0x10000), "the second one is what does not fit");
        ObjectClipboard.Check(source, copied, 0xFFBF).Problem.Should().Be(IndexProblem.None);
        ObjectClipboard.NextFree(source, copied).Should().Be(0x6001);

        DeviceDocument moved = ObjectClipboard.MovedTo(copied, 0x2100);

        moved.ObjectDictionary.Objects.Keys.Should().BeEquivalentTo(new ushort[] { 0x2100, 0x2140 });
        moved.ObjectDictionary.ManufacturerObjects.Should().BeEquivalentTo(new ushort[] { 0x2100, 0x2140 });
        moved.Commissioning!.NodeId.Should().Be(5);
        copied.ObjectDictionary.Objects.Keys.Should().BeEquivalentTo(new ushort[] { 0x6000, 0x6040 });
    }

    [Fact]
    public async Task There_may_be_no_free_place_after_the_objects()
    {
        DeviceDocument document = await OpenAsync("sample-device.eds");
        ObjectStructure.AddObject(document, ObjectStructure.CreateObject(0xFFFE, "Last but one", CanOpenObjectType.Var, CanOpenDataType.Unsigned8)).Apply();
        ObjectStructure.AddObject(document, ObjectStructure.CreateObject(0xFFFF, "Last", CanOpenObjectType.Var, CanOpenDataType.Unsigned8)).Apply();

        ObjectClipboard.NextFree(document, Copy(document, 0xFFFE)).Should().BeNull();
    }

    [Fact]
    public async Task Text_with_no_object_in_it_holds_none()
    {
        DeviceDocument source = await OpenAsync("sample-device.eds");

        ObjectClipboard.Read(ObjectClipboard.Write(source, [0x2FFF])).Should().BeNull();
    }

    [Fact]
    public async Task A_place_that_only_the_file_uses_is_not_suggested()
    {
        DeviceDocument document = await OpenAsync("sample-device.eds");
        document.DataSheet!.AdditionalSections["2001"] = [];

        ObjectClipboard.NextFree(document, Copy(document, 0x2000)).Should().Be(0x2002);
    }

    [Theory]
    [InlineData("convert-device.xdd")]
    [InlineData("sample-node.dcf")]
    public async Task An_index_is_checked_in_every_format(string file)
    {
        DeviceDocument document = await OpenAsync(file);

        StructureInput.CheckIndex("2FFF", document, CanOpenObjectType.Array).Problem.Should().Be(IndexProblem.None);
        DeviceDocument unsaved = document.DataSheet is { } sheet
            ? DeviceDocument.ForDataSheet(document.FilePath!, document.Format, sheet)
            : document;
        StructureInput.CheckIndex("2FFF", unsaved, CanOpenObjectType.Array).Problem.Should().Be(IndexProblem.None);
    }

    [Fact]
    public async Task A_data_type_definition_stays_among_the_data_types()
    {
        DeviceDocument document = await OpenAsync("sample-device.eds");
        ObjectStructure.AddObject(document, ObjectStructure.CreateObject(0x0040, "Own type", CanOpenObjectType.DefType, CanOpenDataType.Unsigned8)).Apply();
        DeviceDocument copied = Copy(document, 0x0040);
        copied.ObjectDictionary.Objects[0x0040].ObjectType.Should().Be(CanOpenObjectType.DefType);

        ObjectClipboard.NextFree(document, copied).Should().Be(0x0041);
        ObjectClipboard.Check(document, copied, 0x025F).Problem.Should().Be(IndexProblem.None);
        ObjectClipboard.Check(document, copied, 0x2100).Should().Be((IndexProblem.OutOfRange, 0x2100));

        // With another object beside it, both have to stay in their range.
        DeviceDocument both = Copy(document, 0x0040, 0x2000);
        ObjectClipboard.Check(document, both, 0x0260).Should().Be((IndexProblem.OutOfRange, 0x0260));
        ObjectClipboard.NextFree(document, both).Should().Be(0x0041);
        ObjectClipboard.MovedTo(both, 0x0041).ObjectDictionary.Objects.Keys.Should().BeEquivalentTo(new ushort[] { 0x0041, 0x2001 });
    }
}

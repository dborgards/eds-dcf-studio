using EdsDcfNet.Models;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

public sealed class ObjectAreasTests
{
    [Theory]
    [InlineData(0x0005, ObjectArea.DataTypes)]
    [InlineData(0x1000, ObjectArea.Communication)]
    [InlineData(0x1FFF, ObjectArea.Communication)]
    [InlineData(0x2000, ObjectArea.Manufacturer)]
    [InlineData(0x5FFF, ObjectArea.Manufacturer)]
    [InlineData(0x6000, ObjectArea.DeviceProfile)]
    [InlineData(0x9FFF, ObjectArea.DeviceProfile)]
    [InlineData(0xA000, ObjectArea.Other)]
    [InlineData(0xFFFF, ObjectArea.Other)]
    public void An_index_belongs_to_the_area_cia_301_assigns_it(int index, ObjectArea expected)
        => ObjectAreas.Of((ushort)index).Should().Be(expected);
}

public sealed class ObjectDescriptionsTests
{
    [Fact]
    public void Indices_are_rendered_as_four_hex_digits_and_sub_indices_as_two()
    {
        ObjectDescriptions.Index(0x1018).Should().Be("0x1018");
        ObjectDescriptions.Index(0x00A0).Should().Be("0x00A0");
        ObjectDescriptions.SubIndex(0x0A).Should().Be("0x0A");
    }

    [Fact]
    public void Codes_are_rendered_with_their_cia_names_and_unknown_codes_as_hex()
    {
        ObjectDescriptions.ObjectType(0x9).Should().Be("RECORD");
        ObjectDescriptions.ObjectType(0x42).Should().Be("0x42");
        ObjectDescriptions.DataType(0x0007).Should().Be("UNSIGNED32");
        ObjectDescriptions.DataType(0x0040).Should().Be("0x0040");
        ObjectDescriptions.DataType(null).Should().BeEmpty();
        ObjectDescriptions.Access(AccessType.ReadWriteOutput).Should().Be("rww");
        ObjectDescriptions.Access(AccessType.Constant).Should().Be("const");
    }
}

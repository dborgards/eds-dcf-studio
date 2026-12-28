using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Templates;

namespace EdsDcfStudio.Core.Tests.Objects;

/// <summary>The members of a DEFSTRUCT and the data types they name.</summary>
public sealed class StructureDefinitionTests
{
    private readonly DeviceDocument _document;
    private readonly CanOpenObject _structure;

    public StructureDefinitionTests()
    {
        _document = DeviceTemplates.Generic.ReadDocument();
        _structure = Add(0x60, "Sample", CanOpenObjectType.DefStruct);
        ObjectStructure.AddSubObject(_document, _structure, "Time", CanOpenDataType.Unsigned32).Apply();
    }

    private CanOpenObject Add(ushort index, string name, byte objectType)
    {
        CanOpenObject added = ObjectStructure.CreateObject(index, name, objectType, CanOpenDataType.Unsigned8);
        ObjectStructure.AddObject(_document, added).Apply();
        return added;
    }

    [Fact]
    public void A_member_reads_as_the_index_of_its_data_type()
    {
        CanOpenSubObject member = _structure.SubObjects[1];

        (member.DataType, member.AccessType, member.DefaultValue).Should().Be((CanOpenDataType.Unsigned16, AccessType.ReadOnly, "0x0007"));
        (_structure.SubNumber, _structure.SubObjects[0].DefaultValue).Should().Be(((byte?)2, "1"));
        _structure.DataType.Should().BeNull();
        StructureDefinition.MemberType(_structure, 1).Should().Be(CanOpenDataType.Unsigned32);
    }

    [Fact]
    public void Only_the_listed_members_of_a_DEFSTRUCT_can_be_changed()
    {
        StructureDefinition.IsMember(_structure, 1).Should().BeTrue();
        StructureDefinition.IsMember(_structure, 0).Should().BeFalse("it is the highest sub-index");
        StructureDefinition.IsMember(_structure, 2).Should().BeFalse();
        StructureDefinition.IsMember(_structure, null).Should().BeFalse();
        StructureDefinition.IsMember(_document.ObjectDictionary.Objects[0x1018], 1).Should().BeFalse("a RECORD");

        Action change = () => StructureDefinition.ChangeMemberType(_document, 0x1018, 1, 5);
        change.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void A_member_can_have_the_DEFTYPE_objects_of_the_file_but_no_structure()
    {
        Add(0x41, "Angle", CanOpenObjectType.DefType);
        Add(0x40, "Pair", CanOpenObjectType.DefStruct);

        StructureDefinition.TypeChoices(_document, _structure).Should().Equal([.. ObjectStructure.NewDataTypes, 0x41], "CiA 301 composes structures of standard data types");
        StructureDefinition.TypeName(_document, 0x41).Should().Be("0x0041 Angle");
        StructureDefinition.TypeName(_document, 0x42).Should().Be("0x0042");
        StructureDefinition.TypeName(_document, CanOpenDataType.Real32).Should().Be("REAL32");

        _structure.SubObjects[1].DefaultValue = "0x40";
        StructureDefinition.TypeChoices(_document, _structure, 1)[0].Should().Be(0x40, "what the file has can be kept");
    }

    [Fact]
    public void A_member_of_an_old_implementation_is_offered_what_fits_into_an_UNSIGNED8()
    {
        Add(0x61, "Angle", CanOpenObjectType.DefType);
        Add(0x120, "Speed", CanOpenObjectType.DefType);
        StructureDefinition.TypeChoices(_document, _structure, 1).Should().Contain([0x61, 0x120]);

        _structure.SubObjects[1].DataType = CanOpenDataType.Unsigned8;

        StructureDefinition.TypeChoices(_document, _structure, 1).Should().Contain(0x61).And.NotContain(0x120);
    }

    [Theory]
    [InlineData("0x0007", "0x0008")]
    [InlineData("7", "8")]
    [InlineData("0x7", "0x8")]
    [InlineData(null, "0x0008")]
    [InlineData("REAL", "0x0008")]
    public void Another_data_type_is_written_like_the_one_before(string? before, string after)
    {
        _structure.SubObjects[1].DefaultValue = before;
        StructureChange change = StructureDefinition.ChangeMemberType(_document, 0x60, 1, CanOpenDataType.Real32);

        change.Apply();
        _structure.SubObjects[1].DefaultValue.Should().Be(after);

        change.Revert();
        _structure.SubObjects[1].DefaultValue.Should().Be(before);
    }
}

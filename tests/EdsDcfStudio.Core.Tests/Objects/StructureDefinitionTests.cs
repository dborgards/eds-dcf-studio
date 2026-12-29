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

    private static StructureChange Move(DeviceDocument document, ushort index, ushort newIndex)
    {
        StructureChange change = ObjectStructure.MoveObject(document, index, newIndex);
        change.Apply();
        return change;
    }

    [Theory]
    [InlineData("0x0040", "0x0041")]
    [InlineData("64", "65")]
    [InlineData("0x40", "0x41")]
    [InlineData("0100", "0101")]
    public void A_member_follows_the_DEFTYPE_it_names_in_its_notation(string before, string after)
    {
        Add(0x40, "Angle", CanOpenObjectType.DefType);
        ObjectStructure.AddSubObject(_document, _structure, "Position", 0x40).Apply();
        _structure.SubObjects[2].DefaultValue = before;
        _structure.SubObjects[0].DefaultValue = "0x40";
        ObjectReferences.To(_document, 0x40, null).Should().Equal(
            new ObjectReference(ObjectReferenceKind.StructureMember, 0x60, 2, null, "DefaultValue", 0x40, null, 0x40, null));
        ObjectReferences.StayingOnMove(_document, 0x40, null).Should().BeEmpty();

        StructureChange change = Move(_document, 0x40, 0x41);

        change.ReferencesFollowed.Should().Be(1);
        _structure.SubObjects.OrderBy(s => s.Key).Select(s => s.Value.DefaultValue).Should().Equal("0x40", "0x0007", after);
        ObjectReferences.To(_document, 0x40, null).Should().BeEmpty();

        change.Revert();
        _structure.SubObjects[2].DefaultValue.Should().Be(before);
    }

    [Fact]
    public void A_member_that_is_an_UNSIGNED8_follows_only_where_the_index_fits()
    {
        Add(0x40, "Angle", CanOpenObjectType.DefType);
        CanOpenSubObject member = _structure.SubObjects[1];
        (member.DataType, member.DefaultValue) = (CanOpenDataType.Unsigned8, "0x40");

        StructureChange change = Move(_document, 0x40, 0x100);
        (change.ReferencesFollowed, member.DefaultValue).Should().Be((0, "0x40"));
        ObjectReferences.To(_document, 0x40, null).Should().ContainSingle();
        change.Revert();

        Move(_document, 0x40, 0xFF).ReferencesFollowed.Should().Be(1);
        member.DefaultValue.Should().Be("0xFF");
    }

    [Fact]
    public void A_member_with_a_data_type_of_CiA_301_does_not_follow_the_object_that_describes_it()
    {
        Add(0x07, "UNSIGNED32", CanOpenObjectType.DefType);
        ObjectReferences.To(_document, 0x07, null).Should().BeEmpty();

        Move(_document, 0x07, 0x40).ReferencesFollowed.Should().Be(0);

        _structure.SubObjects[1].DefaultValue.Should().Be("0x0007");
    }

    [Fact]
    public void An_expression_and_the_shared_value_of_a_compact_DEFSTRUCT_stay()
    {
        Add(0x40, "Angle", CanOpenObjectType.DefType);
        _structure.SubObjects[1].DefaultValue = "$NODEID+0x3F";
        CanOpenObject compact = Add(0x61, "Compact", CanOpenObjectType.DefStruct);
        (compact.CompactSubObj, compact.DefaultValue) = (3, "0x0040");

        ObjectReferences.StayingOnMove(_document, 0x40, null).Select(r => (r.HolderIndex, r.HolderSubIndex))
            .Should().Equal((0x60, (byte?)1), (0x61, null));
        Move(_document, 0x40, 0x41).ReferencesFollowed.Should().Be(0);
        (_structure.SubObjects[1].DefaultValue, compact.DefaultValue).Should().Be(("$NODEID+0x3F", "0x0040"));
    }

    [Fact]
    public void Members_follow_when_the_structure_and_its_types_move_together()
    {
        Add(0x40, "Angle", CanOpenObjectType.DefType);
        Add(0x41, "Speed", CanOpenObjectType.DefType);
        _structure.SubObjects[1].DefaultValue = "0x0040";
        ObjectStructure.AddSubObject(_document, _structure, "Speed", 0x41).Apply();

        StructureBatchChange change = StructureBatch.MoveObjects(
            _document, [new EntryAddress(0x40, null), new EntryAddress(0x41, null), new EntryAddress(0x60, null)], 0x41);
        change.Kept.Should().BeEmpty();
        change.Apply();

        CanOpenObject moved = _document.ObjectDictionary.Objects[0x61];
        (moved.SubObjects[1].DefaultValue, moved.SubObjects[2].DefaultValue).Should().Be(("0x0041", "0x0042"));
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

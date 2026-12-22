using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

public sealed class ObjectAttributesTests
{
    [Theory]
    [InlineData(0x0u, ObjectAttributes.RefuseWriteOnDownload, true, 0x1u)]
    [InlineData(0x1u, ObjectAttributes.RefuseReadOnScan, true, 0x3u)]
    [InlineData(0x80000003u, ObjectAttributes.RefuseWriteOnDownload, false, 0x80000002u)]
    [InlineData(0x80000002u, ObjectAttributes.RefuseReadOnScan, false, 0x80000000u)]
    public void One_bit_changes_and_the_others_stay(uint flags, uint bit, bool set, uint expected)
    {
        ObjectAttributes.With(flags, bit, set).Should().Be(expected);
        ObjectAttributes.IsSet(expected, bit).Should().Be(set);
    }

    [Theory]
    [InlineData(0x0u, false)]
    [InlineData(0x3u, false)]
    [InlineData(0x4u, true)]
    [InlineData(0x80000001u, true)]
    public void Bits_beyond_the_two_are_told(uint flags, bool other)
        => ObjectAttributes.HasOtherBits(flags).Should().Be(other);

    [Fact]
    public void The_sub_objects_of_a_compact_object_keep_their_flags_and_sub_index_0_its_denotation()
    {
        var compact = new CanOpenObject { CompactSubObj = 2 };

        ObjectAttributes.CanEditObjFlags(compact, null).Should().BeTrue();
        ObjectAttributes.CanEditObjFlags(compact, 1).Should().BeFalse();
        ObjectAttributes.CanEditDenotation(compact, null).Should().BeTrue();
        ObjectAttributes.CanEditDenotation(compact, 1).Should().BeTrue();
        ObjectAttributes.CanEditDenotation(compact, 0).Should().BeFalse();
        ObjectAttributes.CanEditDenotation(new CanOpenObject(), 0).Should().BeTrue();
    }

    [Fact]
    public void A_DOMAIN_object_without_sub_objects_takes_transfer_files()
    {
        ObjectAttributes.TakesTransferFiles(new CanOpenObject { ObjectType = CanOpenObjectType.Domain }).Should().BeTrue();
        ObjectAttributes.TakesTransferFiles(new CanOpenObject { ObjectType = CanOpenObjectType.Var, DataType = CanOpenDataType.Domain }).Should().BeTrue();
        ObjectAttributes.TakesTransferFiles(new CanOpenObject { ObjectType = CanOpenObjectType.Var, DataType = CanOpenDataType.Unsigned8 }).Should().BeFalse();
    }

    [Theory]
    [InlineData("  Inlet valve  ", "Inlet valve")]
    [InlineData("a\tb", "a\tb")]
    [InlineData("   ", null)]
    public void A_free_text_is_trimmed_and_empty_removes_it(string input, string? expected)
    {
        ValueInputResult result = ValueInput.CheckText(input);

        result.IsValid.Should().BeTrue();
        result.Value.Should().Be(expected);
    }

    [Theory]
    [InlineData("a\nb", ValueInputProblem.NotSingleLine)]
    [InlineData("a\u0001b", ValueInputProblem.ControlCharacter)]
    public void A_free_text_that_no_line_can_hold_is_refused(string input, ValueInputProblem problem)
        => ValueInput.CheckText(input).Problem.Should().Be(problem);
}

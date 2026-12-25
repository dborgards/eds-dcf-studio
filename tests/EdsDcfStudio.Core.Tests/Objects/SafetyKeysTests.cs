using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Tests.Mapping;

namespace EdsDcfStudio.Core.Tests.Objects;

/// <summary><c>SRDOMapping</c>, <c>InvertedSRAD</c>, <c>ParamRefd</c> and <c>ObjectLinks</c>.</summary>
public sealed class SafetyKeysTests
{
    [Theory]
    [InlineData("0x6121:01", "0x612101")]
    [InlineData("6121:1", "0x612101")]
    [InlineData("0x612101", "0x612101")]
    [InlineData(" 0x61ab ", "0x61AB00")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void InvertedSRAD_takes_an_address_or_the_number_of_the_file(string? input, string? expected)
        => InvertedSrad.Check(input).Should().Be(new ValueInputResult(ValueInputProblem.None, expected));

    [Theory]
    [InlineData("text")]
    [InlineData("0x6121:xx")]
    [InlineData("0x6121:101")]
    [InlineData("0x0FFF:01")]
    [InlineData("0x61210101")]
    [InlineData("612101:01")]
    public void InvertedSRAD_refuses_what_is_no_address(string input)
        => InvertedSrad.Check(input).Problem.Should().Be(ValueInputProblem.NotAnAddress);

    [Fact]
    public void ParamRefd_has_at_most_249_characters()
    {
        ValueInput.CheckReferenceDesignator(new string('a', 249)).IsValid.Should().BeTrue();
        ValueInput.CheckReferenceDesignator(new string('a', 250)).Should().Be(new ValueInputResult(ValueInputProblem.TooLong, null, "249"));
        ValueInput.CheckReferenceDesignator("a\nb").Problem.Should().Be(ValueInputProblem.NotSingleLine);
        ValueInput.CheckReferenceDesignator(null).Should().Be(new ValueInputResult(ValueInputProblem.None, null));
    }

    [Theory]
    [InlineData("0x6120, 6126;0x2100 1018", "0x6120, 0x6126, 0x2100, 0x1018")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Links_are_indices_apart_by_anything_usual(string? input, string? expected)
        => ObjectLinkList.Check(input).Should().Be(new ValueInputResult(ValueInputProblem.None, expected));

    [Theory]
    [InlineData("0x6120, text")]
    [InlineData("0x0005")]
    [InlineData("0x61200")]
    public void Links_refuse_what_is_no_index(string input)
        => ObjectLinkList.Check(input).Problem.Should().Be(ValueInputProblem.NotAnIndexList);

    private static DeviceDocument Open(string text)
        => DeviceDocument.ForDataSheet("device.eds", DeviceDescriptionFormat.Eds, CanOpenFile.Eds.ReadString(text), text);

    [Fact]
    public async Task Links_that_change_are_saved_and_can_be_taken_back()
    {
        foreach (string file in new[] { "safety-encoder.eds", "safety-encoder.dcf" })
        {
            DeviceDocument document = await new DeviceDocumentService().OpenAsync(TestFiles.PathOf(file), TestContext.Current.CancellationToken);
            string Saved() => document.DataSheet is { } sheet
                ? CanOpenFile.Eds.UpdateString(document.SourceText!, sheet)
                : CanOpenFile.Dcf.UpdateString(document.SourceText!, document.Configuration!);
            CanOpenObject linked = document.Object(0x6130), plain = document.Object(0x6200);
            ObjectLinkList.CanEdit(document, linked).Should().BeTrue();
            ObjectLinkList.CanEdit(document, plain).Should().BeTrue();

            (Action apply, Action revert) = ObjectLinkList.Change(document, linked, [0x2100]);
            (Action add, Action takeBack) = ObjectLinkList.Change(document, plain, [0x6201, 0x6120]);
            (Action clear, Action restore) = ObjectLinkList.Change(document, document.Object(0x2100), []);
            apply();
            add();
            clear();
            string text = Saved().ReplaceLineEndings("\n");
            text.Should().Contain("[6130ObjectLinks]\nObjectLinks=1\n1=0x2100\n").And.Contain("[6200ObjectLinks]\nObjectLinks=2\n1=0x6201\n2=0x6120\n").And.NotContain("[2100ObjectLinks]");

            restore();
            takeBack();
            revert();
            Saved().Should().Be(document.SourceText);
        }
    }

    [Theory]
    [InlineData("ObjectLinks=2\n1=0x6120\n2=6126H", false)]
    [InlineData("ObjectLinks=1\n1=0x6120\n2=0x6126", false)]
    [InlineData("ObjectLinks=2\n1=0x6120\n3=0x6126", false)]
    [InlineData("ObjectLinks=x\n1=0x6120", false)]
    [InlineData("ObjectLinks=1\n1=0x16120", false)]
    [InlineData("1=0x6120", false)]
    [InlineData("; a comment\nObjectLinks=2\n01=0x6120\n2=0x6126", true)]
    public void Links_the_model_does_not_hold_completely_are_left_alone(string section, bool expected)
    {
        DeviceDocument document = Open(File.ReadAllText(TestFiles.PathOf("safety-encoder.eds")).ReplaceLineEndings("\n")
            .Replace("ObjectLinks=2\n1=0x6120\n2=0x6126", section, StringComparison.Ordinal));

        ObjectLinkList.CanEdit(document, document.Object(0x6130)).Should().Be(expected);
    }

    [Fact]
    public void The_file_format_decides_which_keys_can_be_changed()
    {
        CanOpenObject variable = new() { Index = 0x6120, ObjectType = CanOpenObjectType.Var };
        CanOpenObject compact = new() { Index = 0x6126, ObjectType = CanOpenObjectType.Array, CompactSubObj = 1 };
        compact.SubObjects[1] = new CanOpenSubObject { SubIndex = 1 };
        EditRules eds = EditRules.For(DeviceDescriptionFormat.Eds), dcf = EditRules.For(DeviceDescriptionFormat.Dcf), xdc = EditRules.For(DeviceDescriptionFormat.Xdc);

        (eds.CanEditSrdoMapping(variable, null), dcf.CanEditSrdoMapping(variable, null), xdc.CanEditSrdoMapping(variable, null), eds.CanEditSrdoMapping(compact, 1))
            .Should().Be((true, true, false, false));
        (eds.CanEditParamRefd(variable, null), dcf.CanEditParamRefd(variable, null), xdc.CanEditParamRefd(variable, null), dcf.CanEditParamRefd(compact, 1), dcf.CanEditParamRefd(compact, null))
            .Should().Be((false, true, false, false, true));
        ObjectLinkList.CanEdit(DeviceDocument.ForNewDataSheet("new.eds", new ElectronicDataSheet()), variable).Should().BeTrue();
    }

    [Fact]
    public async Task XML_files_have_no_links_to_change()
    {
        DeviceDocument document = await new DeviceDocumentService().OpenAsync(TestFiles.PathOf("convert-device.xdd"), TestContext.Current.CancellationToken);

        ObjectLinkList.CanEdit(document, document.ObjectDictionary.Objects.Values.First()).Should().BeFalse();
    }

    [Fact]
    public void A_moved_object_takes_its_SRDO_mapping_and_InvertedSRAD_along()
    {
        DeviceDocument document = SafetyDevice.Eds();
        StructureChange change = ObjectStructure.MoveObject(document, 0x6121, 0x6125);
        change.Apply();

        change.ReferencesFollowed.Should().Be(2);
        document.Sub(0x1381, 2).DefaultValue.Should().Be("0x61250010");
        document.Object(0x6120).InvertedSrad.Should().Be("0x612500");
        ObjectReferences.To(document, 0x6121, null).Should().BeEmpty();

        change.Revert();
        document.Sub(0x1381, 2).DefaultValue.Should().Be("0x61210010");
        document.Object(0x6120).InvertedSrad.Should().Be("0x612100");
    }

    [Fact]
    public void A_moved_sub_object_takes_them_along_too()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Object(0x6130).InvertedSrad = "0x612700"; // another sub-object
        ObjectReferences.StayingOnMove(document, 0x6127, 1).Should().BeEmpty();

        ObjectStructure.MoveSubObject(document, document.Object(0x6127), 1, 2).Apply();

        document.Sub(0x1382, 2).DefaultValue.Should().Be("0x61270210");
        document.Sub(0x6126, 1).InvertedSrad.Should().Be("0x612702");
        document.Object(0x6130).InvertedSrad.Should().Be("0x612700");
    }

    [Fact]
    public void An_entry_of_a_compact_object_does_not_follow()
    {
        DeviceDocument document = SafetyDevice.Eds();
        document.Object(0x6126).CompactSubObj = 1;

        ObjectReferences.StayingOnMove(document, 0x6127, null).Select(r => r.HolderIndex).Should().Equal((ushort)0x6126);
        ObjectReferences.StayingOnMove(document, 0x1381, null).Should().BeEmpty();
    }
}

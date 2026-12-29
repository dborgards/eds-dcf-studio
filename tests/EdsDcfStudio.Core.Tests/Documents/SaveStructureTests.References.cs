using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <content>Saving after a move that PDO mapping entries and object links followed.</content>
public sealed partial class SaveStructureTests
{
    // Mapping parameters and object links that name 2000h, as sections of lf.eds or lf.dcf.
    private const string Mappings =
        "[1600]\nParameterName=RPDO mapping\nObjectType=0x9\nSubNumber=3\n\n"
        + "[1600sub0]\nParameterName=Count\nObjectType=0x7\nDataType=0x0005\nAccessType=rw\nDefaultValue=2\nPDOMapping=0\n\n"
        + "[1600sub1]\nParameterName=First\nObjectType=0x7\nDataType=0x0007\nAccessType=rw\nDefaultValue=0x20000010\nPDOMapping=0\n\n"
        + "[1600sub2]\nParameterName=Gap\nObjectType=0x7\nDataType=0x0007\nAccessType=rw\nDefaultValue=0x00050008\nPDOMapping=0\n\n"
        + "[1A00]\nParameterName=TPDO mapping\nObjectType=0x9\nSubNumber=4\n\n"
        + "[1A00sub0]\nParameterName=Count\nObjectType=0x7\nDataType=0x0005\nAccessType=rw\nDefaultValue=3\nPDOMapping=0\n\n"
        + "[1A00sub1]\nParameterName=First\nObjectType=0x7\nDataType=0x0007\nAccessType=rw\nDefaultValue=0x20000010\nPDOMapping=0\n{configured}\n"
        + "[1A00sub2]\nParameterName=Second\nObjectType=0x7\nDataType=0x0007\nAccessType=rw\nDefaultValue=$NODEID+0x20000010\nPDOMapping=0\n\n"
        + "[1A00sub3]\nParameterName=Third\nObjectType=0x7\nDataType=0x0007\nAccessType=rw\nDefaultValue=0x60000010\nPDOMapping=0\n\n"
        + "[1017ObjectLinks]\nObjectLinks=3\n1=0x2000\n2=8192\n3=0x6000\n";

    // The same two values of 1A00:01 and 1600:01, before and after the move of 2000h to 2100h.
    private static readonly string[] MappedBefore = ["DefaultValue=0x20000010", "DefaultValue=0x20000010", "1=0x2000"];
    private static readonly string[] MappedAfter = ["DefaultValue=0x21000010", "DefaultValue=0x21000010", "1=0x2100"];

    [Theory]
    [InlineData("lf.eds", "\n")]
    [InlineData("lf.dcf", "\n")]
    [InlineData("lf.dcf", "\r\n")]
    public async Task A_move_changes_only_the_digits_of_the_mappings_and_links_that_follow(string name, string newLine)
    {
        (DeviceDocument opened, string before) = await OpenText(name, (await TextWithMappings(name)).ReplaceLineEndings(newLine));
        bool isDcf = opened.Configuration is not null;
        StructureChange change = ObjectStructure.MoveObject(opened, 0x2000, 0x2100);
        change.Apply();

        string after = await SaveAndReadBack(opened, name);

        change.ReferencesFollowed.Should().Be(3);
        (List<string> removed, List<string> added) = Differences(WithoutSectionsOf(before, "2000"), WithoutSectionsOf(after, "2100"));
        // The list line of the object itself reads like the link.
        removed.Where(l => l.Length > 0).Should().BeEquivalentTo(
            [.. MappedBefore, "1=0x2000", .. isDcf ? ["ParameterValue=536870928"] : Array.Empty<string>(),
                Stamp(before, "ModificationDate="), Stamp(before, "ModificationTime=")]);
        added.Where(l => l.Length > 0).Should().BeEquivalentTo(
            [.. MappedAfter, "1=0x2100", .. isDcf ? ["ParameterValue=553648144"] : Array.Empty<string>(), DateLine, TimeLine]);
    }

    [Theory]
    [InlineData("lf.eds")]
    [InlineData("lf.dcf")]
    public async Task A_member_of_a_DEFSTRUCT_is_saved_with_the_new_index_of_its_DEFTYPE(string name)
    {
        (DeviceDocument opened, _) = await OpenText(name, await TextWithMappings(name));
        CanOpenObject structure = ObjectStructure.CreateObject(0x60, "Sample", CanOpenObjectType.DefStruct, 0);
        ObjectStructure.AddObject(opened, ObjectStructure.CreateObject(0x40, "Angle", CanOpenObjectType.DefType, CanOpenDataType.Unsigned8)).Apply();
        ObjectStructure.AddObject(opened, structure).Apply();
        ObjectStructure.AddSubObject(opened, structure, "Position", 0x40).Apply();
        bool isDcf = opened.Configuration is not null;
        structure.SubObjects[1].ParameterValue = isDcf ? "64" : null;
        string before = await SaveAndReadBack(opened, name);

        ObjectStructure.MoveObject(opened, 0x40, 0x41).Apply();
        string after = await SaveAndReadBack(opened, name);

        (List<string> removed, List<string> added) = Differences(WithoutSectionsOf(before, "40"), WithoutSectionsOf(after, "41"));
        removed.Should().Contain("DefaultValue=0x0040").And.NotContain("DefaultValue=0x0041");
        added.Should().Contain("DefaultValue=0x0041");
        (removed.Contains("ParameterValue=64"), added.Contains("ParameterValue=65")).Should().Be((isDcf, isDcf));
    }

    [Theory]
    [InlineData("lf.eds")]
    [InlineData("lf.dcf")]
    [InlineData("crlf.xdd")]
    [InlineData("crlf.xdc")]
    public async Task A_data_type_is_saved_with_the_new_index_of_its_DEFTYPE(string name)
    {
        string path = Path.Join(_directory, name);
        File.Copy(RoundTripCorpus.Get(name).Path, path);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        ObjectStructure.AddObject(opened, ObjectStructure.CreateObject(0x40, "Angle", CanOpenObjectType.DefType, CanOpenDataType.Unsigned8)).Apply();
        ObjectStructure.AddObject(opened, ObjectStructure.CreateObject(0x2F00, "Position", CanOpenObjectType.Var, 0x40)).Apply();
        CanOpenObject record = ObjectStructure.CreateObject(0x2F01, "Positions", CanOpenObjectType.Record, 0);
        ObjectStructure.AddObject(opened, record).Apply();
        ObjectStructure.AddSubObject(opened, record, "First", 0x40).Apply();
        await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);
        opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

        ObjectStructure.MoveObject(opened, 0x40, 0x41).Apply();
        await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        DeviceDocument saved = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        saved.ObjectDictionary.Objects[0x2F00].DataType.Should().Be(0x41);
        saved.ObjectDictionary.Objects[0x2F01].SubObjects[1].DataType.Should().Be(0x41);
        ObjectReferences.To(saved, 0x40, null).Should().BeEmpty();
    }

    [Fact]
    public async Task A_compact_object_stays_compact_when_its_data_type_follows()
    {
        const string sections = "[40]\nParameterName=Angle\nObjectType=0x5\nDataType=0x0007\nAccessType=ro\nPDOMapping=0\n\n"
            + "[2F00]\nParameterName=Compact\nObjectType=0x8\nDataType=0x0040\nAccessType=rw\nPDOMapping=0\nCompactSubObj=3\n\n";
        string text = await File.ReadAllTextAsync(RoundTripCorpus.Get("lf.eds").Path, TestContext.Current.CancellationToken);
        (DeviceDocument opened, string before) = await OpenText(
            "lf.eds", text.Replace("SupportedObjects=1\n1=0x2000", "SupportedObjects=3\n1=0x2000\n2=0x2F00\n3=0x40", StringComparison.Ordinal) + "\n" + sections);
        opened.ObjectDictionary.Objects.Should().ContainKeys((ushort)0x40, (ushort)0x2F00);

        ObjectStructure.MoveObject(opened, 0x40, 0x41).Apply();
        string after = await SaveAndReadBack(opened, "lf.eds");

        (List<string> removed, List<string> added) = Differences(WithoutSectionsOf(before, "40"), WithoutSectionsOf(after, "41"));
        removed.Should().Contain("DataType=0x0040");
        added.Should().Contain("DataType=0x41").And.NotContain(l => l.Contains("2F00sub", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("lf.eds")]
    [InlineData("lf.dcf")]
    public async Task Taking_a_move_with_references_back_saves_nothing(string name)
    {
        (DeviceDocument opened, _) = await OpenText(name, await TextWithMappings(name));
        byte[] before = await File.ReadAllBytesAsync(opened.FilePath!, TestContext.Current.CancellationToken);
        StructureChange change = ObjectStructure.MoveObject(opened, 0x2000, 0x2100);

        change.Apply();
        change.Revert();
        await _service.SaveAsync(opened, opened.FilePath!, TestContext.Current.CancellationToken);

        (await File.ReadAllBytesAsync(opened.FilePath!, TestContext.Current.CancellationToken)).Should().Equal(before);
    }

    [Fact]
    public async Task References_follow_again_after_a_save_and_go_back_after_an_undo()
    {
        (DeviceDocument opened, string before) = await OpenText("lf.dcf", await TextWithMappings("lf.dcf"));
        StructureChange first = ObjectStructure.MoveObject(opened, 0x2000, 0x2100);
        first.Apply();
        await SaveAndReadBack(opened, "lf.dcf");

        StructureChange second = ObjectStructure.MoveObject(opened, 0x2100, 0x2200);
        second.Apply();
        string moved = await SaveAndReadBack(opened, "lf.dcf");

        second.ReferencesFollowed.Should().Be(3);
        SplitLines(moved).Should().Contain(["1=0x2200", "DefaultValue=0x22000010", "2=8192"]);

        second.Revert();
        first.Revert();
        string back = await SaveAndReadBack(opened, "lf.dcf");

        SplitLines(WithoutSectionsOf(back, "2000")).Should().Contain(MappedBefore).And.Contain("ParameterValue=536870928");
        SectionLines(back, "1A00").Should().BeEquivalentTo(SectionLines(before, "1A00"));
        SectionLines(back, "1017ObjectLinks").Should().BeEquivalentTo(SectionLines(before, "1017ObjectLinks"));
    }

    // A link section the model does not hold entry by entry cannot be written with a changed link:
    // UpdateString refuses it. It is left as it is, and the file can still be saved.
    [Theory]
    [InlineData("ObjectLinks=3\n1=0x2000\n3=0x6000")]
    [InlineData("ObjectLinks=2\n1=0x2000\n2=6000h")]
    public async Task Links_of_a_section_the_model_does_not_hold_whole_stay_and_the_file_is_saved(string links)
    {
        string text = Lf().Replace("[2000]\n", $"[1017ObjectLinks]\n{links}\n\n[2000]\n", StringComparison.Ordinal);
        (DeviceDocument opened, _) = await OpenText("lf.eds", text);
        StructureChange change = ObjectStructure.MoveObject(opened, 0x2000, 0x2100);
        change.Apply();

        string after = await SaveAndReadBack(opened, "lf.eds");

        change.ReferencesFollowed.Should().Be(0);
        after.Should().Contain($"[1017ObjectLinks]\n{links}\n");
    }

    [Fact]
    public async Task A_configured_value_of_a_compact_mapping_follows_in_its_section()
    {
        string text = (await File.ReadAllTextAsync(RoundTripCorpus.Get("lf.dcf").Path, TestContext.Current.CancellationToken))
            .Replace("3=0x6040\n", "3=0x6040\n4=0x1A00\n", StringComparison.Ordinal)
            .Replace("SupportedObjects=3\n1=0x1017", "SupportedObjects=4\n1=0x1017", StringComparison.Ordinal)
            + "\n[1A00]\nParameterName=Map\nObjectType=0x8\nDataType=0x0007\nAccessType=rw\nDefaultValue=0x20000010\nCompactSubObj=2\n"
            + "\n[1A00Value]\nNrOfEntries=1\n2=0x20000010\n";
        (DeviceDocument opened, string before) = await OpenText("compact.dcf", text);
        StructureChange change = ObjectStructure.MoveObject(opened, 0x2000, 0x2100);
        change.Apply();

        string after = await SaveAndReadBack(opened, "compact.dcf");

        change.ReferencesFollowed.Should().Be(1);
        SectionLines(before, "1A00Value").Should().Contain("2=0x20000010");
        SectionLines(after, "1A00Value").Should().Contain("2=0x21000010");
        SectionLines(after, "1A00]").Should().Contain("DefaultValue=0x20000010");
    }

    private static async Task<string> TextWithMappings(string name)
        => (await File.ReadAllTextAsync(RoundTripCorpus.Get(name).Path, TestContext.Current.CancellationToken))
            .Replace("3=0x6040\n", "3=0x6040\n4=0x1600\n5=0x1A00\n", StringComparison.Ordinal)
            .Replace("SupportedObjects=3\n1=0x1017", "SupportedObjects=5\n1=0x1017", StringComparison.Ordinal)
            + "\n" + Mappings.Replace(
                "{configured}",
                name.EndsWith("dcf", StringComparison.Ordinal) ? "ParameterValue=536870928\n" : string.Empty,
                StringComparison.Ordinal);
}

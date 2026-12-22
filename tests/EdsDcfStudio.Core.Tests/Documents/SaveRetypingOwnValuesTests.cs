using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>
/// An ARRAY or RECORD whose own section states keys that its object type does not write: what is
/// offered for it can be saved, whatever is chosen.
/// </summary>
public sealed class SaveRetypingOwnValuesTests : IDisposable
{
    private const ushort Index = 0x2100;

    private static readonly string[] Lines =
    [
        "", "AccessType=ro", "DataType=0x0006", "PDOMapping=1",
        "DefaultValue=5", "LowLimit=1", "HighLimit=9", "DefaultValue=", "LowLimit=", "HighLimit=",
    ];

    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
    private readonly DeviceDocumentService _service = new();

    public SaveRetypingOwnValuesTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    public static TheoryData<string> Names() => new("lf.eds", "crlf.eds", "lf.dcf", "crlf.dcf");

    [Theory]
    [MemberData(nameof(Names))]
    public async Task Every_offered_change_of_the_object_type_can_be_saved_and_the_next_one_too(string name)
    {
        foreach (string text in Shapes())
        {
            DeviceDocument document = await Open(name, text);
            foreach (byte first in Offered(document))
            {
                foreach (byte second in await SecondChoices(name, text, first))
                {
                    DeviceDocument opened = await Open(name, text);
                    ObjectRetyping.ChangeObjectType(opened, Index, first).Apply();
                    DeviceDocument saved = await Save(opened);
                    ObjectRetyping.ChangeObjectType(saved, Index, second).Apply();
                    await Save(saved);

                    // Both changes before one save, as after two edits.
                    DeviceDocument unsaved = await Open(name, text);
                    ObjectRetyping.ChangeObjectType(unsaved, Index, first).Apply();
                    ObjectRetyping.ChangeObjectType(unsaved, Index, second).Apply();
                    await Save(unsaved);
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task Undo_after_a_save_of_a_changed_object_type_can_be_saved(string name)
    {
        foreach (string text in Shapes())
        {
            foreach (byte choice in Offered(await Open(name, text)))
            {
                DeviceDocument opened = await Open(name, text);
                StructureChange change = ObjectRetyping.ChangeObjectType(opened, Index, choice);
                change.Apply();
                DeviceDocument saved = await Save(opened);
                change.Revert();
                await Save(saved);
            }
        }
    }

    [Theory]
    [InlineData("lf.eds", "DefaultValue=5")]
    [InlineData("lf.eds", "LowLimit=1")]
    [InlineData("lf.eds", "HighLimit=9")]
    [InlineData("lf.dcf", "DefaultValue=5")]
    [InlineData("lf.dcf", "LowLimit=1")]
    [InlineData("lf.dcf", "HighLimit=9")]
    public async Task A_value_of_its_own_withholds_VAR_and_says_so(string name, string line)
    {
        foreach (byte type in new[] { CanOpenObjectType.Array, CanOpenObjectType.Record })
        {
            foreach (bool element in new[] { false, true })
            {
                DeviceDocument document = await Open(name, Sections(type, line, element));
                CanOpenObject target = document.ObjectDictionary.Objects[Index];

                ObjectRetyping.ObjectTypeChoices(document, target).Should().Equal(CanOpenObjectType.Array, CanOpenObjectType.Record);
                ObjectRetyping.IsVarWithheld(target).Should().BeTrue();
                FluentActions.Invoking(() => ObjectRetyping.ChangeObjectType(document, Index, CanOpenObjectType.Var))
                    .Should().Throw<InvalidOperationException>();
            }
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("DefaultValue=")]
    [InlineData("AccessType=ro")]
    [InlineData("DataType=0x0006")]
    [InlineData("PDOMapping=1")]
    public async Task Other_lines_of_its_own_do_not_withhold_VAR(string line)
    {
        DeviceDocument document = await Open("lf.eds", Sections(CanOpenObjectType.Array, line, element: true));

        Offered(document).Should().Contain(CanOpenObjectType.Var);
        ObjectRetyping.IsVarWithheld(document.ObjectDictionary.Objects[Index]).Should().BeFalse();
    }

    // Why VAR is withheld; when this fails the library removes the line, and the rule can go.
    [Theory]
    [InlineData("lf.eds")]
    [InlineData("lf.dcf")]
    public async Task UpdateString_does_not_take_a_limit_of_an_ARRAY_out(string name)
    {
        DeviceDocument opened = await Open(name, Sections(CanOpenObjectType.Array, "LowLimit=1", element: false));
        CanOpenObject variable = ObjectCopy.To(opened.ObjectDictionary.Objects[Index], Index);
        variable.ObjectType = CanOpenObjectType.Var;
        variable.DataType = CanOpenDataType.Unsigned32;
        variable.LowLimit = null;
        variable.SubNumber = null;
        variable.SubObjects.Clear();
        opened.ObjectDictionary.Objects[Index] = variable;

        await FluentActions.Invoking(() => Save(opened)).Should().ThrowAsync<DeviceDocumentException>();
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task The_element_type_of_an_ARRAY_with_a_DataType_of_its_own_is_not_offered(string name)
    {
        DeviceDocument document = await Open(name, Sections(CanOpenObjectType.Array, "DataType=0x0007", element: true));
        CanOpenObject target = document.ObjectDictionary.Objects[Index];

        ObjectRetyping.DataTypeChoices(target, null).Should().BeEmpty();
        FluentActions.Invoking(() => ObjectRetyping.ChangeDataType(document, Index, null, CanOpenDataType.Integer16))
            .Should().Throw<InvalidOperationException>();
    }

    // Why it is not offered; when this fails the library writes the line, and the rule can go.
    [Theory]
    [InlineData("lf.eds")]
    [InlineData("lf.dcf")]
    public async Task UpdateString_does_not_write_the_DataType_of_an_ARRAY(string name)
    {
        DeviceDocument opened = await Open(name, Sections(CanOpenObjectType.Array, "DataType=0x0007", element: true));
        CanOpenObject target = opened.ObjectDictionary.Objects[Index];
        target.DataType = CanOpenDataType.Integer16;
        target.SubObjects[1].DataType = CanOpenDataType.Integer16;

        DeviceDocument saved = await Save(opened);

        CanOpenObject read = (await _service.OpenAsync(saved.FilePath!, TestContext.Current.CancellationToken))
            .ObjectDictionary.Objects[Index];
        read.DataType.Should().Be(CanOpenDataType.Unsigned32);
        read.SubObjects[1].DataType.Should().Be(CanOpenDataType.Integer16);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task An_index_whose_object_left_values_in_the_file_is_taken_only_after_a_save(string name)
    {
        DeviceDocument opened = await Open(name, Sections(CanOpenObjectType.Array, "LowLimit=1", element: true));
        ObjectStructure.RemoveObject(opened, Index).Apply();

        StructureInput.CheckIndex("2100", opened).Problem.Should().Be(IndexProblem.KeepsValues);

        DeviceDocument saved = await Save(opened);
        StructureInput.CheckIndex("2100", saved).Problem.Should().Be(IndexProblem.None);
        ObjectStructure.AddObject(saved, ObjectStructure.CreateObject(Index, "New", CanOpenObjectType.Var, CanOpenDataType.Unsigned8)).Apply();
        await Save(saved);
    }

    [Theory]
    [InlineData("lf.eds")]
    [InlineData("lf.dcf")]
    public async Task An_index_an_object_without_such_values_left_is_free_at_once(string name)
    {
        DeviceDocument opened = await Open(name, Sections(CanOpenObjectType.Array, "", element: true));
        ObjectStructure.MoveObject(opened, Index, 0x2101).Apply();

        StructureInput.CheckIndex("2100", opened).Problem.Should().Be(IndexProblem.None);
        ObjectStructure.AddObject(opened, ObjectStructure.CreateObject(Index, "New", CanOpenObjectType.Var, CanOpenDataType.Unsigned8)).Apply();
        await Save(opened);
    }

    // Duplicate, move, remove and the changes of sub-objects write or keep the section as it has to be.
    [Theory]
    [MemberData(nameof(Names))]
    public async Task The_structure_changes_of_such_an_object_can_be_saved(string name)
    {
        Func<DeviceDocument, CanOpenObject, StructureChange>[] changes =
        [
            (d, o) => ObjectStructure.AddObject(d, ObjectCopy.To(o, 0x2101)),
            (d, _) => ObjectStructure.MoveObject(d, Index, 0x2101),
            (d, _) => ObjectStructure.RemoveObject(d, Index),
            (d, o) => ObjectStructure.AddSubObject(d, o, "Second", CanOpenDataType.Unsigned32),
            (d, o) => ObjectStructure.DuplicateSubObject(d, o, 1),
            (d, o) => ObjectStructure.MoveSubObject(d, o, 1, 3),
            (d, o) => ObjectStructure.RemoveSubObject(d, o, 1),
        ];
        string text = Sections(CanOpenObjectType.Array, "DefaultValue=5\nLowLimit=1\nHighLimit=9", element: true);
        foreach (Func<DeviceDocument, CanOpenObject, StructureChange> change in changes)
        {
            DeviceDocument opened = await Open(name, text);
            change(opened, opened.ObjectDictionary.Objects[Index]).Apply();
            await Save(opened);
        }
    }

    private static IEnumerable<string> Shapes()
        => from type in new[] { CanOpenObjectType.Array, CanOpenObjectType.Record }
           from line in Lines
           from element in new[] { false, true }
           select Sections(type, line, element);

    private static string Sections(byte type, string line, bool element)
    {
        string subNumber = element ? "2" : "1";
        string highest = element ? "1" : "0";
        string sections = $"[2100]\nParameterName=Own\nObjectType=0x{type:X}\nSubNumber={subNumber}\n{line}\n\n"
            + $"[2100sub0]\nParameterName=Count\nObjectType=0x7\nDataType=0x0005\nAccessType=ro\nDefaultValue={highest}\nPDOMapping=0\n";
        return element
            ? sections + "\n[2100sub1]\nParameterName=One\nObjectType=0x7\nDataType=0x0007\nAccessType=rw\nPDOMapping=0\n"
            : sections;
    }

    private static IReadOnlyList<byte> Offered(DeviceDocument document)
    {
        CanOpenObject target = document.ObjectDictionary.Objects[Index];
        return [.. ObjectRetyping.ObjectTypeChoices(document, target).Where(t => t != target.ObjectType)];
    }

    private async Task<IReadOnlyList<byte>> SecondChoices(string name, string text, byte first)
    {
        DeviceDocument document = await Open(name, text);
        ObjectRetyping.ChangeObjectType(document, Index, first).Apply();
        return Offered(document);
    }

    // The corpus file with the sections added as object 2100h.
    private async Task<DeviceDocument> Open(string name, string sections)
    {
        CorpusFile corpus = RoundTripCorpus.Get(name);
        string original = await File.ReadAllTextAsync(corpus.Path, TestContext.Current.CancellationToken);
        string newLine = original.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string listed = original.Replace($"SupportedObjects=1{newLine}1=0x2000", $"SupportedObjects=2{newLine}1=0x2000{newLine}2=0x2100", StringComparison.Ordinal);
        listed.Should().NotBe(original);

        string path = Path.Join(_directory, name);
        await File.WriteAllTextAsync(path, listed + newLine + sections.Replace("\n", newLine, StringComparison.Ordinal), TestContext.Current.CancellationToken);
        return await _service.OpenAsync(path, TestContext.Current.CancellationToken);
    }

    private Task<DeviceDocument> Save(DeviceDocument document)
        => _service.SaveAsync(document, document.FilePath!, TestContext.Current.CancellationToken);
}

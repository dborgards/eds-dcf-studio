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
        foreach (string text in Shapes().Concat(OtherShapes()))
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
        foreach (string text in Shapes().Concat(OtherShapes()))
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
    public async Task A_value_of_its_own_goes_from_the_file_when_the_object_becomes_a_VAR(string name, string line)
    {
        foreach (byte type in new[] { CanOpenObjectType.Array, CanOpenObjectType.Record })
        {
            foreach (bool element in new[] { false, true })
            {
                DeviceDocument document = await Open(name, Sections(type, line, element));
                ObjectRetyping.ChangeObjectType(document, Index, CanOpenObjectType.Var).Apply();

                DeviceDocument saved = await Save(document);

                saved.SourceText.Should().NotContain(line + "\n").And.NotContain("[2100sub");
                CanOpenObject read = (await _service.OpenAsync(saved.FilePath!, TestContext.Current.CancellationToken))
                    .ObjectDictionary.Objects[Index];
                read.ObjectType.Should().Be(CanOpenObjectType.Var);
                read.DefaultValue.Should().BeNullOrEmpty();
                read.LowLimit.Should().BeNullOrEmpty();
                read.HighLimit.Should().BeNullOrEmpty();
                read.DataType.Should().Be(element ? CanOpenDataType.Unsigned32 : saved.ObjectDictionary.Objects[Index].DataType);
            }
        }
    }

    // An ARRAY does not write these keys: what was taken out with the VAR is not put back.
    [Theory]
    [InlineData("lf.eds")]
    [InlineData("lf.dcf")]
    public async Task Undo_after_a_save_as_VAR_keeps_the_values_of_the_ARRAY_in_the_model_only(string name)
    {
        DeviceDocument opened = await Open(name, Sections(CanOpenObjectType.Array, "DefaultValue=5\nLowLimit=1\nHighLimit=9", element: true));
        StructureChange change = ObjectRetyping.ChangeObjectType(opened, Index, CanOpenObjectType.Var);
        change.Apply();
        DeviceDocument saved = await Save(opened);
        change.Revert();

        DeviceDocument undone = await Save(saved);

        CanOpenObject held = undone.ObjectDictionary.Objects[Index];
        (held.DefaultValue, held.LowLimit, held.HighLimit).Should().Be(("5", "1", "9"));
        CanOpenObject read = (await _service.OpenAsync(undone.FilePath!, TestContext.Current.CancellationToken))
            .ObjectDictionary.Objects[Index];
        read.ObjectType.Should().Be(CanOpenObjectType.Array);
        read.SubObjects.Keys.Should().Equal((byte)0, (byte)1);
        read.DefaultValue.Should().BeNullOrEmpty();
        read.LowLimit.Should().BeNullOrEmpty();
        read.HighLimit.Should().BeNullOrEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("DefaultValue=")]
    [InlineData("LowLimit=1")]
    [InlineData("AccessType=ro")]
    [InlineData("DataType=0x0006")]
    [InlineData("PDOMapping=1")]
    public async Task No_line_of_its_own_withholds_VAR(string line)
    {
        DeviceDocument document = await Open("lf.eds", Sections(CanOpenObjectType.Array, line, element: true));

        Offered(document).Should().Contain(CanOpenObjectType.Var);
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

    // A VAR writes all three keys and a DOMAIN the default value, so a save replaces or removes the
    // old lines; where neither the old nor the new type writes a key, its line would stay.
    [Theory]
    [InlineData("LowLimit=1", CanOpenObjectType.Var, IndexProblem.None)]
    [InlineData("LowLimit=1", CanOpenObjectType.Array, IndexProblem.KeepsValues)]
    [InlineData("LowLimit=1", CanOpenObjectType.Record, IndexProblem.KeepsValues)]
    [InlineData("LowLimit=1", CanOpenObjectType.Domain, IndexProblem.KeepsValues)]
    [InlineData("HighLimit=9", CanOpenObjectType.Array, IndexProblem.KeepsValues)]
    [InlineData("DefaultValue=5", CanOpenObjectType.Array, IndexProblem.KeepsValues)]
    [InlineData("DefaultValue=5", CanOpenObjectType.Domain, IndexProblem.None)]
    [InlineData("", CanOpenObjectType.Array, IndexProblem.None)]
    public async Task An_index_whose_object_left_values_in_the_file_is_refused_to_a_type_that_would_inherit_them(
        string line, byte objectType, IndexProblem expected)
    {
        DeviceDocument opened = await Open("lf.eds", Sections(CanOpenObjectType.Array, line, element: true));
        ObjectStructure.RemoveObject(opened, Index).Apply();

        StructureInput.CheckIndex("2100", opened, objectType).Problem.Should().Be(expected);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task Such_an_index_takes_a_VAR_at_once_and_an_ARRAY_after_a_save(string name)
    {
        const string Values = "DefaultValue=5\nLowLimit=1\nHighLimit=9";
        foreach (byte type in new[] { CanOpenObjectType.Var, CanOpenObjectType.Array })
        {
            DeviceDocument opened = await Open(name, Sections(CanOpenObjectType.Array, Values, element: true));
            ObjectStructure.RemoveObject(opened, Index).Apply();
            if (type == CanOpenObjectType.Array)
            {
                opened = await Save(opened);
            }

            StructureInput.CheckIndex("2100", opened, type).Problem.Should().Be(IndexProblem.None);
            ObjectStructure.AddObject(opened, ObjectStructure.CreateObject(Index, "New", type, CanOpenDataType.Unsigned8)).Apply();
            DeviceDocument saved = await Save(opened);

            CanOpenObject read = (await _service.OpenAsync(saved.FilePath!, TestContext.Current.CancellationToken))
                .ObjectDictionary.Objects[Index];
            read.DefaultValue.Should().BeNullOrEmpty();
            read.LowLimit.Should().BeNullOrEmpty();
            read.HighLimit.Should().BeNullOrEmpty();
        }
    }

    // Why the index is refused; when this fails the library removes the line, and the rule can go.
    [Theory]
    [InlineData("lf.eds")]
    [InlineData("lf.dcf")]
    public async Task UpdateString_leaves_a_limit_to_a_new_ARRAY_at_the_index(string name)
    {
        DeviceDocument opened = await Open(name, Sections(CanOpenObjectType.Array, "LowLimit=1", element: true));
        ObjectStructure.RemoveObject(opened, Index).Apply();
        ObjectStructure.AddObject(opened, ObjectStructure.CreateObject(Index, "New", CanOpenObjectType.Array, CanOpenDataType.Unsigned8)).Apply();

        DeviceDocument saved = await Save(opened);

        (await _service.OpenAsync(saved.FilePath!, TestContext.Current.CancellationToken))
            .ObjectDictionary.Objects[Index].LowLimit.Should().Be("1");
    }

    [Theory]
    [InlineData("lf.eds")]
    [InlineData("lf.dcf")]
    public async Task An_index_an_object_without_such_values_left_is_free_at_once(string name)
    {
        DeviceDocument opened = await Open(name, Sections(CanOpenObjectType.Array, "", element: true));
        ObjectStructure.MoveObject(opened, Index, 0x2101).Apply();

        StructureInput.CheckIndex("2100", opened, CanOpenObjectType.Array).Problem.Should().Be(IndexProblem.None);
        ObjectStructure.AddObject(opened, ObjectStructure.CreateObject(Index, "New", CanOpenObjectType.Array, CanOpenDataType.Unsigned8)).Apply();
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

    // What the shapes above lack: several elements, a VAR and a DOMAIN, with and without the keys that have a default.
    private static string[] OtherShapes() =>
    [
        Sections(CanOpenObjectType.Record, string.Empty, element: true)
            + "\n[2100sub4]\nParameterName=Four\nObjectType=0x7\nDataType=0x0005\nAccessType=ro\nDefaultValue=4\nPDOMapping=1\n",
        "[2100]\nParameterName=Own\nObjectType=0x7\nDataType=0x0007\nAccessType=rww\nDefaultValue=5\nLowLimit=1\nHighLimit=9\nPDOMapping=1\n",
        "[2100]\nParameterName=Own\nDataType=0x0007\n",
        "[2100]\nParameterName=Own\nObjectType=0x2\nDataType=0x000F\nAccessType=const\nDefaultValue=5\n",
        "[2100]\nParameterName=Own\nObjectType=0x2\n",
    ];

    [Theory]
    [MemberData(nameof(Names))]
    public async Task What_a_change_of_the_object_type_makes_is_read_back_from_the_file(string name)
    {
        foreach (string text in OtherShapes())
        {
            foreach (byte choice in Offered(await Open(name, text)))
            {
                DeviceDocument opened = await Open(name, text);
                ObjectRetyping.ChangeObjectType(opened, Index, choice).Apply();

                DeviceDocument saved = await Save(opened);

                CanOpenObject read = (await _service.OpenAsync(saved.FilePath!, TestContext.Current.CancellationToken)).ObjectDictionary.Objects[Index];
                CanOpenObject made = saved.ObjectDictionary.Objects[Index];
                Said(read).Should().Be(Said(made), "of {0} as {1}", text, choice);
                read.SubObjects.Should().HaveCount(made.SubObjects.Count);
            }
        }

        static string Said(CanOpenObject o)
            => $"{o.ObjectType} {o.DataType} {o.AccessType} [{o.DefaultValue}] [{o.LowLimit}] [{o.HighLimit}] {o.PdoMapping} {o.SubNumber}";
    }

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

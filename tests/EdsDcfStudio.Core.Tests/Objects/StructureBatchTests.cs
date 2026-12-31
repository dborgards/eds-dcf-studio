using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

/// <summary>Removing, copying and moving several objects or sub-objects in one step.</summary>
public sealed class StructureBatchTests
{
    // 0x1000, 0x1001 and 0x1018 (sub 0 to 2) are mandatory; 0x1017, 0x6000 and 0x6040 are optional;
    // 0x2000 is the manufacturer's.
    private static async Task<DeviceDocument> Open(string file = "roundtrip/lf.eds")
        => await new DeviceDocumentService().OpenAsync(TestFiles.PathOf(file), TestContext.Current.CancellationToken);

    private static EntryAddress At(int index, byte? sub = null) => new((ushort)index, sub);

    private static CanOpenObject Add(DeviceDocument document, ushort index, byte type = CanOpenObjectType.Var, int subObjects = 0)
    {
        CanOpenObject added = ObjectStructure.CreateObject(index, $"Object {index:X4}", type, CanOpenDataType.Unsigned32);
        ObjectStructure.AddObject(document, added).Apply();
        for (int i = 1; i <= subObjects; i++)
        {
            ObjectStructure.AddSubObject(document, added, $"Element {i}", CanOpenDataType.Unsigned32).Apply();
        }

        return added;
    }

    // Everything a structure change touches, so that a revert can be compared exactly.
    private static string State(DeviceDocument document)
    {
        ObjectDictionary dictionary = document.ObjectDictionary;
        IEnumerable<string> objects = dictionary.Objects.OrderBy(o => o.Key).Select(o =>
            $"{o.Key:X4} {o.Value.ParameterName} {o.Value.SubNumber} "
            + string.Join(",", o.Value.SubObjects.OrderBy(s => s.Key).Select(s => $"{s.Key:X2}={s.Value.ParameterName}/{s.Value.DefaultValue}")));
        IEnumerable<string> lists = new[] { dictionary.MandatoryObjects, dictionary.OptionalObjects, dictionary.ManufacturerObjects }
            .Select(l => string.Join(",", l.Select(i => i.ToString("X4"))));
        return string.Join("\n", objects.Concat(lists));
    }

    private static void MakeAndTakeBack(DeviceDocument document, StructureBatchChange change, string before, Action made)
    {
        State(document).Should().Be(before, "preparing a change leaves the document as it is");
        change.Apply();
        made();
        string after = State(document);
        change.Revert();
        State(document).Should().Be(before);
        change.Apply();
        State(document).Should().Be(after);
    }

    [Fact]
    public async Task Objects_and_sub_objects_are_removed_together_and_a_sub_object_goes_with_its_object()
    {
        DeviceDocument document = await Open();
        Add(document, 0x2100, CanOpenObjectType.Array, 3);
        IReadOnlyList<EntryAddress> removable = StructureBatch.Removable(
            document, [At(0x6000), At(0x2100, 3), At(0x2100, 0), At(0x2100, 1), At(0x1018, 1), At(0x1018)]);

        removable.Should().Equal(At(0x1018), At(0x2100, 1), At(0x2100, 3), At(0x6000));

        string before = State(document);
        int trials = document.Trials;
        StructureBatchChange change = StructureBatch.Remove(document, removable);
        document.Trials.Should().Be(trials + 1, "a check on another thread must not trust what it read meanwhile");
        change.Placed.Should().BeEmpty();
        change.Indexes.Should().BeEquivalentTo([0x1018, 0x2100, 0x6000]);
        MakeAndTakeBack(document, change, before, () =>
        {
            document.ObjectDictionary.Objects.Keys.Should().NotContain([(ushort)0x1018, (ushort)0x6000]);
            CanOpenObject array = document.ObjectDictionary.Objects[0x2100];
            array.SubObjects.Keys.Should().BeEquivalentTo([(byte)0, (byte)2]);
            array.SubNumber.Should().Be(2);
            array.SubObjects[0].DefaultValue.Should().Be("2");
        });
    }

    [Fact]
    public async Task Copied_objects_keep_their_distance()
    {
        DeviceDocument document = await Open();
        Add(document, 0x2005, CanOpenObjectType.Array, 2);
        IReadOnlyList<EntryAddress> objects = StructureBatch.Duplicable(document, [At(0x2005), At(0x2005, 1), At(0x2000)]);
        objects.Should().Equal(At(0x2000), At(0x2005));

        StructureBatch.CheckIndexes("0x2100", document, objects, moves: false).Should().Be((IndexProblem.None, 0x2100, CanOpenObjectType.Var));
        string before = State(document);
        StructureBatchChange change = StructureBatch.DuplicateObjects(document, objects, 0x2100);

        change.Placed.Should().Equal((At(0x2000), At(0x2100)), (At(0x2005), At(0x2105)));
        MakeAndTakeBack(document, change, before, () =>
        {
            document.ObjectDictionary.Objects.Keys.Should().Contain([(ushort)0x2000, (ushort)0x2005, (ushort)0x2100, (ushort)0x2105]);
            document.ObjectDictionary.Objects[0x2105].SubObjects.Should().HaveCount(3);
        });
    }

    [Fact]
    public async Task Copied_sub_objects_go_to_the_next_free_sub_indices_of_their_objects()
    {
        DeviceDocument document = await Open();
        Add(document, 0x2100, CanOpenObjectType.Array, 3);
        Add(document, 0x2200, CanOpenObjectType.Record, 1);
        IReadOnlyList<EntryAddress> entries = StructureBatch.Duplicable(document, [At(0x2100, 0), At(0x2100, 1), At(0x2100, 2), At(0x2200, 1)]);
        entries.Should().Equal(At(0x2100, 1), At(0x2100, 2), At(0x2200, 1));

        string before = State(document);
        StructureBatchChange change = StructureBatch.DuplicateSubObjects(document, entries);

        change.Placed.Should().Equal((At(0x2100, 1), At(0x2100, 4)), (At(0x2100, 2), At(0x2100, 5)), (At(0x2200, 1), At(0x2200, 2)));
        MakeAndTakeBack(document, change, before, () => document.ObjectDictionary.Objects[0x2100].SubObjects[5].ParameterName.Should().Be("Element 2"));
    }

    [Fact]
    public async Task Sub_objects_of_an_object_without_room_for_all_are_not_copied()
    {
        DeviceDocument document = await Open();
        Add(document, 0x2100, CanOpenObjectType.Array, 0xFD);

        StructureBatch.Duplicable(document, [At(0x2100, 1), At(0x2100, 2)]).Should().BeEmpty();
        StructureBatch.Duplicable(document, [At(0x2100, 1)]).Should().HaveCount(1);
    }

    [Fact]
    public async Task Objects_and_sub_objects_are_neither_copied_nor_moved_together()
    {
        DeviceDocument document = await Open();
        Add(document, 0x2100, CanOpenObjectType.Array, 2);
        Add(document, 0x2200, CanOpenObjectType.Array, 2);

        StructureBatch.Duplicable(document, [At(0x2000), At(0x2100, 1)]).Should().BeEmpty();
        StructureBatch.Movable(document, [At(0x2000), At(0x2100, 1)]).Should().BeEmpty();
        StructureBatch.Movable(document, [At(0x2100, 1), At(0x2200, 1)]).Should().BeEmpty("sub-objects move within one object");
        StructureBatch.Movable(document, []).Should().BeEmpty();
        StructureBatch.Duplicable(document, []).Should().BeEmpty();
        StructureBatch.Movable(document, [At(0x1000), At(0x1018), At(0x2000)]).Should().Equal(At(0x2000));
        StructureBatch.Movable(document, [At(0x2100, 0), At(0x2100, 2)]).Should().Equal(At(0x2100, 2));
    }

    [Theory]
    [InlineData(0x2001)]
    [InlineData(0x1FFF)]
    [InlineData(0x3000)]
    public async Task Objects_move_into_the_places_of_one_another_and_references_follow(int first)
    {
        DeviceDocument document = await Open();
        Add(document, 0x2001);
        Add(document, 0x2002);
        CanOpenObject mapping = Add(document, 0x1A00, CanOpenObjectType.Record, 3);
        mapping.SubObjects[1].DefaultValue = "0x20000010";
        mapping.SubObjects[2].DefaultValue = "0x20010020";
        mapping.SubObjects[3].DefaultValue = "0x20020020";
        EntryAddress[] objects = [At(0x2000), At(0x2001), At(0x2002)];
        StructureBatch.CheckIndexes($"{first:X}", document, objects, moves: true).Should().Be((IndexProblem.None, first, CanOpenObjectType.Var));

        string before = State(document);
        StructureBatchChange change = StructureBatch.MoveObjects(document, objects, first);

        change.ReferencesFollowed.Should().Be(3);
        change.Placed.Should().Equal(objects.Select((o, i) => (o, At(first + i))));
        MakeAndTakeBack(document, change, before, () =>
        {
            document.ObjectDictionary.Objects[(ushort)(first + 2)].ParameterName.Should().Be("Object 2002");
            mapping.SubObjects.Values.Skip(1).Select(s => s.DefaultValue)
                .Should().Equal($"0x{first:X4}0010", $"0x{first + 1:X4}0020", $"0x{first + 2:X4}0020");
        });
    }

    [Theory]
    [InlineData(0x1600, 0x1500, "0x20000010")]
    [InlineData(0x1B80, 0x1C80, "0x20000010")]
    [InlineData(0x1500, 0x1600, "0x21000010")]
    [InlineData(0x1C80, 0x1B80, "0x1F000010")]
    [InlineData(0x1A00, 0x1A10, "0x20100010")]
    [InlineData(0x1A10, 0x1A00, "0x1FF00010")]
    public async Task The_entries_of_a_holder_that_moves_too_follow_when_it_is_a_mapping_in_the_end(int from, int to, string expected)
    {
        DeviceDocument document = await Open();
        Add(document, (ushort)from, CanOpenObjectType.Record, 1).SubObjects[1].DefaultValue = "0x20000010";

        StructureBatch.MoveObjects(document, [At(from), At(0x2000)], to).Apply();

        document.ObjectDictionary.Objects[(ushort)to].SubObjects[1].DefaultValue.Should().Be(expected);
    }

    [Fact]
    public async Task What_goes_on_naming_a_place_another_object_took_is_told()
    {
        DeviceDocument document = await Open();
        Add(document, 0x2001);
        CanOpenObject scanner = Add(document, 0x1FA0, CanOpenObjectType.Record, 2);
        scanner.SubObjects[1].DefaultValue = "$NODEID+0x01200100";
        scanner.SubObjects[2].DefaultValue = "$NODEID+0x01200000";

        StructureBatch.MoveObjects(document, [At(0x2000), At(0x2001)], 0x3000).Kept.Should().BeEmpty("nothing is where they were");
        StructureBatch.MoveObjects(document, [At(0x2000), At(0x2001)], 0x2001).Kept
            .Should().ContainSingle().Which.Should().Match<ObjectReference>(r => r.HolderIndex == 0x1FA0 && r.HolderSubIndex == 1 && r.Index == 0x2001);
        StructureBatch.MoveObjects(document, [At(0x1FA0), At(0x2000), At(0x2001)], 0x1FA1).Kept
            .Should().ContainSingle().Which.HolderIndex.Should().Be(0x1FA1, "the holder has moved");
    }

    [Fact]
    public async Task A_reference_is_what_the_new_index_of_its_holder_makes_it()
    {
        DeviceDocument document = await Open("references.dcf");
        var moves = new Dictionary<EntryAddress, EntryAddress> { [At(0x1A00)] = At(0x1382), [At(0x2100)] = At(0x1A00), [At(0x1FA0)] = At(0x3000) };

        ObjectReference[] held = [.. ObjectReferences.All(document).Where(r => r.HolderIndex is 0x1A00 or 0x2100 or 0x1FA0).Select(r => r.HeldAfter(moves))];

        held.Where(r => r.HolderIndex == 0x1382).Should().NotBeEmpty().And.OnlyContain(r => r.Kind == ObjectReferenceKind.SrdoMapping);
        held.Where(r => r.HolderIndex == 0x1A00).Select(r => r.Kind).Distinct()
            .Should().BeEquivalentTo([ObjectReferenceKind.ObjectLink, ObjectReferenceKind.InvertedSrad]);
        held.Where(r => r.HolderIndex == 0x3000).Should().NotBeEmpty().And.OnlyContain(r => r.Kind == ObjectReferenceKind.ScannerList);
    }

    [Fact]
    public async Task A_module_and_a_dynamic_channel_hold_references_that_do_not_move()
    {
        DeviceDocument document = await Open("references.dcf");
        Add(document, 0x2001);
        document.SupportedModules[0].FixedObjectDefinitions.Add(0x2000, new CanOpenObject { Index = 0x2000, InvertedSrad = "0x200100" });

        IReadOnlySet<ObjectReference> kept = StructureBatch.MoveObjects(document, [At(0x2000), At(0x2001)], 0x2001).Kept;

        kept.Should().Contain(r => r.Kind == ObjectReferenceKind.DynamicChannel);
        kept.Should().ContainSingle(r => r.Module == 1).Which.HolderIndex.Should().Be(0x2000, "it is the module's own object");
    }

    [Fact]
    public async Task What_goes_on_naming_a_place_another_sub_object_took_is_told()
    {
        DeviceDocument document = await Open();
        CanOpenObject scanner = Add(document, 0x1FA0, CanOpenObjectType.Record, 3);
        scanner.SubObjects[1].DefaultValue = "0x021FA002";
        scanner.SubObjects[3].DefaultValue = "0x021FA002";

        StructureBatch.MoveSubObjects(document, [At(0x1FA0, 1), At(0x1FA0, 2)], 4).Kept.Should().BeEmpty();
        ObjectStructure.MoveSubObject(document, scanner, 3, 5).Apply();
        StructureBatch.MoveSubObjects(document, [At(0x1FA0, 1), At(0x1FA0, 2)], 2).Kept
            .Select(r => r.HolderSubIndex).Should().BeEquivalentTo(new byte?[] { 2, 5 });
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(1)]
    public async Task Sub_objects_move_into_the_places_of_one_another(int first)
    {
        DeviceDocument document = await Open();
        CanOpenObject array = Add(document, 0x2100, CanOpenObjectType.Array, 4);
        ObjectStructure.RemoveSubObject(document, array, 1).Apply();
        ObjectStructure.RemoveSubObject(document, array, 4).Apply();
        ObjectStructure.MoveSubObject(document, array, 3, 4).Apply();
        ObjectStructure.MoveSubObject(document, array, 2, 3).Apply();
        EntryAddress[] entries = [At(0x2100, 3), At(0x2100, 4)];
        StructureBatch.CheckSubIndexes($"0x{first:X2}", document, entries).Should().Be((SubIndexProblem.None, first));

        string before = State(document);
        StructureBatchChange change = StructureBatch.MoveSubObjects(document, entries, first);

        MakeAndTakeBack(document, change, before, () =>
        {
            array.SubObjects.Keys.Should().BeEquivalentTo([0, first, first + 1]);
            array.SubObjects[(byte)(first + 1)].ParameterName.Should().Be("Element 3");
        });
    }

    [Theory]
    [InlineData("", IndexProblem.NotAnIndex, 0)]
    [InlineData("axis", IndexProblem.NotAnIndex, 0)]
    [InlineData("2000", IndexProblem.Exists, 0x2000)]
    [InlineData("FFFF", IndexProblem.OutOfRange, 0x10000)]
    [InlineData("0FFF", IndexProblem.OutOfRange, 0x0FFF)]
    [InlineData("FFFFFFFFFF", IndexProblem.OutOfRange, 0xFFFFFF)]
    [InlineData("1000000", IndexProblem.OutOfRange, 0xFFFFFF)]
    [InlineData("80000000", IndexProblem.OutOfRange, 0xFFFFFF)]
    [InlineData("5FFF", IndexProblem.Exists, 0x6000)]
    public async Task The_index_that_cannot_be_used_is_named(string input, IndexProblem problem, int index)
    {
        DeviceDocument document = await Open();
        Add(document, 0x2001);
        EntryAddress[] objects = [At(0x2000), At(0x2001)];

        StructureBatch.CheckIndexes(input, document, objects, moves: true).Should().Be((problem, index, CanOpenObjectType.Var));
        StructureBatch.CheckIndexes(input, document, objects, moves: false).Should().Be((problem, index, CanOpenObjectType.Var));
    }

    [Fact]
    public async Task Data_types_stay_in_their_range_and_objects_in_theirs()
    {
        DeviceDocument document = await Open();
        Add(document, 0x0040, CanOpenObjectType.DefType);
        EntryAddress[] both = [At(0x0040), At(0x2000)];

        StructureBatch.CheckIndexes("0041", document, both, moves: true).Problem.Should().Be(IndexProblem.None);
        StructureBatch.CheckIndexes("0260", document, both, moves: true).Should().Be((IndexProblem.OutOfRange, 0x0260, CanOpenObjectType.DefType));
        StructureBatch.CheckIndexes("0FFF", document, [At(0x2000)], moves: true).Should().Be((IndexProblem.OutOfRange, 0x0FFF, CanOpenObjectType.Var));

        StructureBatch.MoveObjects(document, both, 0x0041).Apply();
        document.ObjectDictionary.Objects.Keys.Should().Contain([(ushort)0x0041, (ushort)0x2001]);
    }

    [Fact]
    public async Task A_copy_does_not_take_the_place_of_what_is_copied()
    {
        DeviceDocument document = await Open();
        Add(document, 0x2001);

        StructureBatch.CheckIndexes("2001", document, [At(0x2000), At(0x2001)], moves: false).Should().Be((IndexProblem.Exists, 0x2001, CanOpenObjectType.Var));
    }

    [Theory]
    [InlineData("", SubIndexProblem.NotASubIndex, 0)]
    [InlineData("1", SubIndexProblem.Exists, 1)]
    [InlineData("0", SubIndexProblem.OutOfRange, 0)]
    [InlineData("FE", SubIndexProblem.OutOfRange, 0xFF)]
    [InlineData("3", SubIndexProblem.Exists, 3)]
    public async Task The_sub_index_that_cannot_be_used_is_named(string input, SubIndexProblem problem, int subIndex)
    {
        DeviceDocument document = await Open();
        Add(document, 0x2100, CanOpenObjectType.Array, 3);

        StructureBatch.CheckSubIndexes(input, document, [At(0x2100, 1), At(0x2100, 2)]).Should().Be((problem, subIndex));
    }

    [Fact]
    public async Task A_step_that_fails_leaves_nothing_changed()
    {
        DeviceDocument document = await Open();
        string before = State(document);

        Action move = () => StructureBatch.MoveObjects(document, [At(0x1000), At(0x2000)], 0x3000);

        move.Should().Throw<InvalidOperationException>();
        State(document).Should().Be(before);
    }
}

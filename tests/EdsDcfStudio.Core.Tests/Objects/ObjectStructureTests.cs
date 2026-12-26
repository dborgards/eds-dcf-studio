using System.Collections;
using System.Reflection;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

public sealed class ObjectStructureTests
{
    private static async Task<DeviceDocument> Open(string file = "lf.eds")
        => await new DeviceDocumentService().OpenAsync(TestFiles.PathOf(Path.Join("roundtrip", file)), TestContext.Current.CancellationToken);

    private static CanOpenObject NewVar(ushort index) => ObjectStructure.CreateObject(index, "New", CanOpenObjectType.Var, CanOpenDataType.Unsigned32);

    [Fact]
    public void A_new_VAR_is_read_write_and_not_mappable()
    {
        CanOpenObject created = NewVar(0x2001);

        created.DataType.Should().Be(CanOpenDataType.Unsigned32);
        created.AccessType.Should().Be(AccessType.ReadWrite);
        created.PdoMapping.Should().BeFalse();
        created.SubObjects.Should().BeEmpty();
        created.SubNumber.Should().BeNull();
    }

    [Theory]
    [InlineData(CanOpenObjectType.Array)]
    [InlineData(CanOpenObjectType.Record)]
    public void A_new_ARRAY_or_RECORD_has_sub_index_0_only(byte type)
    {
        CanOpenObject created = ObjectStructure.CreateObject(0x2001, "New", type, CanOpenDataType.Unsigned32);

        created.DataType.Should().BeNull();
        created.SubNumber.Should().Be(1);
        CanOpenSubObject zero = created.SubObjects.Should().ContainSingle().Which.Value;
        zero.SubIndex.Should().Be(0);
        zero.ParameterName.Should().Be("Highest sub-index supported");
        zero.DataType.Should().Be(CanOpenDataType.Unsigned8);
        zero.AccessType.Should().Be(AccessType.ReadOnly);
        zero.DefaultValue.Should().Be("0");
    }

    [Fact]
    public void Other_object_types_cannot_be_created()
    {
        Action create = () => ObjectStructure.CreateObject(0x2001, "New", CanOpenObjectType.DefStruct, CanOpenDataType.Domain);

        create.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(CanOpenObjectType.Domain, CanOpenDataType.Domain, AccessType.ReadWrite)]
    [InlineData(CanOpenObjectType.DefType, CanOpenDataType.Unsigned32, AccessType.ReadOnly)]
    public void A_new_DOMAIN_or_DEFTYPE_has_a_data_type_and_no_sub_objects(byte type, ushort dataType, AccessType access)
    {
        CanOpenObject created = ObjectStructure.CreateObject(0x0060, "New", type, CanOpenDataType.Unsigned32);

        created.ObjectType.Should().Be(type);
        created.DataType.Should().Be(dataType);
        created.AccessType.Should().Be(access);
        created.SubNumber.Should().BeNull();
        created.SubObjects.Should().BeEmpty();
    }

    [Theory]
    [InlineData("0", CanOpenObjectType.DefType, IndexProblem.OutOfRange)]
    [InlineData("1", CanOpenObjectType.DefType, IndexProblem.None)]
    [InlineData("025F", CanOpenObjectType.DefType, IndexProblem.None)]
    [InlineData("0260", CanOpenObjectType.DefType, IndexProblem.OutOfRange)]
    [InlineData("2100", CanOpenObjectType.DefStruct, IndexProblem.OutOfRange)]
    [InlineData("0060", CanOpenObjectType.Domain, IndexProblem.OutOfRange)]
    [InlineData("2100", CanOpenObjectType.Domain, IndexProblem.None)]
    public async Task A_data_type_definition_has_an_index_range_of_its_own(string input, byte type, IndexProblem expected)
        => StructureInput.CheckIndex(input, await Open(), type).Problem.Should().Be(expected);

    // 0005h in a mapping is a gap of eight bits, whatever object the file has there.
    [Fact]
    public async Task A_moved_DEFTYPE_leaves_the_gaps_of_a_mapping_alone()
    {
        DeviceDocument document = await Open();
        ObjectStructure.AddObject(document, ObjectStructure.CreateObject(5, "Byte", CanOpenObjectType.DefType, CanOpenDataType.Unsigned8)).Apply();
        CanOpenObject mapping = ObjectStructure.CreateObject(0x1A00, "Mapping", CanOpenObjectType.Record, 0);
        ObjectStructure.AddObject(document, mapping).Apply();
        ObjectStructure.AddSubObject(document, mapping, "Gap", CanOpenDataType.Unsigned32).Apply();
        mapping.SubObjects[1].DefaultValue = "0x00050008";

        StructureChange move = ObjectStructure.MoveObject(document, 5, 0x60);
        move.Apply();

        move.ReferencesFollowed.Should().Be(0);
        mapping.SubObjects[1].DefaultValue.Should().Be("0x00050008");
        document.ObjectDictionary.OptionalObjects.Should().Contain(0x60).And.NotContain(5);
        FluentActions.Invoking(() => ObjectStructure.MoveObject(document, 0x60, 0x2100)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Every_offered_data_type_has_a_CiA_301_name()
        => ObjectStructure.NewDataTypes.Should().OnlyContain(t => !ObjectDescriptions.DataType(t).StartsWith("0x", StringComparison.Ordinal));

    [Theory]
    [InlineData((ushort)0x1002, "OptionalObjects")]
    [InlineData((ushort)0x1FFF, "OptionalObjects")]
    [InlineData((ushort)0x2000 + 1, "ManufacturerObjects")]
    [InlineData((ushort)0x5FFF, "ManufacturerObjects")]
    [InlineData((ushort)0x6001, "OptionalObjects")]
    [InlineData((ushort)0xFFFF, "OptionalObjects")]
    public async Task A_new_object_is_listed_where_its_index_belongs(ushort index, string listName)
    {
        DeviceDocument document = await Open();
        ObjectDictionary dictionary = document.ObjectDictionary;
        var lists = new Dictionary<string, List<ushort>>
        {
            ["MandatoryObjects"] = dictionary.MandatoryObjects,
            ["OptionalObjects"] = dictionary.OptionalObjects,
            ["ManufacturerObjects"] = dictionary.ManufacturerObjects,
        };
        var before = lists.ToDictionary(l => l.Key, l => l.Value.ToArray());
        StructureChange change = ObjectStructure.AddObject(document, NewVar(index));

        change.Apply();

        lists[listName].Should().Equal([.. before[listName], index]);
        lists.Where(l => l.Key != listName).Should().OnlyContain(l => l.Value.SequenceEqual(before[l.Key]));

        change.Revert();

        dictionary.Objects.Should().NotContainKey(index);
        lists.Should().OnlyContain(l => l.Value.SequenceEqual(before[l.Key]));
    }

    [Theory]
    [InlineData((ushort)0x1000)]
    [InlineData((ushort)0x1001)]
    [InlineData((ushort)0x1018)]
    public async Task The_mandatory_objects_are_listed_as_mandatory(ushort index)
    {
        DeviceDocument document = await Open();
        ObjectStructure.RemoveObject(document, index).Apply();
        document.ObjectDictionary.MandatoryObjects.Should().NotContain(index);

        ObjectStructure.AddObject(document, NewVar(index)).Apply();

        document.ObjectDictionary.MandatoryObjects.Should().Contain(index);
        document.ObjectDictionary.OptionalObjects.Should().NotContain(index);
    }

    [Fact]
    public async Task An_index_that_is_taken_is_refused()
    {
        DeviceDocument document = await Open();

        Action add = () => ObjectStructure.AddObject(document, NewVar(0x1000));

        add.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task Removing_an_object_and_taking_it_back_restores_the_same_instance_and_its_place_in_the_list()
    {
        DeviceDocument document = await Open();
        ObjectDictionary dictionary = document.ObjectDictionary;
        CanOpenObject removed = dictionary.Objects[0x6000];
        ushort[] list = [.. dictionary.OptionalObjects];
        StructureChange change = ObjectStructure.RemoveObject(document, 0x6000);

        change.Apply();

        dictionary.Objects.Should().NotContainKey(0x6000);
        dictionary.OptionalObjects.Should().Equal(list.Where(i => i != 0x6000));

        change.Revert();

        dictionary.Objects[0x6000].Should().BeSameAs(removed);
        dictionary.OptionalObjects.Should().Equal(list);
    }

    [Theory]
    [InlineData("2", "3")]
    [InlineData("0x02", "0x03")]
    [InlineData("0x2", "0x3")]
    [InlineData("0X0002", "0X0003")]
    public async Task Sub_index_0_follows_the_highest_sub_index_in_its_spelling(string before, string after)
    {
        DeviceDocument document = await Open();
        CanOpenObject identity = document.ObjectDictionary.Objects[0x1018];
        identity.SubObjects[0].DefaultValue = before;
        identity.ObjectType = CanOpenObjectType.Record;
        StructureChange change = ObjectStructure.AddSubObject(document, identity, "Revision", CanOpenDataType.Unsigned32);

        change.Apply();

        change.SubIndex.Should().Be(3);
        identity.SubNumber.Should().Be(4);
        identity.SubObjects[0].DefaultValue.Should().Be(after);
        identity.SubObjects[3].AccessType.Should().Be(AccessType.ReadWrite);

        change.Revert();

        identity.SubNumber.Should().Be(3);
        identity.SubObjects[0].DefaultValue.Should().Be(before);
        identity.SubObjects.Should().NotContainKey(3);

        ObjectStructure.RemoveSubObject(document, identity, 2).Apply();

        identity.SubNumber.Should().Be(2);
        identity.SubObjects[0].DefaultValue.Should().Be(before.Replace('2', '1'));
    }

    [Theory]
    [InlineData("7")]
    [InlineData("$NODEID+2")]
    [InlineData(null)]
    public async Task Sub_index_0_that_did_not_name_the_highest_sub_index_is_left_alone(string? value)
    {
        DeviceDocument document = await Open();
        CanOpenObject identity = document.ObjectDictionary.Objects[0x1018];
        identity.SubObjects[0].DefaultValue = value;

        ObjectStructure.RemoveSubObject(document, identity, 2).Apply();

        identity.SubObjects[0].DefaultValue.Should().Be(value);
    }

    [Fact]
    public async Task The_next_sub_index_is_the_lowest_free_one()
    {
        DeviceDocument document = await Open();
        CanOpenObject identity = document.ObjectDictionary.Objects[0x1018];

        ObjectStructure.RemoveSubObject(document, identity, 1).Apply();

        ObjectStructure.NextFreeSubIndex(document, identity).Should().Be(1);
        identity.SubObjects[0].DefaultValue.Should().Be("2", "the highest sub-index is still 2");
    }

    [Fact]
    public async Task No_sub_object_is_added_beyond_sub_index_254()
    {
        DeviceDocument document = await Open();
        CanOpenObject full = ObjectStructure.CreateObject(0x2001, "Full", CanOpenObjectType.Array, CanOpenDataType.Unsigned8);
        for (int i = 1; i < 0xFE; i++)
        {
            full.SubObjects.Add((byte)i, new CanOpenSubObject { SubIndex = (byte)i });
        }

        StructureChange last = ObjectStructure.AddSubObject(document, full, "Last", CanOpenDataType.Unsigned8);
        last.Apply();

        last.SubIndex.Should().Be(0xFE);
        full.SubNumber.Should().Be(0xFF);
        full.SubObjects[0].DefaultValue.Should().Be("0", "it did not name the highest sub-index before");
        ObjectStructure.CanAddSubObject(document, full).Should().BeFalse();
        Action more = () => ObjectStructure.AddSubObject(document, full, "More", CanOpenDataType.Unsigned8);
        more.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task Sub_index_0_is_not_removed_on_its_own_and_a_VAR_takes_no_sub_object()
    {
        DeviceDocument document = await Open();
        CanOpenObject identity = document.ObjectDictionary.Objects[0x1018];

        ObjectStructure.CanRemoveSubObject(identity, 0).Should().BeFalse();
        Action remove = () => ObjectStructure.RemoveSubObject(document, identity, 0);
        remove.Should().Throw<InvalidOperationException>();
        ObjectStructure.CanAddSubObject(document, document.ObjectDictionary.Objects[0x1000]).Should().BeFalse();
    }

    [Fact]
    public async Task The_sub_objects_of_a_compact_object_are_left_as_they_are()
    {
        DeviceDocument document = await Open();
        CanOpenObject identity = document.ObjectDictionary.Objects[0x1018];
        identity.CompactSubObj = 2;

        ObjectStructure.CanAddSubObject(document, identity).Should().BeFalse();
        ObjectStructure.CanRemoveSubObject(identity, 1).Should().BeFalse();
    }

    [Fact]
    public async Task The_elements_of_an_array_have_the_data_type_of_sub_index_1()
    {
        DeviceDocument document = await Open();
        CanOpenObject identity = document.ObjectDictionary.Objects[0x1018];

        ObjectStructure.ElementDataType(identity).Should().BeNull("a RECORD has one for each member");
        identity.ObjectType = CanOpenObjectType.Array;
        ObjectStructure.ElementDataType(identity).Should().Be(CanOpenDataType.Unsigned32);
    }

    [Theory]
    [InlineData("2001", IndexProblem.None, 0x2001)]
    [InlineData(" 0x2001 ", IndexProblem.None, 0x2001)]
    [InlineData("0XffFF", IndexProblem.None, 0xFFFF)]
    [InlineData("1002", IndexProblem.None, 0x1002)]
    [InlineData("", IndexProblem.NotAnIndex, 0)]
    [InlineData("0x", IndexProblem.NotAnIndex, 0)]
    [InlineData("20G1", IndexProblem.NotAnIndex, 0)]
    [InlineData("-2001", IndexProblem.NotAnIndex, 0)]
    [InlineData("FFF", IndexProblem.OutOfRange, 0)]
    [InlineData("10000", IndexProblem.OutOfRange, 0)]
    [InlineData("1000", IndexProblem.Exists, 0)]
    public async Task An_index_is_hexadecimal_in_range_and_free(string input, IndexProblem problem, int index)
        => StructureInput.CheckIndex(input, await Open(), CanOpenObjectType.Var).Should().Be((problem, (ushort)index));

    [Theory]
    [InlineData("2200")]
    [InlineData("2200sub1")]
    [InlineData("2200Value")]
    [InlineData("2200Denotation")]
    public async Task An_index_that_only_the_text_of_the_file_uses_is_refused(string section)
    {
        DeviceDocument document = await Open();
        document.DataSheet!.AdditionalSections[section] = [];

        StructureInput.CheckIndex("2200", document, CanOpenObjectType.Var).Problem.Should().Be(IndexProblem.UsedByFile);
        StructureInput.CheckIndex("2201", document, CanOpenObjectType.Var).Problem.Should().Be(IndexProblem.None);
    }

    [Theory]
    [InlineData("1018sub3")]
    [InlineData("1018sub03")]
    [InlineData("1018SUB03")]
    public async Task A_sub_object_section_the_reader_left_out_is_not_free_however_its_number_is_written(string section)
    {
        DeviceDocument document = await Open();
        CanOpenObject identity = document.ObjectDictionary.Objects[0x1018];
        byte free = ObjectStructure.NextFreeSubIndex(document, identity)!.Value;
        free.Should().Be(3);

        document.DataSheet!.AdditionalSections[section] = [];

        ObjectStructure.NextFreeSubIndex(document, identity).Should().Be((byte)4);
    }

    [Fact]
    public void The_element_type_of_an_array_comes_from_its_lowest_element_when_sub_index_1_is_gone()
    {
        CanOpenObject array = ObjectStructure.CreateObject(0x2100, "Values", CanOpenObjectType.Array, CanOpenDataType.Unsigned32);
        array.SubObjects[2] = new CanOpenSubObject { SubIndex = 2, ParameterName = "b", ObjectType = CanOpenObjectType.Var, DataType = CanOpenDataType.Integer16 };
        array.SubObjects[3] = new CanOpenSubObject { SubIndex = 3, ParameterName = "c", ObjectType = CanOpenObjectType.Var, DataType = CanOpenDataType.Integer16 };
        array.SubObjects.Remove(1);

        ObjectStructure.ElementDataType(array).Should().Be(CanOpenDataType.Integer16);

        // An element that names no type does not stand for the array's.
        array.SubObjects[1] = new CanOpenSubObject { SubIndex = 1, ParameterName = "a", ObjectType = CanOpenObjectType.Var };

        ObjectStructure.ElementDataType(array).Should().Be(CanOpenDataType.Integer16);
    }

    [Theory]
    [InlineData("  Speed ", ValueInputProblem.None, "Speed")]
    [InlineData("   ", ValueInputProblem.Required, null)]
    [InlineData("a\nb", ValueInputProblem.NotSingleLine, null)]
    public void A_name_is_required_and_one_line(string input, ValueInputProblem problem, string? value)
    {
        ValueInputResult result = StructureInput.CheckName(input);

        result.Problem.Should().Be(problem);
        result.Value.Should().Be(value);
    }

    // Guards ObjectCopy against a property that a new EdsDcfNet version adds.
    [Fact]
    public void A_copy_says_everything_the_original_says()
    {
        var sub = new CanOpenSubObject { SubIndex = 1 };
        Fill(sub);
        var original = new CanOpenObject { Index = 0x2000 };
        Fill(original);
        original.ObjectLinks.Add(0x1017);
        original.RemainingEntries.Add("Vendor", "x");
        sub.RemainingEntries.Add("Vendor", "y");
        original.SubObjects.Add(1, sub);

        CanOpenObject copy = ObjectCopy.To(original, 0x2001);

        copy.Index.Should().Be(0x2001);
        Same(original, copy, nameof(CanOpenObject.Index), nameof(CanOpenObject.SubObjects));
        CanOpenSubObject copied = copy.SubObjects[1];
        copied.Should().NotBeSameAs(sub);
        Same(sub, copied);
        copy.ObjectLinks.Should().NotBeSameAs(original.ObjectLinks);
    }

    private static void Fill(object target)
    {
        foreach (PropertyInfo property in target.GetType().GetProperties().Where(p => p.SetMethod is { IsPublic: true } && p.Name is not ("Index" or "SubIndex")))
        {
            Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            object value = type == typeof(string) ? property.Name
                : type == typeof(bool) ? true
                : type.IsEnum ? Enum.GetValues(type).GetValue(1)!
                : Convert.ChangeType(5, type, System.Globalization.CultureInfo.InvariantCulture);
            property.SetValue(target, value);
        }
    }

    private static void Same(object original, object copy, params string[] except)
    {
        foreach (PropertyInfo property in original.GetType().GetProperties().Where(p => !except.Contains(p.Name)))
        {
            object? expected = property.GetValue(original);
            object? actual = property.GetValue(copy);
            if (expected is IEnumerable sequence and not string)
            {
                actual.Should().BeEquivalentTo(sequence, property.Name);
            }
            else
            {
                actual.Should().Be(expected, property.Name);
            }
        }
    }

    [Theory]
    [InlineData((ushort)0x6000, (ushort)0x2001, "ManufacturerObjects")]
    [InlineData((ushort)0x2000, (ushort)0x6001, "OptionalObjects")]
    [InlineData((ushort)0x1017, (ushort)0x1019, "OptionalObjects")]
    public async Task A_moved_object_is_listed_where_its_new_index_belongs(ushort from, ushort to, string listName)
    {
        DeviceDocument document = await Open();
        ObjectDictionary dictionary = document.ObjectDictionary;
        CanOpenObject original = dictionary.Objects[from];
        ushort[] mandatory = [.. dictionary.MandatoryObjects];
        ushort[] optional = [.. dictionary.OptionalObjects];
        ushort[] manufacturer = [.. dictionary.ManufacturerObjects];
        StructureChange change = ObjectStructure.MoveObject(document, from, to);

        change.Apply();

        change.Index.Should().Be(to);
        change.SubIndex.Should().BeNull();
        dictionary.Objects.Should().NotContainKey(from);
        CanOpenObject moved = dictionary.Objects[to];
        moved.Index.Should().Be(to);
        moved.ParameterName.Should().Be(original.ParameterName);
        moved.DefaultValue.Should().Be(original.DefaultValue);
        original.Index.Should().Be(from, "the original is kept as it was for the revert");
        List<ushort> list = listName == "ManufacturerObjects" ? dictionary.ManufacturerObjects : dictionary.OptionalObjects;
        list.Should().EndWith(to);
        dictionary.MandatoryObjects.Concat(dictionary.OptionalObjects).Concat(dictionary.ManufacturerObjects)
            .Should().NotContain(from).And.ContainSingle(i => i == to);

        change.Revert();

        dictionary.Objects[from].Should().BeSameAs(original);
        dictionary.Objects.Should().NotContainKey(to);
        dictionary.MandatoryObjects.Should().Equal(mandatory);
        dictionary.OptionalObjects.Should().Equal(optional);
        dictionary.ManufacturerObjects.Should().Equal(manufacturer);

        change.Apply();

        dictionary.Objects[to].Should().BeSameAs(moved, "later changes of a history hold on to it");
    }

    [Theory]
    [InlineData((ushort)0x1000)]
    [InlineData((ushort)0x1001)]
    [InlineData((ushort)0x1018)]
    [InlineData((ushort)0x2FFF)]
    public async Task The_mandatory_objects_and_an_index_without_an_object_cannot_be_moved(ushort index)
    {
        DeviceDocument document = await Open();

        ObjectStructure.CanMoveObject(document, index).Should().BeFalse();
        Action move = () => ObjectStructure.MoveObject(document, index, 0x2002);
        move.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData((ushort)0x6000)]
    [InlineData((ushort)0x2000)]
    [InlineData((ushort)0x0FFF)]
    [InlineData((ushort)0x2200)]
    public async Task An_object_is_not_moved_to_a_taken_or_unusable_index(ushort to)
    {
        DeviceDocument document = await Open();
        document.DataSheet!.AdditionalSections["2200sub1"] = [];

        Action move = () => ObjectStructure.MoveObject(document, 0x2000, to);

        move.Should().Throw<ArgumentException>();
        document.ObjectDictionary.Objects.Should().ContainKey(0x2000);
    }

    [Theory]
    [InlineData("2000Name", "NrOfEntries", "0")]
    [InlineData("2000Value", "NrOfEntries", "0")]
    [InlineData("2000Denotation", "NrOfEntries", "0")]
    [InlineData("2000sub1", "ParameterName", "stray")]
    [InlineData("2000ObjectLinks", "Vendor", "x")]
    [InlineData("2000ObjectLinks", "1", "0x1017")]
    public async Task An_object_with_sections_that_would_not_go_with_it_cannot_be_moved(string section, string key, string value)
    {
        DeviceDocument document = await Open();
        ObjectStructure.CanMoveObject(document, 0x2000).Should().BeTrue();

        document.DataSheet!.AdditionalSections[section] = new Dictionary<string, string> { [key] = value };

        ObjectStructure.CanMoveObject(document, 0x2000).Should().BeFalse();
        Action move = () => ObjectStructure.MoveObject(document, 0x2000, 0x2001);
        move.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task The_object_links_section_of_a_moved_object_leaves_with_it_and_comes_back()
    {
        DeviceDocument document = await Open();
        CanOpenObject linked = document.ObjectDictionary.Objects[0x2000];
        linked.ObjectLinks.Add(0x1017);
        var section = new Dictionary<string, string> { ["ObjectLinks"] = "1", ["1"] = "0x1017" };
        document.DataSheet!.AdditionalSections["2000ObjectLinks"] = section;
        StructureChange change = ObjectStructure.MoveObject(document, 0x2000, 0x2001);

        change.Apply();

        document.DataSheet.AdditionalSections.Should().NotContainKey("2000ObjectLinks");
        document.ObjectDictionary.Objects[0x2001].ObjectLinks.Should().Equal((ushort)0x1017);

        change.Revert();

        document.DataSheet.AdditionalSections["2000ObjectLinks"].Should().BeSameAs(section);
    }

    [Theory]
    [InlineData((byte)2, (byte)5, "2", "5")]
    [InlineData((byte)2, (byte)0xFE, "0x02", "0xFE")]
    [InlineData((byte)1, (byte)5, "2", "5")]
    [InlineData((byte)1, (byte)5, "7", "7")]
    public async Task A_moved_sub_object_keeps_the_count_and_sub_index_0_follows(byte from, byte to, string before, string after)
    {
        DeviceDocument document = await Open();
        CanOpenObject identity = document.ObjectDictionary.Objects[0x1018];
        identity.SubObjects[0].DefaultValue = before;
        CanOpenSubObject original = identity.SubObjects[from];
        StructureChange change = ObjectStructure.MoveSubObject(document, identity, from, to);

        change.Apply();

        change.SubIndex.Should().Be(to);
        identity.SubObjects.Keys.Order().Should().Equal((byte)0, (byte)(from == 1 ? 2 : 1), to);
        CanOpenSubObject moved = identity.SubObjects[to];
        moved.SubIndex.Should().Be(to);
        moved.ParameterName.Should().Be(original.ParameterName);
        moved.DefaultValue.Should().Be(original.DefaultValue);
        identity.SubNumber.Should().Be(3);
        identity.SubObjects[0].DefaultValue.Should().Be(after);

        change.Revert();

        identity.SubObjects[from].Should().BeSameAs(original);
        original.SubIndex.Should().Be(from);
        identity.SubObjects.Should().NotContainKey(to);
        identity.SubNumber.Should().Be(3);
        identity.SubObjects[0].DefaultValue.Should().Be(before);
    }

    [Fact]
    public async Task A_move_leaves_SubNumber_as_the_file_has_it()
    {
        DeviceDocument document = await Open();
        CanOpenObject identity = document.ObjectDictionary.Objects[0x1018];
        identity.SubNumber = 9;

        ObjectStructure.MoveSubObject(document, identity, 1, 5).Apply();

        identity.SubNumber.Should().Be(9);
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)3)]
    [InlineData((byte)0xFF)]
    public async Task Sub_index_0_FFh_and_a_missing_sub_object_are_neither_moved_nor_duplicated(byte subIndex)
    {
        DeviceDocument document = await Open();
        CanOpenObject identity = document.ObjectDictionary.Objects[0x1018];
        if (subIndex != 3)
        {
            identity.SubObjects[subIndex] = new CanOpenSubObject { SubIndex = subIndex };
        }

        ObjectStructure.CanMoveSubObject(document, identity, subIndex).Should().BeFalse();
        ObjectStructure.CanDuplicateSubObject(document, identity, subIndex).Should().BeFalse();
        Action move = () => ObjectStructure.MoveSubObject(document, identity, subIndex, 5);
        Action duplicate = () => ObjectStructure.DuplicateSubObject(document, identity, subIndex);
        move.Should().Throw<InvalidOperationException>();
        duplicate.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)1)]
    [InlineData((byte)2)]
    [InlineData((byte)4)]
    [InlineData((byte)0xFF)]
    public async Task A_sub_object_is_not_moved_to_a_taken_or_unusable_sub_index(byte to)
    {
        DeviceDocument document = await Open();
        CanOpenObject identity = document.ObjectDictionary.Objects[0x1018];
        document.DataSheet!.AdditionalSections["1018sub4"] = [];

        Action move = () => ObjectStructure.MoveSubObject(document, identity, 1, to);

        move.Should().Throw<ArgumentException>();
        identity.SubObjects.Keys.Should().BeEquivalentTo([(byte)0, (byte)1, (byte)2]);
    }

    [Fact]
    public async Task The_sub_objects_of_a_compact_object_are_neither_moved_nor_duplicated()
    {
        DeviceDocument document = await Open();
        CanOpenObject identity = document.ObjectDictionary.Objects[0x1018];
        identity.CompactSubObj = 2;

        ObjectStructure.CanMoveSubObject(document, identity, 1).Should().BeFalse();
        ObjectStructure.CanDuplicateSubObject(document, identity, 1).Should().BeFalse();
    }

    [Fact]
    public async Task A_compact_object_can_be_moved_as_a_whole()
    {
        DeviceDocument document = await Open();
        document.ObjectDictionary.Objects[0x2000].CompactSubObj = 2;

        ObjectStructure.CanMoveObject(document, 0x2000).Should().BeTrue();
    }

    [Fact]
    public async Task A_duplicated_sub_object_goes_to_the_next_free_sub_index_with_the_same_attributes()
    {
        DeviceDocument document = await Open();
        CanOpenObject identity = document.ObjectDictionary.Objects[0x1018];
        CanOpenSubObject original = identity.SubObjects[1];
        StructureChange change = ObjectStructure.DuplicateSubObject(document, identity, 1);

        change.Apply();

        change.SubIndex.Should().Be(3);
        CanOpenSubObject copy = identity.SubObjects[3];
        copy.Should().NotBeSameAs(original);
        copy.Should().BeEquivalentTo(original, o => o.Excluding(s => s.SubIndex));
        copy.SubIndex.Should().Be(3);
        identity.SubNumber.Should().Be(4);
        identity.SubObjects[0].DefaultValue.Should().Be("3");

        change.Revert();

        identity.SubObjects.Should().NotContainKey(3);
        identity.SubNumber.Should().Be(3);
        identity.SubObjects[0].DefaultValue.Should().Be("2");

        change.Apply();

        identity.SubObjects[3].Should().BeSameAs(copy);
    }

    [Theory]
    [InlineData("5", SubIndexProblem.None, 5)]
    [InlineData(" 0x0a ", SubIndexProblem.None, 10)]
    [InlineData("FE", SubIndexProblem.None, 0xFE)]
    [InlineData("", SubIndexProblem.NotASubIndex, 0)]
    [InlineData("-1", SubIndexProblem.NotASubIndex, 0)]
    [InlineData("g", SubIndexProblem.NotASubIndex, 0)]
    [InlineData("0", SubIndexProblem.OutOfRange, 0)]
    [InlineData("FF", SubIndexProblem.OutOfRange, 0)]
    [InlineData("100", SubIndexProblem.OutOfRange, 0)]
    [InlineData("2", SubIndexProblem.Exists, 0)]
    [InlineData("4", SubIndexProblem.UsedByFile, 0)]
    public async Task A_sub_index_is_hexadecimal_in_range_and_free(string input, SubIndexProblem problem, int subIndex)
    {
        DeviceDocument document = await Open();
        document.DataSheet!.AdditionalSections["1018sub04"] = [];

        StructureInput.CheckSubIndex(input, document, document.ObjectDictionary.Objects[0x1018])
            .Should().Be((problem, (byte)subIndex));
    }

    [Fact]
    public async Task A_sub_object_at_a_given_sub_index_is_counted_and_sub_index_0_follows_the_highest()
    {
        DeviceDocument document = await Open();
        CanOpenObject array = ObjectStructure.CreateObject(0x2001, "New", CanOpenObjectType.Array, 0);
        ObjectStructure.AddObject(document, array).Apply();
        StructureChange high = ObjectStructure.AddSubObject(document, array, "Fifth", CanOpenDataType.Unsigned8, 5);

        high.Apply();

        high.SubIndex.Should().Be(5);
        array.SubNumber.Should().Be(2);
        array.SubObjects[0].DefaultValue.Should().Be("5");
        array.SubObjects[5].AccessType.Should().Be(AccessType.ReadWrite);

        // Below the highest one, sub-index 0 stays.
        StructureChange low = ObjectStructure.AddSubObject(document, array, "Second", CanOpenDataType.Unsigned8, 2);
        low.Apply();
        array.SubNumber.Should().Be(3);
        array.SubObjects[0].DefaultValue.Should().Be("5");

        low.Revert();
        high.Revert();

        array.SubNumber.Should().Be(1);
        array.SubObjects.Keys.Should().Equal((byte)0);
        array.SubObjects[0].DefaultValue.Should().Be("0");
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)1)]
    [InlineData((byte)0xFF)]
    public async Task A_sub_object_cannot_be_added_at_a_sub_index_that_is_taken_or_reserved(byte subIndex)
    {
        DeviceDocument document = await Open();
        CanOpenObject array = ObjectStructure.CreateObject(0x2001, "New", CanOpenObjectType.Array, 0);
        ObjectStructure.AddObject(document, array).Apply();
        ObjectStructure.AddSubObject(document, array, "First", CanOpenDataType.Unsigned8).Apply();

        Action add = () => ObjectStructure.AddSubObject(document, array, "Other", CanOpenDataType.Unsigned8, subIndex);

        add.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("0x1018:01", "0x1018", "01")]
    [InlineData("1018:1", "1018", "1")]
    [InlineData(" 1018 : 0x0A ", " 1018 ", " 0x0A ")]
    [InlineData("1018:", "1018", "")]
    [InlineData("1018:1:2", "1018", "1:2")]
    public void An_address_is_split_at_the_colon(string input, string index, string subIndex)
        => StructureInput.SplitAddress(input).Should().Be((index, subIndex));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0x2000")]
    public void Text_without_a_colon_names_no_sub_object(string? input)
        => StructureInput.SplitAddress(input).Should().BeNull();

    [Theory]
    [InlineData("0x1018", TargetProblem.None, (ushort)0x1018)]
    [InlineData(" 1018 ", TargetProblem.None, (ushort)0x1018)]
    [InlineData("", TargetProblem.NotAnIndex, (ushort)0)]
    [InlineData("10 18", TargetProblem.NotAnIndex, (ushort)0)]
    [InlineData("10000", TargetProblem.OutOfRange, (ushort)0)]
    [InlineData("1234", TargetProblem.Missing, (ushort)0x1234)]
    [InlineData("1000", TargetProblem.NoSubObjects, (ushort)0x1000)]
    public async Task The_object_a_sub_object_goes_to_is_checked(string input, TargetProblem problem, ushort index)
    {
        DeviceDocument document = await Open();

        (TargetProblem Problem, ushort Index, CanOpenObject? Target) result = StructureInput.CheckTarget(input, document);

        result.Problem.Should().Be(problem);
        result.Index.Should().Be(index);
        (result.Target is not null).Should().Be(problem is TargetProblem.None or TargetProblem.NoSubObjects);
    }

    [Fact]
    public async Task A_compact_object_is_no_target_for_a_sub_object()
    {
        DeviceDocument document = await Open();
        document.ObjectDictionary.Objects[0x1018].CompactSubObj = 2;

        StructureInput.CheckTarget("1018", document).Problem.Should().Be(TargetProblem.Compact);
    }
}

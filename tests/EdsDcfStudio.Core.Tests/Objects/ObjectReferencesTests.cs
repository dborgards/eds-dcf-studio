using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

/// <summary>The places of a file that name an object, and which of them a move cannot update.</summary>
public sealed class ObjectReferencesTests
{
    private static async Task<DeviceDocument> Open(string file = "references.dcf")
        => await new DeviceDocumentService().OpenAsync(TestFiles.PathOf(file), TestContext.Current.CancellationToken);

    private static string Describe(ObjectReference r)
        => FormattableString.Invariant($"{r.Kind} {r.Module}/{r.HolderIndex:X4}:{r.HolderSubIndex:X2} {r.Place} -> {r.Index:X4}:{r.SubIndex:X2}-{r.LastIndex:X4}:{r.LastSubIndex:X2}");

    private static readonly string[] ToThePressure =
    [
        "SrdoMapping /1381:01 DefaultValue -> 2000:01-2000:01",
        "PdoMapping /1A00:01 DefaultValue -> 2000:01-2000:01",
        "PdoMapping /1A00:01 ParameterValue -> 2000:01-2000:01",
        "PdoMapping /1A00:02 DefaultValue -> 2000:02-2000:02",
        "ScannerList /1FA0:01 DefaultValue -> 2000:01-2000:02",
        "DispatchingList /1FD0:01 DefaultValue -> 2000:03-2000:03",
        "ObjectLink /2100: ObjectLinks 1 -> 2000:-2000:",
        "ObjectLink /2100: ObjectLinks 2 -> 2000:-2000:",
        "InvertedSrad /2100: InvertedSRAD -> 2000:01-2000:01",
        "DynamicChannel /: [DynamicChannels] Range1 -> 2000:-20FF:",
        "Module 1/: [M1SubExtends] -> 2000:-2000:",
    ];

    [Fact]
    public async Task Every_kind_of_place_that_names_an_object_is_found()
        => ObjectReferences.To(await Open(), 0x2000, null).Select(Describe).Should().Equal(ToThePressure);

    [Theory]
    [InlineData((byte)1, 5)]
    [InlineData((byte)2, 2)]
    [InlineData((byte)3, 1)]
    [InlineData((byte)4, 0)]
    public async Task A_sub_object_has_the_references_that_name_its_sub_index(byte subIndex, int count)
        => ObjectReferences.To(await Open(), 0x2000, subIndex).Should().HaveCount(count);

    [Fact]
    public async Task The_sending_device_in_a_dispatching_list_and_a_gap_in_a_PDO_are_no_references()
    {
        DeviceDocument document = await Open();

        ObjectReferences.To(document, 0x2100, null).Select(Describe).Should().Equal(
            "SrdoMapping /1381:02 DefaultValue -> 2100:00-2100:00",
            "ScannerList /1FA0:02 DefaultValue -> 2100:00-2100:00");
        ObjectReferences.All(document).Should().OnlyContain(r => r.Index >= 0x1000);
    }

    [Fact]
    public async Task A_NODEID_expression_names_its_object_without_a_node_ID_too()
    {
        DeviceDocument document = await Open("roundtrip/lf.eds");
        CanOpenObject mapping = ObjectStructure.CreateObject(0x1A00, "Mapping", CanOpenObjectType.Record, 0);
        ObjectStructure.AddObject(document, mapping).Apply();
        ObjectStructure.AddSubObject(document, mapping, "Entry", CanOpenDataType.Unsigned32).Apply();
        mapping.SubObjects[1].DefaultValue = "$NODEID+0x20000010";

        // An EDS holds no configured values; one in the model is not written.
        mapping.SubObjects[1].ParameterValue = "0x20000010";

        ObjectReferences.To(document, 0x2000, null).Select(Describe).Should().Equal("PdoMapping /1A00:01 DefaultValue -> 2000:00-2000:00");
        ObjectReferences.StayingOnMove(document, 0x2000, null).Should().ContainSingle();
    }

    [Theory]
    [InlineData("$NODEID+0x01200000", null)]
    [InlineData("0x01200001", (byte)1)]
    public async Task Without_a_node_ID_an_expression_in_a_scanner_list_names_no_sub_index(string value, byte? named)
    {
        DeviceDocument document = await Open("roundtrip/lf.eds");
        CanOpenObject list = ObjectStructure.CreateObject(0x1FA0, "Scanner list", CanOpenObjectType.Array, 0);
        ObjectStructure.AddObject(document, list).Apply();
        ObjectStructure.AddSubObject(document, list, "Entry", CanOpenDataType.Unsigned32).Apply();
        list.SubObjects[1].DefaultValue = value;

        ObjectReferences.To(document, 0x2000, null).Should().ContainSingle().Which.SubIndex.Should().Be(named);
        ObjectReferences.To(document, 0x2000, 1).Should().HaveCount(named is null ? 0 : 1);
    }

    [Fact]
    public async Task An_entry_that_names_its_own_mapping_parameter_follows_it()
    {
        DeviceDocument document = await Open();
        document.ObjectDictionary.Objects[0x1A00].SubObjects[2].DefaultValue = "0x1A000108";

        ObjectReferences.StayingOnMove(document, 0x1A00, null).Should().BeEmpty();
        ObjectStructure.MoveObject(document, 0x1A00, 0x1A05).Apply();

        document.ObjectDictionary.Objects[0x1A05].SubObjects[2].DefaultValue.Should().Be("0x1A050108");
        ObjectReferences.To(document, 0x1A00, null).Should().BeEmpty();
    }

    [Fact]
    public async Task The_default_value_of_a_compact_mapping_is_one_reference_and_stays()
    {
        DeviceDocument document = await Open("roundtrip/lf.dcf");
        CanOpenObject mapping = ObjectStructure.CreateObject(0x1A00, "Mapping", CanOpenObjectType.Array, 0);
        ObjectStructure.AddObject(document, mapping).Apply();
        ObjectStructure.AddSubObject(document, mapping, "Entry", CanOpenDataType.Unsigned32).Apply();
        ObjectStructure.AddSubObject(document, mapping, "Entry", CanOpenDataType.Unsigned32).Apply();
        mapping.CompactSubObj = 2;
        mapping.DefaultValue = mapping.SubObjects[1].DefaultValue = mapping.SubObjects[2].DefaultValue = "0x20000010";
        mapping.SubObjects[2].ParameterValue = "0x20000010";

        ObjectReferences.To(document, 0x2000, null).Select(Describe).Should().Equal(
            "PdoMapping /1A00: DefaultValue -> 2000:00-2000:00", "PdoMapping /1A00:02 ParameterValue -> 2000:00-2000:00");
        ObjectReferences.StayingOnMove(document, 0x2000, null).Select(r => r.Place).Should().Equal("DefaultValue");
    }

    // What the form says before a move has to be what is left after it.
    [Theory]
    [InlineData(null, (ushort)0x3000, (byte)0)]
    [InlineData((byte)1, (ushort)0x2000, (byte)9)]
    [InlineData((byte)2, (ushort)0x2000, (byte)9)]
    [InlineData((byte)3, (ushort)0x2000, (byte)9)]
    public async Task The_references_announced_to_stay_are_those_left_after_the_move(byte? subIndex, ushort newIndex, byte newSubIndex)
    {
        DeviceDocument document = await Open();
        IReadOnlyList<ObjectReference> before = ObjectReferences.To(document, 0x2000, subIndex);

        IReadOnlyList<ObjectReference> staying = ObjectReferences.StayingOnMove(document, 0x2000, subIndex);

        ObjectReferences.To(document, 0x2000, subIndex).Should().Equal(before, "asking changes nothing");
        StructureChange change = subIndex is { } sub
            ? ObjectStructure.MoveSubObject(document, document.ObjectDictionary.Objects[0x2000], sub, newSubIndex)
            : ObjectStructure.MoveObject(document, 0x2000, newIndex);
        change.Apply();
        ObjectReferences.To(document, 0x2000, subIndex).Should().Equal(staying);
    }

    [Fact]
    public async Task Only_mappings_and_links_the_studio_can_write_follow_a_move()
        => ObjectReferences.StayingOnMove(await Open(), 0x2000, null).Select(Describe).Should().Equal(
            ToThePressure.Where(r => !r.Contains("1A00:01", StringComparison.Ordinal) && !r.Contains("ObjectLinks 1", StringComparison.Ordinal)));

    [Fact]
    public async Task A_mapping_in_the_fixed_objects_of_a_module_is_a_reference_that_stays()
    {
        DeviceDocument document = await Open();
        CanOpenObject mapping = ObjectCopy.To(document.ObjectDictionary.Objects[0x1A00], 0x1A00);
        document.SupportedModules[0].FixedObjectDefinitions.Add(0x1A00, mapping);

        ObjectReferences.StayingOnMove(document, 0x2000, null).Select(Describe).Should().Contain(
            "PdoMapping 1/1A00:01 DefaultValue -> 2000:01-2000:01");
    }
}

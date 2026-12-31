using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Objects;

/// <summary>What follows an object or sub-object that is moved: mapping entries and object links.</summary>
public sealed class MoveReferencesTests
{
    private static async Task<DeviceDocument> Open(string file = "lf.eds")
        => await new DeviceDocumentService().OpenAsync(TestFiles.PathOf(Path.Join("roundtrip", file)), TestContext.Current.CancellationToken);

    // A mapping parameter with one entry per given default value, and configured value where there is one.
    private static CanOpenObject Mapping(DeviceDocument document, ushort index, params string?[] values)
    {
        CanOpenObject mapping = ObjectStructure.CreateObject(index, "Mapping", CanOpenObjectType.Record, 0);
        ObjectStructure.AddObject(document, mapping).Apply();
        foreach (string? value in values)
        {
            ObjectStructure.AddSubObject(document, mapping, "Entry", CanOpenDataType.Unsigned32).Apply();
            mapping.SubObjects[(byte)(mapping.SubObjects.Count - 1)].DefaultValue = value;
        }

        return mapping;
    }

    private static string?[] Defaults(CanOpenObject mapping)
        => [.. mapping.SubObjects.Where(s => s.Key != 0).OrderBy(s => s.Key).Select(s => s.Value.DefaultValue)];

    [Fact]
    public async Task Every_mapping_of_a_moved_object_follows_in_RPDOs_and_TPDOs()
    {
        DeviceDocument document = await Open();
        CanOpenObject rpdo = Mapping(document, 0x1600, "0x20000010", "0x20000108", "0x10180120");
        CanOpenObject second = Mapping(document, 0x17FF, "0x20000010");
        CanOpenObject tpdo = Mapping(document, 0x1BFF, "0x2000FE08");
        CanOpenObject notMapping = Mapping(document, 0x1800, "0x20000010");
        StructureChange change = ObjectStructure.MoveObject(document, 0x2000, 0x6100);

        change.Apply();

        change.ReferencesFollowed.Should().Be(4);
        Defaults(rpdo).Should().Equal("0x61000010", "0x61000108", "0x10180120");
        Defaults(second).Should().Equal("0x61000010");
        Defaults(tpdo).Should().Equal("0x6100FE08");
        Defaults(notMapping).Should().Equal("0x20000010");

        change.Revert();

        Defaults(rpdo).Should().Equal("0x20000010", "0x20000108", "0x10180120");
        Defaults(tpdo).Should().Equal("0x2000FE08");

        change.Apply();

        Defaults(rpdo).Should().Equal("0x61000010", "0x61000108", "0x10180120");
    }

    [Theory]
    [InlineData("0x20000010", "0x6A0B0010")]
    [InlineData("0X20000010", "0X6A0B0010")]
    [InlineData("536870928", "1779105808")]
    [InlineData("004000000020", "015202600020")]
    [InlineData("0x2000001f", "0x6a0b001f")]
    [InlineData("0x02000010", "0x02000010")]
    [InlineData("$NODEID+0x20000010", "$NODEID+0x20000010")]
    [InlineData("0x20000010 ; x", "0x20000010 ; x")]
    [InlineData("0x00050008", "0x00050008")]
    [InlineData("0", "0")]
    [InlineData("", "")]
    public async Task A_followed_value_keeps_its_notation_and_bit_length(string before, string after)
    {
        DeviceDocument document = await Open();
        CanOpenObject mapping = Mapping(document, 0x1A00, before);

        ObjectStructure.MoveObject(document, 0x2000, 0x6A0B).Apply();

        Defaults(mapping).Should().Equal(after);
    }

    // A scanner list has block size, index and sub-index; a dispatching list has the same above the
    // address in the sending device, which is none of this file.
    [Theory]
    [InlineData(0x1FA0, "0x01200000", "0x016A0B00")]
    [InlineData(0x1FCF, "0x0820000a", "0x086a0b0a")]
    [InlineData(0x1FA0, "18874368", "23726848")]
    [InlineData(0x1FA0, "0x00200000", "0x006A0B00")]
    [InlineData(0x1FA0, "0x01200100", "0x01200100")]
    [InlineData(0x1FA0, "$NODEID+0x01200000", "$NODEID+0x01200000")]
    [InlineData(0x1FD0, "0x0120000320000005", "0x016A0B0320000005")]
    [InlineData(0x1FFF, "0xFF200001200000FF", "0xFF6A0B01200000FF")]
    [InlineData(0x1FD0, "0x0121000320000005", "0x0121000320000005")]
    [InlineData(0x1F9F, "0x01200000", "0x01200000")]
    public async Task The_lists_of_multiplexed_PDOs_follow_an_object_with_the_whole_block(int list, string before, string after)
    {
        DeviceDocument document = await Open();
        CanOpenObject holder = Mapping(document, (ushort)list, before);
        StructureChange change = ObjectStructure.MoveObject(document, 0x2000, 0x6A0B);

        change.Apply();

        Defaults(holder).Should().Equal(after);
        change.ReferencesFollowed.Should().Be(before == after ? 0 : 1);

        change.Revert();

        Defaults(holder).Should().Equal(before);
    }

    [Theory]
    [InlineData(0x1FA0, "0x01101801", "0x0110181F")]
    [InlineData(0x1FA0, "0x02101801", "0x02101801")]
    [InlineData(0x1FA0, "0x02101800", "0x02101800")]
    [InlineData(0x1FD0, "0x0110180110180105", "0x0110181F10180105")]
    [InlineData(0x1FD0, "0x0210180110180105", "0x0210180110180105")]
    public async Task A_list_follows_a_sub_object_unless_it_names_a_block(int list, string before, string after)
    {
        DeviceDocument document = await Open();
        CanOpenObject holder = Mapping(document, (ushort)list, before);

        ObjectStructure.MoveSubObject(document, document.ObjectDictionary.Objects[0x1018], 1, 0x1F).Apply();

        Defaults(holder).Should().Equal(after);
    }

    [Fact]
    public async Task Only_the_mappings_of_a_moved_sub_object_follow()
    {
        DeviceDocument document = await Open();
        CanOpenObject identity = document.ObjectDictionary.Objects[0x1018];
        CanOpenObject mapping = Mapping(document, 0x1A00, "0x10180120", "0x10180220", "0x10180020", "0x10180120");
        identity.ObjectLinks.Add(0x1018);
        StructureChange change = ObjectStructure.MoveSubObject(document, identity, 1, 0x1F);

        change.Apply();

        change.ReferencesFollowed.Should().Be(2);
        Defaults(mapping).Should().Equal("0x10181F20", "0x10180220", "0x10180020", "0x10181F20");
        identity.ObjectLinks.Should().Equal((ushort)0x1018);

        change.Revert();

        Defaults(mapping).Should().Equal("0x10180120", "0x10180220", "0x10180020", "0x10180120");
    }

    [Fact]
    public async Task A_mapping_entry_that_moves_and_names_itself_follows_in_its_copy()
    {
        DeviceDocument document = await Open();
        CanOpenObject mapping = Mapping(document, 0x1A00, "0x1A000120");
        CanOpenSubObject original = mapping.SubObjects[1];
        StructureChange change = ObjectStructure.MoveSubObject(document, mapping, 1, 3);

        change.Apply();

        mapping.SubObjects[3].DefaultValue.Should().Be("0x1A000320");

        change.Revert();

        mapping.SubObjects[1].Should().BeSameAs(original);
        original.DefaultValue.Should().Be("0x1A000120");
    }

    [Theory]
    [InlineData("lf.dcf", "0x61000010")]
    [InlineData("lf.eds", "0x20000010")]
    public async Task The_configured_value_follows_in_a_DCF_only(string file, string configured)
    {
        DeviceDocument document = await Open(file);
        CanOpenObject mapping = Mapping(document, 0x1A00, "0x20000010", null);
        mapping.SubObjects[1].ParameterValue = "0x20000010";
        mapping.SubObjects[2].ParameterValue = "0x20000010";
        StructureChange change = ObjectStructure.MoveObject(document, 0x2000, 0x6100);

        change.Apply();

        // One entry counts once, however many of its values follow.
        change.ReferencesFollowed.Should().Be(document.Configuration is null ? 1 : 2);
        mapping.SubObjects[1].DefaultValue.Should().Be("0x61000010");
        mapping.SubObjects[1].ParameterValue.Should().Be(configured);
        mapping.SubObjects[2].ParameterValue.Should().Be(configured);

        change.Revert();

        mapping.SubObjects[1].ParameterValue.Should().Be("0x20000010");
    }

    [Fact]
    public async Task Object_links_of_other_objects_and_of_the_moved_one_follow()
    {
        DeviceDocument document = await Open();
        CanOpenObject heartbeat = document.ObjectDictionary.Objects[0x1017];
        heartbeat.ObjectLinks.AddRange([(ushort)0x2000, (ushort)0x1018, (ushort)0x2000]);
        document.ObjectDictionary.Objects[0x2000].ObjectLinks.Add(0x2000);
        StructureChange change = ObjectStructure.MoveObject(document, 0x2000, 0x2100);

        change.Apply();

        change.ReferencesFollowed.Should().Be(3);
        heartbeat.ObjectLinks.Should().Equal((ushort)0x2100, (ushort)0x1018, (ushort)0x2100);
        document.ObjectDictionary.Objects[0x2100].ObjectLinks.Should().Equal((ushort)0x2100);

        change.Revert();

        heartbeat.ObjectLinks.Should().Equal((ushort)0x2000, (ushort)0x1018, (ushort)0x2000);
        document.ObjectDictionary.Objects[0x2000].ObjectLinks.Should().Equal((ushort)0x2000);
    }

    // The library writes a changed link as 0xNNNN; another notation would be lost, so it is left.
    [Theory]
    [InlineData("lf.eds", "0x200A", true)]
    [InlineData("lf.eds", "0x200a", false)]
    [InlineData("lf.eds", "8202", false)]
    [InlineData("lf.eds", "0x0000200A", false)]
    [InlineData("lf.dcf", "0x200A", true)]
    [InlineData("lf.dcf", "8202", false)]
    public async Task A_link_of_a_section_of_the_file_follows_when_it_is_written_as_the_library_writes_it(
        string file, string written, bool follows)
    {
        string text = await File.ReadAllTextAsync(TestFiles.PathOf(Path.Join("roundtrip", file)), TestContext.Current.CancellationToken);
        text = text.Replace("[2000]\n", "[200A]\nParameterName=Linked\nObjectType=0x7\nDataType=7\nAccessType=rw\n\n"
                + $"[1017ObjectLinks]\nObjectLinks=1\n1={written}\n\n[2000]\n", StringComparison.Ordinal)
            .Replace("SupportedObjects=1\n1=0x2000", "SupportedObjects=2\n1=0x2000\n2=0x200A", StringComparison.Ordinal);
        string directory = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;
        try
        {
            string path = Path.Join(directory, file);
            await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
            DeviceDocument document = await new DeviceDocumentService().OpenAsync(path, TestContext.Current.CancellationToken);
            CanOpenObject heartbeat = document.ObjectDictionary.Objects[0x1017];
            StructureChange change = ObjectStructure.MoveObject(document, 0x200A, 0x200B);

            change.Apply();

            change.ReferencesFollowed.Should().Be(follows ? 1 : 0);
            heartbeat.ObjectLinks.Should().Equal(follows ? (ushort)0x200B : (ushort)0x200A);

            change.Revert();

            heartbeat.ObjectLinks.Should().Equal((ushort)0x200A);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // The library reads the links up to the first gap; the others would be lost with the move.
    [Theory]
    [InlineData("lf.eds")]
    [InlineData("lf.dcf")]
    public async Task An_object_with_a_link_the_library_did_not_read_is_not_moved(string file)
    {
        string text = await File.ReadAllTextAsync(TestFiles.PathOf(Path.Join("roundtrip", file)), TestContext.Current.CancellationToken);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests");
        try
        {
            string path = Path.Join(directory.FullName, file);
            async Task<bool> CanMove(string links)
            {
                await File.WriteAllTextAsync(path, text.Replace("[2000]\n", links + "\n[2000]\n", StringComparison.Ordinal), TestContext.Current.CancellationToken);
                return ObjectStructure.CanMoveObject(await new DeviceDocumentService().OpenAsync(path, TestContext.Current.CancellationToken), 0x2000);
            }

            (await CanMove("[2000ObjectLinks]\nObjectLinks=2\n1=0x1017\n2=0x1018\n")).Should().BeTrue();
            (await CanMove("[2000ObjectLinks]\nObjectLinks=2\n1=0x1017\n3=0x1018\n")).Should().BeFalse();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // What is said about a link without making the text has to be what the text a save writes would say.
    [Theory]
    [InlineData("lf.eds")]
    [InlineData("lf.dcf")]
    public async Task Links_changed_since_the_file_was_read_follow_too(string file)
    {
        string text = await File.ReadAllTextAsync(TestFiles.PathOf(Path.Join("roundtrip", file)), TestContext.Current.CancellationToken);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests");
        try
        {
            string path = Path.Join(directory.FullName, file);
            await File.WriteAllTextAsync(
                path,
                text.Replace("[2000]\n", "[1017ObjectLinks]\nObjectLinks=2\n1=0x1018\n2=0x1000\n\n[2000]\n", StringComparison.Ordinal),
                TestContext.Current.CancellationToken);
            var service = new DeviceDocumentService();
            DeviceDocument document = await service.OpenAsync(path, TestContext.Current.CancellationToken);
            CanOpenObject heartbeat = document.ObjectDictionary.Objects[0x1017];
            ObjectLinkList.Change(document, heartbeat, [0x2000, 0x1000]).Apply();

            StructureChange change = ObjectStructure.MoveObject(document, 0x2000, 0x2100);
            change.Apply();

            change.ReferencesFollowed.Should().Be(1);
            heartbeat.ObjectLinks.Should().Equal((ushort)0x2100, (ushort)0x1000);
            service.GetPendingText(document).Text.Should().Contain("1=0x2100").And.Contain("2=0x1000");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}

using EdsDcfNet.Models;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Templates;

namespace EdsDcfStudio.Core.Tests.Objects;

public sealed class ObjectGroupTests
{
    private readonly DeviceDocumentService _service = new();

    private Task<DeviceDocument> OpenAsync(string file)
        => _service.OpenAsync(Path.Join(AppContext.BaseDirectory, "TestData", file), TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("sample-device.eds")]
    [InlineData("sample-node.dcf")]
    [InlineData("convert-device.xdd")]
    public async Task A_group_holds_the_chosen_objects_and_can_be_saved_and_read(string file)
    {
        DeviceDocument source = await OpenAsync(file);
        ushort[] indexes = [.. source.ObjectDictionary.Objects.Keys.OrderDescending().Take(3)];

        DeviceDocument group = ObjectGroup.Create(source, [.. indexes, indexes[0], 0x0FFF], "valve.eds");

        group.Format.Should().Be(DeviceDescriptionFormat.Eds);
        group.ObjectDictionary.Objects.Keys.Should().BeEquivalentTo(indexes);
        string directory = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;
        try
        {
            string path = Path.Join(directory, "valve.eds");
            await _service.SaveAsync(group, path, TestContext.Current.CancellationToken);
            DeviceDocument read = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

            read.FileInfo.Description.Should().Be($"Objects of {file}");
            read.ObjectDictionary.Objects.Keys.Should().BeEquivalentTo(indexes);
            foreach (ushort index in indexes)
            {
                read.ObjectDictionary.Objects[index].SubObjects.Keys.Should().Equal(source.ObjectDictionary.Objects[index].SubObjects.Keys);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task What_a_node_was_configured_with_is_not_in_a_group()
    {
        DeviceDocument source = await OpenAsync("sample-node.dcf");
        CanOpenObject configured = source.ObjectDictionary.Objects.Values.First(o => o.SubObjects.Count == 0);
        configured.ParameterValue = "7";

        CanOpenObject copy = ObjectGroup.Create(source, [configured.Index], "group.eds").ObjectDictionary.Objects[configured.Index];

        copy.ParameterValue.Should().BeNull();
        copy.DefaultValue.Should().Be(configured.DefaultValue);
        configured.ParameterValue.Should().Be("7", "the source is not changed");
    }

    [Fact]
    public async Task The_links_of_an_object_are_not_in_a_group()
    {
        DeviceDocument source = await OpenAsync("sample-device.eds");
        source.ObjectDictionary.Objects[0x1017].ObjectLinks.Add(0x1018);

        CanOpenObject copy = ObjectGroup.Create(source, [0x1017], "group.eds").ObjectDictionary.Objects[0x1017];

        copy.ObjectLinks.Should().BeEmpty("they can name objects that are not in the group");
        source.ObjectDictionary.Objects[0x1017].ObjectLinks.Should().Equal(0x1018);
    }

    // In an EDS they are keys the format does not know, not the configuration of a node.
    [Fact]
    public async Task File_names_an_EDS_states_for_an_object_stay_in_a_group()
    {
        string directory = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;
        try
        {
            string text = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "TestData", "sample-device.eds"), TestContext.Current.CancellationToken);
            string path = Path.Join(directory, "device.eds");
            await File.WriteAllTextAsync(path, text.Replace("[1017]", "[1017]\nUploadFile=firmware.bin", StringComparison.Ordinal), TestContext.Current.CancellationToken);
            DeviceDocument source = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

            string groupPath = Path.Join(directory, "group.eds");
            await _service.SaveAsync(ObjectGroup.Create(source, [0x1017], "group.eds"), groupPath, TestContext.Current.CancellationToken);

            (await File.ReadAllTextAsync(groupPath, TestContext.Current.CancellationToken)).Should().Contain("UploadFile=firmware.bin");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Objects_of_a_template_are_inserted_where_the_document_has_none()
    {
        DeviceDocument target = await OpenAsync("sample-device.eds");
        DeviceDocument template = DeviceTemplates.All.Single(t => t.DeviceProfile == 402).ReadDocument();
        string? heartbeat = target.ObjectDictionary.Objects[0x1017].DefaultValue;
        int before = target.ObjectDictionary.Objects.Count;

        IReadOnlyList<InsertableObject> offered = ObjectGroup.Offer(target, template);
        offered.Select(o => o.Index).Should().BeInAscendingOrder();
        offered.Single(o => o.Index == 0x1018).IsPresent.Should().BeTrue();
        offered.Single(o => o.Index == 0x6060).IsPresent.Should().BeFalse();

        TakeOverChange change = ObjectGroup.PrepareInsert(target, template, [0x1018, 0x6060, 0x6061], _service.GetPendingText);

        change.Indexes.Should().BeEquivalentTo(new ushort[] { 0x6060, 0x6061 });
        change.Refused.Should().BeEmpty();
        target.ObjectDictionary.Objects.Should().HaveCount(before, "it is only prepared");

        change.Apply();
        target.ObjectDictionary.Objects.Should().HaveCount(before + 2);
        target.ObjectDictionary.OptionalObjects.Should().Contain((ushort)0x6060);
        target.ObjectDictionary.Objects[0x1017].DefaultValue.Should().Be(heartbeat);
        _service.GetPendingText(target).Text.Should().Contain("[6060]").And.Contain("[6061]");

        change.Revert();
        target.ObjectDictionary.Objects.Should().HaveCount(before);
        _service.GetPendingText(target).Text.Should().Be(target.SourceText);
    }

    [Fact]
    public async Task Objects_of_an_XDD_are_inserted_into_a_DCF()
    {
        DeviceDocument target = await OpenAsync("sample-node.dcf");
        DeviceDocument source = await OpenAsync("convert-device.xdd");
        ObjectStructure.RemoveObject(target, 0x2000).Apply();
        ObjectStructure.RemoveObject(target, 0x6040).Apply();
        ushort[] missing = [.. ObjectGroup.Offer(target, source).Where(o => !o.IsPresent).Select(o => o.Index)];
        missing.Should().Equal(0x2000, 0x6040);

        TakeOverChange change = ObjectGroup.PrepareInsert(target, source, missing, _service.GetPendingText);

        change.Indexes.Should().BeEquivalentTo(missing);
    }

    [Theory]
    [InlineData("sample-node.dcf", "7")]
    [InlineData("sample-device.eds", null)]
    public async Task Configured_values_come_along_from_one_DCF_into_another_only(string file, string? expected)
    {
        DeviceDocument target = await OpenAsync(file);
        DeviceDocument source = await OpenAsync("sample-node.dcf");
        source.ObjectDictionary.Objects[0x2000].ParameterValue = "7";
        ObjectStructure.RemoveObject(target, 0x2000).Apply();

        ObjectGroup.PrepareInsert(target, source, [0x2000], _service.GetPendingText).Apply();

        target.ObjectDictionary.Objects[0x2000].ParameterValue.Should().Be(expected);
    }
}

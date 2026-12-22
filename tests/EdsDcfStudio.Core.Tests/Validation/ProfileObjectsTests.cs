using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Tests.Validation;

public sealed class ProfileObjectsTests
{
    private readonly DeviceDocumentService _service = new();

    private static DeviceTemplate Template(string id) => DeviceTemplates.All.Single(t => t.Id == id);

    private ProfileObjectList Read(DeviceDocument document)
        => ProfileObjects.Read(document, _service.GetPendingText(document).Text)!;

    public static TheoryData<string> ProfileTemplates => [.. DeviceTemplates.All.Where(t => t.DeviceProfile is not null).Select(t => t.Id)];

    [Theory]
    [MemberData(nameof(ProfileTemplates))]
    public void A_template_of_a_profile_lacks_no_required_object(string id)
    {
        ProfileObjectList list = Read(Template(id).ReadDocument());

        list.Profiles.Should().Equal((ushort)Template(id).DeviceProfile!.Value);
        list.Objects.Should().NotBeEmpty().And.NotContain(o => o.IsRequired && !o.IsPresent);
        list.Objects.Where(o => o.IsPresent).Should().OnlyContain(o => o.Name != null && o.Template == null);
    }

    [Fact]
    public void A_missing_object_has_the_name_and_the_template_it_can_come_from()
    {
        DeviceDocument document = Template("cia402").ReadDocument();
        string name = document.ObjectDictionary.Objects[0x6040].ParameterName;
        document.ObjectDictionary.OptionalObjects.Remove(0x6040);
        document.ObjectDictionary.Objects.Remove(0x6040);

        ProfileObject missing = Read(document).Objects.Single(o => o is { IsRequired: true, IsPresent: false });

        (missing.Index, missing.Profile, missing.Name, missing.Template).Should().Be(((ushort)0x6040, (ushort)402, name, Template("cia402")));
    }

    [Fact]
    public void Missing_objects_of_several_templates_are_added_in_one_change()
    {
        DeviceDocument document = Template("cia402").ReadDocument();
        ProfileObject[] offered = [.. Read(document).Objects.Where(o => o.Template is not null)];
        offered.Select(o => o.Template!.Id).Distinct().Should().HaveCountGreaterThan(1);
        string before = _service.GetPendingText(document).Text!;

        TakeOverChange change = ProfileObjects.PrepareInsert(document, offered, _service.GetPendingText);
        change.Apply();

        change.Taken.Should().HaveCount(offered.Length);
        Read(document).Objects.Where(o => offered.Any(a => a.Index == o.Index)).Should().OnlyContain(o => o.IsPresent);

        change.Revert();
        _service.GetPendingText(document).Text.Should().Be(before);
    }

    [Fact]
    public void An_object_without_a_template_is_not_added()
    {
        DeviceDocument document = Template("cia401").ReadDocument();
        ProfileObject unknown = Read(document).Objects.First(o => o is { IsPresent: false, Template: null });

        ProfileObjects.PrepareInsert(document, [unknown], _service.GetPendingText).Taken.Should().BeEmpty();
    }

    [Fact]
    public void A_device_without_a_known_profile_has_no_profile_objects()
        => Read(DeviceTemplates.Generic.ReadDocument()).Objects.Should().BeEmpty();

    [Fact]
    public async Task An_XDD_is_not_evaluated()
    {
        DeviceDocument document = await _service.OpenAsync(TestFiles.PathOf("convert-device.xdd"), TestContext.Current.CancellationToken);

        ProfileObjects.Read(document, _service.GetSourceText(document)).Should().BeNull();
        ProfileObjects.Read(Template("cia401").ReadDocument(), null).Should().BeNull();
    }
}

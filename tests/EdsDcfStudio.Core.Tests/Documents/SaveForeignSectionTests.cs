using EdsDcfNet;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>Sections of a vendor whose names begin like those of an object's sections are not the object's.</summary>
public sealed class SaveForeignSectionTests : IDisposable
{
    private const string Foreign = "[1017Subnet]\r\nAddress=private\r\n";

    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));
    private readonly DeviceDocumentService _service = new();

    public SaveForeignSectionTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public async Task Removing_an_object_keeps_a_section_that_only_looks_like_one_of_its_sub_objects()
    {
        string path = await SampleWith(Foreign);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);

        ObjectStructure.RemoveObject(opened, 0x1017).Apply();
        await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        opened.DataSheet!.AdditionalSections.Should().ContainKey("1017Subnet");
        string saved = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        saved.Should().Contain("[1017Subnet]").And.Contain("Address=private").And.NotContain("[1017]");

        DeviceDocument reopened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        reopened.ObjectDictionary.Objects.Should().NotContainKey(0x1017);
        reopened.DataSheet!.AdditionalSections["1017Subnet"].Should().Contain("Address", "private");
    }

    [Fact]
    public async Task Nothing_but_the_lines_of_the_removed_object_change()
    {
        string path = await SampleWith(string.Empty);
        string withForeign = await SampleWith(Foreign, "foreign.eds");

        string without = await SaveWithout1017(path);
        string with = await SaveWithout1017(withForeign);

        // The foreign section is the one difference between the two files before and after.
        with.Replace(Foreign, string.Empty, StringComparison.Ordinal).Should().Be(without);
        with.Should().Contain(Foreign);
    }

    [Fact]
    public async Task Undoing_the_removal_gives_the_file_back()
    {
        string path = await SampleWith(Foreign);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        StructureChange change = ObjectStructure.RemoveObject(opened, 0x1017);

        change.Apply();
        change.Revert();

        _service.GetPendingText(opened).Text.Should().Be(opened.SourceText);
    }

    [Theory]
    [InlineData("1017sub1")]
    [InlineData("1017sub01")]
    [InlineData("1017SUB0a")]
    [InlineData("1017Name")]
    [InlineData("1017value")]
    [InlineData("1017DENOTATION")]
    [InlineData("1017ObjectLinks")]
    public async Task A_section_of_the_object_goes_with_it(string section)
    {
        DeviceDocument opened = await _service.OpenAsync(await SampleWith(string.Empty), TestContext.Current.CancellationToken);
        opened.DataSheet!.AdditionalSections[section] = [];

        ObjectStructure.RemoveObject(opened, 0x1017).Apply();

        opened.DataSheet.AdditionalSections.Should().NotContainKey(section);
    }

    [Theory]
    [InlineData("1017Subnet")]
    [InlineData("1017sub")]
    [InlineData("1017sub001")]
    [InlineData("1017sub1x")]
    [InlineData("1017subG")]
    [InlineData("1017sub 1")]
    [InlineData("1017Names")]
    [InlineData("1017ValueX")]
    [InlineData("1017DenotationX")]
    [InlineData("1017ObjectLinksOld")]
    public async Task A_section_that_only_looks_like_one_of_the_object_stays(string section)
    {
        DeviceDocument opened = await _service.OpenAsync(await SampleWith(string.Empty), TestContext.Current.CancellationToken);
        opened.DataSheet!.AdditionalSections[section] = [];

        ObjectStructure.RemoveObject(opened, 0x1017).Apply();

        opened.DataSheet.AdditionalSections.Should().ContainKey(section);
    }

    [Fact]
    public async Task Moving_an_object_leaves_the_look_alike_at_the_old_index()
    {
        string path = await SampleWith(Foreign);
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        ObjectStructure.CanMoveObject(opened, 0x1017).Should().BeTrue();

        ObjectStructure.MoveObject(opened, 0x1017, 0x2001).Apply();
        await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        string saved = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        saved.Should().Contain("[1017Subnet]").And.Contain("Address=private").And.Contain("[2001]").And.NotContain("[1017]");
    }

    [Fact]
    public async Task A_look_alike_takes_neither_an_index_nor_a_sub_index()
    {
        DeviceDocument opened = await _service.OpenAsync(await SampleWith(string.Empty), TestContext.Current.CancellationToken);
        opened.DataSheet!.AdditionalSections["2001Subnet"] = [];
        opened.DataSheet.AdditionalSections["1018sub005"] = [];

        StructureInput.CheckIndex("2001", opened, CanOpenObjectType.Var).Problem.Should().Be(IndexProblem.None);
        StructureInput.CheckSubIndex("5", opened, opened.ObjectDictionary.Objects[0x1018]).Problem.Should().Be(SubIndexProblem.None);
    }

    private async Task<string> SampleWith(string appended, string name = "device.eds")
    {
        string path = Path.Join(_directory, name);
        string sample = await File.ReadAllTextAsync(TestFiles.SampleEds, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(path, sample.ReplaceLineEndings("\r\n") + "\r\n" + appended, TestContext.Current.CancellationToken);
        return path;
    }

    private async Task<string> SaveWithout1017(string path)
    {
        DeviceDocument opened = await _service.OpenAsync(path, TestContext.Current.CancellationToken);
        ObjectStructure.RemoveObject(opened, 0x1017).Apply();
        DeviceDocument saved = await _service.SaveAsync(opened, path, TestContext.Current.CancellationToken);

        // The time of the save may differ between two saves.
        return string.Join("\r\n", saved.SourceText!.Split("\r\n").Where(l => !l.StartsWith("Modification", StringComparison.Ordinal)));
    }
}

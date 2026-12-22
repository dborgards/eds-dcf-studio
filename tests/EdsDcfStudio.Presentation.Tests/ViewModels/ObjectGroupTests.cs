using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class ObjectGroupTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string Target(string fileName) => Path.Join(_directory, fileName);

    private static async Task<Harness> OpenAsync(string file = "sample-device.eds", string? saveTo = null)
    {
        var harness = new Harness(saveTo: saveTo);
        await harness.Main.OpenFileAsync(Harness.TestFile(file));
        return harness;
    }

    private static InsertObjectsViewModel Page(Harness harness)
        => harness.Main.InsertForm ?? throw new InvalidOperationException("The page is not open.");

    [Fact]
    public async Task Objects_of_a_template_are_inserted_in_one_step_that_can_be_undone()
    {
        Harness harness = await OpenAsync();
        int before = harness.Document.ObjectCount;
        harness.Main.InsertObjectsCommand.Execute(null);
        InsertObjectsViewModel page = Page(harness);
        (harness.Main.ShowInsertPage, harness.Main.ShowDocument).Should().Be((true, false));
        page.Title.Should().Be("Insert objects into sample-device.eds");

        page.SelectedSource = page.Sources.First(s => s.Name.StartsWith("CiA 402", StringComparison.Ordinal));
        page.InsertCommand.CanExecute(null).Should().BeFalse("a template has nothing ticked");
        page.Objects.Single(o => o.IndexText == "0x1018").CanInsert.Should().BeFalse();
        page.Objects.Single(o => o.IndexText == "0x6060").IsSelected = true;
        page.Objects.Single(o => o.IndexText == "0x6061").IsSelected = true;
        page.SubmitText.Should().Be("Insert (2)");
        page.InsertCommand.Execute(null);

        harness.Main.ShowDocument.Should().BeTrue();
        harness.Document.ObjectCount.Should().Be(before + 2);
        harness.Document.SelectedEntry!.FullAddress.Should().Be("0x6060");
        harness.Main.StatusText.Should().Be("Objects inserted into sample-device.eds: 2. Not saved yet.");

        harness.Main.UndoCommand.Execute(null);
        harness.Document.ObjectCount.Should().Be(before);
        harness.Document.IsModified.Should().BeFalse();
        harness.Main.StatusText.Should().Be("Inserted objects taken out of sample-device.eds again: 2.");
    }

    [Fact]
    public async Task A_selection_is_saved_as_a_group_and_inserted_into_another_file()
    {
        string path = Target("drive.eds");
        Harness harness = await OpenAsync("pdo-drive.eds", path);
        harness.Main.SaveObjectGroupCommand.CanExecute(null).Should().BeFalse("nothing is selected");
        harness.Document.IsTableView = true;
        ObjectEntryViewModel[] chosen = [.. harness.Document.Rows.Where(r => r.FullAddress.StartsWith("0x606", StringComparison.Ordinal))];
        chosen.Should().HaveCountGreaterThan(1);
        harness.Document.SelectRows(chosen);
        int objects = chosen.Select(r => r.Index).Distinct().Count();

        await harness.Main.SaveObjectGroupCommand.ExecuteAsync(null);

        harness.FilePicker.SuggestedFileName.Should().Be("pdo-drive-objects.eds");
        harness.Main.StatusText.Should().Be($"Object group saved as drive.eds. Objects: {objects}.");
        harness.Main.Documents.Should().ContainSingle("the group is not opened");
        harness.Document.IsModified.Should().BeFalse();

        await harness.Main.OpenFileAsync(Harness.TestFile("sample-device.eds"));
        int before = harness.Document.ObjectCount;
        harness.Main.InsertObjectsCommand.Execute(null);
        harness.FilePicker.OpenPath = path;
        await Page(harness).ChooseFileCommand.ExecuteAsync(null);
        await Page(harness).ChooseFileCommand.ExecuteAsync(null);

        Page(harness).Sources.Should().HaveCount(DeviceTemplates.All.Count + 1, "one file replaces the other");
        Page(harness).SelectedSource.Name.Should().Be("drive.eds");
        Page(harness).Objects.Should().OnlyContain(o => o.IsSelected, "the objects of a chosen file are meant");
        Page(harness).InsertCommand.Execute(null);
        harness.Document.ObjectCount.Should().Be(before + objects);
    }

    [Theory]
    [InlineData("group.xdd", "Not saved: the file keeps its format, so the name must end in .eds.")]
    [InlineData("open.eds", "Not saved: open.eds is open. Choose another name or close it first.")]
    public async Task A_group_does_not_replace_an_open_file_and_is_always_an_EDS(string name, string status)
    {
        string path = Target(name);
        File.Copy(Harness.TestFile("sample-device.eds"), Target("open.eds"));
        byte[] content = File.ReadAllBytes(Target("open.eds"));
        var harness = new Harness(saveTo: path);
        await harness.Main.OpenFileAsync(Target("open.eds"));
        harness.Document.IsTableView = true;
        harness.Document.SelectRows([.. harness.Document.Rows.Take(2)]);

        await harness.Main.SaveObjectGroupCommand.ExecuteAsync(null);

        harness.Main.StatusText.Should().Be(status);
        File.ReadAllBytes(Target("open.eds")).Should().Equal(content);
        File.Exists(Target("group.xdd")).Should().BeFalse();
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_is_refused_on_the_page()
    {
        Harness harness = await OpenAsync();
        harness.Main.InsertObjectsCommand.Execute(null);
        InsertObjectsViewModel page = Page(harness);
        InsertSourceViewModel source = page.SelectedSource;
        harness.FilePicker.OpenPath = Target("missing.eds");

        await page.ChooseFileCommand.ExecuteAsync(null);

        page.FileError.Should().StartWith("missing.eds could not be read:");
        page.SelectedSource.Should().BeSameAs(source);
        page.CancelCommand.Execute(null);
        harness.Main.ShowDocument.Should().BeTrue();
    }

    [Fact]
    public async Task Everything_or_nothing_can_be_ticked_and_an_own_copy_offers_nothing()
    {
        Harness harness = await OpenAsync();
        harness.Main.InsertObjectsCommand.Execute(null);
        InsertObjectsViewModel page = Page(harness);
        page.SelectedSource = page.Sources.First(s => s.Name.StartsWith("CiA 402", StringComparison.Ordinal));

        page.SelectAllCommand.Execute(null);
        page.Objects.Should().OnlyContain(o => o.IsSelected != o.IsPresent);
        page.SelectNoneCommand.Execute(null);
        page.Objects.Should().NotContain(o => o.IsSelected);

        harness.FilePicker.OpenPath = Harness.TestFile("sample-device.eds");
        await page.ChooseFileCommand.ExecuteAsync(null);
        page.HasNothingMissing.Should().BeTrue();
        (page.InsertCommand.CanExecute(null), page.SelectAllCommand.CanExecute(null)).Should().Be((false, false));
    }

    [Fact]
    public async Task An_XDD_gives_objects_and_takes_some_that_a_save_keeps()
    {
        string path = Target("group.eds");
        Harness harness = await OpenAsync("convert-device.xdd", path);
        harness.Document.SelectedNode = harness.Document.Rows[0];

        await harness.Main.SaveObjectGroupCommand.ExecuteAsync(null);

        File.Exists(path).Should().BeTrue();

        int before = harness.Document.ObjectCount;
        harness.Main.InsertObjectsCommand.Execute(null);
        InsertObjectsViewModel page = Page(harness);
        page.SelectedSource = page.Sources.Single(s => s.Name.StartsWith("CiA 402", StringComparison.Ordinal));
        page.Objects.Single(o => o.IndexText == "0x6060").IsSelected = true;
        page.InsertCommand.Execute(null);

        harness.Document.ObjectCount.Should().Be(before + 1);
        new DeviceDocumentService().GetPendingText(harness.Document.Document).Error.Should().BeNull("the XML file can hold the object");
    }
}

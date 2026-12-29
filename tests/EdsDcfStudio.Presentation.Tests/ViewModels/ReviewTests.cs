using EdsDcfStudio.Core.Examples;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class ReviewTests
{
    [Fact]
    public async Task Review_allows_inspection_but_protects_the_source()
    {
        var harness = new Harness(pickedFile: Harness.TestFile("sample-node.dcf"));
        await harness.Main.OpenReviewCommand.ExecuteAsync(null);
        harness.Document.IsReview.Should().BeTrue();
        harness.Document.History.IsEditable.Should().BeFalse();
        harness.Document.CanAddObject.Should().BeFalse();
        harness.Main.WindowTitle.Should().Contain("Read only");
        harness.Main.CanSaveAs.Should().BeFalse();
        harness.Main.CanSave.Should().BeFalse();
        harness.Main.ExportReportCommand.CanExecute(null).Should().BeTrue();
        harness.Document.GoTo(0x1018, 1).Should().BeTrue();
        await harness.Main.OpenCommand.ExecuteAsync(null);
        harness.Document.History.IsEditable.Should().BeFalse();
    }

    [Fact]
    public async Task Reviewing_an_already_editable_tab_does_not_discard_work()
    {
        var harness = new Harness(pickedFile: Harness.TestFile("sample-device.eds"));
        await harness.Main.OpenCommand.ExecuteAsync(null);
        await harness.Main.OpenReviewCommand.ExecuteAsync(null);
        harness.Main.StatusText.Should().Contain("editable tab");
        harness.Document.History.IsEditable.Should().BeTrue();
        harness.Main.CanSaveAs.Should().BeTrue();
    }

    [Fact]
    public async Task Replacing_a_reviewed_file_from_another_tab_explains_the_lock()
    {
        string path = Harness.TestFile("sample-node.dcf");
        var harness = new Harness(pickedFile: path, saveTo: path);
        await harness.Main.OpenReviewCommand.ExecuteAsync(null);
        await harness.Main.OpenFileAsync(Harness.TestFile("sample-nodeid.dcf"));
        await harness.Main.SaveAsCommand.ExecuteAsync(null);
        harness.Main.StatusText.Should().Contain("read-only tab").And.Contain("sample-node.dcf");
    }

    [Theory]
    [InlineData("Invalid", 1)]
    [InlineData("Drive", 1)]
    [InlineData("Valve", 1)]
    [InlineData("Compare", 2)]
    [InlineData("Safety", 1)]
    [InlineData("Network", 2)]
    [InlineData("Migrate", 3)]
    public void Examples_are_independent_copies(string name, int count)
    {
        string[] first = ExampleProject.Create(name);
        string[] second = ExampleProject.Create(name);
        try
        {
            first.Should().HaveCount(count);
            second.Should().OnlyContain(f => File.Exists(f));
            File.WriteAllText(first[0], "changed");
            File.ReadAllText(second[0]).Should().Contain("[DeviceInfo]");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(first[0])!, true);
            Directory.Delete(Path.GetDirectoryName(second[0])!, true);
        }
    }

    [Fact]
    public async Task An_example_is_saved_to_a_place_of_its_own_and_is_named_nowhere()
    {
        DirectoryInfo kept = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests");
        string target = Path.Join(kept.FullName, "mine.eds");
        var harness = new Harness();
        harness.FilePicker.SavePath = target;
        await harness.Main.ExampleCommand.ExecuteAsync("Invalid");
        DocumentViewModel tab = harness.Main.ActiveDocument!;
        string example = tab.Document.FilePath!;
        string before = File.ReadAllText(example);
        try
        {
            tab.IsExample.Should().BeTrue();
            harness.Main.RecentFiles.Should().BeEmpty();
            harness.Main.SaveSession();
            harness.Store.Current.Session.Should().BeNull();

            tab.GoTo(0x1000, null);
            ObjectFieldViewModel name = tab.SelectedEntry!.NameField;
            name.BeginEdit();
            name.EditText = "Renamed";
            name.Commit().Should().BeTrue();
            await harness.Main.SaveCommand.ExecuteAsync(null);

            File.ReadAllText(target).Should().Contain("Renamed");
            File.ReadAllText(example).Should().Be(before);
            (tab.IsExample, tab.IsModified, tab.Title).Should().Be((false, false, "mine.eds"));
            harness.Main.RecentFiles.Select(r => r.FilePath).Should().Equal(target);
            harness.Store.Current.Session!.Documents.Select(d => d.FilePath).Should().Equal(target);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(example)!, true);
            kept.Delete(recursive: true);
        }
    }
}

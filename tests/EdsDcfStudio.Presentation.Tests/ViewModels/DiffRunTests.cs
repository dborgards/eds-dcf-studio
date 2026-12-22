using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Presentation.Services;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

/// <summary>The application started with <c>--diff LEFT RIGHT</c>, for example by git difftool.</summary>
public sealed class DiffRunTests : IDisposable
{
    private readonly TempFiles _files = new();

    public void Dispose() => _files.Dispose();

    private static string Eds => Harness.TestFile("sample-device.eds");

    private static string Dcf => Harness.TestFile("sample-node.dcf");

    private static Task StartAsync(Harness harness, params string[] args) => harness.Main.StartAsync(StartupArguments.Parse(args));

    // git keeps the file name: the old version is in a temporary folder of its own.
    private string OldVersion()
    {
        string path = Path.Join(_files.Directory, "sample-device.eds");
        File.WriteAllText(path, File.ReadAllText(Eds).Replace("ProductName=", "ProductName=Old ", StringComparison.Ordinal));
        return path;
    }

    [Fact]
    public async Task Two_files_are_compared_without_being_opened()
    {
        var harness = new Harness();
        string old = OldVersion();

        await StartAsync(harness, "--diff", old, Eds);

        harness.Main.IsShowingCompare.Should().BeTrue();
        harness.Main.Documents.Should().BeEmpty();
        harness.Main.Compare.Left!.Path.Should().Be(old);
        harness.Main.Compare.Right!.Path.Should().Be(Path.GetFullPath(Eds));
        harness.Main.Compare.Rows.Should().ContainSingle();
    }

    [Fact]
    public async Task The_session_is_not_brought_back_and_what_is_stored_stays()
    {
        var before = new Harness();
        await before.Main.OpenFileAsync(Dcf);
        AppSettings stored = before.Store.Current;
        var harness = new Harness(stored: stored);

        await StartAsync(harness, "--diff", OldVersion(), Eds);
        harness.Main.Documents.Should().BeEmpty();
        await harness.Main.OpenFileAsync(Eds);
        harness.Main.SaveSession();

        harness.Main.Documents.Should().ContainSingle();
        harness.Store.Current.Session.Should().Be(stored.Session);
        harness.Store.Current.RecentFiles.Should().Equal(stored.RecentFiles);
    }

    [Fact]
    public async Task A_recent_file_that_is_gone_stays_in_the_stored_list()
    {
        string gone = Path.Join(_files.Directory, "gone.eds");
        var harness = new Harness(stored: new AppSettings { RecentFiles = [gone] });
        await StartAsync(harness, "--diff", OldVersion(), Eds);

        await harness.Main.OpenRecentCommand.ExecuteAsync(harness.Main.RecentFiles.Single());

        harness.Main.RecentFiles.Should().BeEmpty();
        harness.Store.Current.RecentFiles.Should().Equal(gone);
    }

    [Theory]
    [InlineData("/dev/null")]
    [InlineData("nul")]
    [InlineData(@"\\.\NUL")]
    [InlineData("//./nul")]
    public async Task A_file_that_was_added_or_deleted_has_nothing_to_compare_with(string none)
    {
        var added = new Harness();
        await StartAsync(added, "--diff", none, Eds);
        var deleted = new Harness();
        await StartAsync(deleted, "--diff", Eds, none);

        added.Main.Compare.Left.Should().BeNull();
        added.Main.Compare.Right!.Title.Should().Be("sample-device.eds");
        deleted.Main.Compare.Right.Should().BeNull();
        added.Main.StatusText.Should().Be("There is no other version of sample-device.eds to compare with: the file was added or deleted.");
        deleted.Main.StatusText.Should().Be(added.Main.StatusText);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_is_named()
    {
        var harness = new Harness();

        await StartAsync(harness, "--diff", Path.Join(_files.Directory, "gone.eds"), Eds);

        harness.Main.Compare.HasResult.Should().BeFalse();
        harness.Main.Compare.ErrorText.Should().Contain("gone.eds");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public async Task Another_number_of_files_says_how_to_call_it(int count)
    {
        var harness = new Harness();

        await StartAsync(harness, ["--diff", .. Enumerable.Repeat(Eds, count)]);

        harness.Main.IsShowingCompare.Should().BeTrue();
        harness.Main.StatusText.Should().Be("A comparison needs two files: --diff LEFT RIGHT");
    }

    [Fact]
    public async Task Without_the_option_the_files_are_opened_after_the_session()
    {
        var before = new Harness();
        await before.Main.OpenFileAsync(Dcf);
        var harness = new Harness(stored: before.Store.Current);

        await StartAsync(harness, " ", Eds);

        harness.Main.Documents.Select(d => d.Title).Should().Equal("sample-node.dcf", "sample-device.eds");
        harness.Main.IsShowingCompare.Should().BeFalse();
    }
}

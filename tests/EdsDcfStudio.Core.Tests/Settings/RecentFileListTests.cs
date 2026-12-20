using EdsDcfStudio.Core.Settings;

namespace EdsDcfStudio.Core.Tests.Settings;

public sealed class RecentFileListTests
{
    private static string File(string name) => Path.Combine(Path.GetTempPath(), "recent", name);

    [Fact]
    public void The_file_used_last_comes_first_and_is_listed_once()
    {
        IReadOnlyList<string> files = [];

        files = RecentFileList.Add(files, File("a.eds"));
        files = RecentFileList.Add(files, File("b.dcf"));
        files = RecentFileList.Add(files, File("a.eds"));

        files.Should().Equal(File("a.eds"), File("b.dcf"));
    }

    [Fact]
    public void The_list_is_bounded_and_drops_the_oldest_file()
    {
        IReadOnlyList<string> files = [];
        for (int i = 0; i < RecentFileList.Capacity + 3; i++)
        {
            files = RecentFileList.Add(files, File($"device{i}.eds"));
        }

        files.Should().HaveCount(RecentFileList.Capacity);
        files[0].Should().Be(File($"device{RecentFileList.Capacity + 2}.eds"));
        files.Should().NotContain(File("device0.eds"));
    }

    [Fact]
    public void A_relative_path_is_stored_as_a_full_path()
    {
        RecentFileList.Add([], "device.eds").Should().Equal(Path.GetFullPath("device.eds"));
    }

    [Fact]
    public void A_file_can_be_taken_off_the_list()
    {
        IReadOnlyList<string> files = RecentFileList.Add(RecentFileList.Add([], File("a.eds")), File("b.dcf"));

        RecentFileList.Remove(files, File("b.dcf")).Should().Equal(File("a.eds"));
    }
}

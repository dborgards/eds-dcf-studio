using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>Whether two paths name one file.</summary>
public sealed class FilePathsTests : IDisposable
{
    private readonly string _folder = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public FilePathsTests() => Directory.CreateDirectory(Path.Join(_folder, "sub"));

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string At(params string[] parts) => Path.Join([_folder, .. parts]);

    [Fact]
    public void Relative_segments_do_not_make_another_file()
    {
        FilePaths.AreSameFile(At("sub", "a.eds"), At("sub", "..", "sub", ".", "a.eds")).Should().BeTrue();
        FilePaths.AreSameFile(At("sub", "a.eds"), At("a.eds")).Should().BeFalse();
    }

    [Fact]
    public void Case_counts_where_the_file_system_counts_it()
        => FilePaths.AreSameFile(At("a.eds"), At("A.EDS")).Should().Be(!OperatingSystem.IsLinux());

    [Fact]
    public void A_link_to_a_file_or_a_folder_is_what_it_points_to()
    {
        File.WriteAllText(At("sub", "a.eds"), "x");
        try
        {
            File.CreateSymbolicLink(At("file.json"), Path.Join("sub", "a.eds"));
            Directory.CreateSymbolicLink(At("folder"), At("sub"));
            File.CreateSymbolicLink(At("chain.json"), At("file.json"));
            File.CreateSymbolicLink(At("loop"), At("loop"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("This account cannot create symbolic links: " + ex.Message);
        }

        FilePaths.AreSameFile(At("file.json"), At("sub", "a.eds")).Should().BeTrue();
        FilePaths.AreSameFile(At("chain.json"), At("sub", "a.eds")).Should().BeTrue();
        FilePaths.AreSameFile(At("folder", "a.eds"), At("sub", "a.eds")).Should().BeTrue();
        FilePaths.AreSameFile(At("folder", "new.eds"), At("sub", "new.eds")).Should().BeTrue("a file that is not there yet");
        FilePaths.AreSameFile(At("loop"), At("sub", "a.eds")).Should().BeFalse("a loop leads nowhere");
    }
}

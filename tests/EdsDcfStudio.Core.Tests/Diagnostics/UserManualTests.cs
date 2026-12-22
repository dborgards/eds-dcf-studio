using EdsDcfStudio.Core.Diagnostics;

namespace EdsDcfStudio.Core.Tests.Diagnostics;

public sealed class UserManualTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string Place(params string[] path)
    {
        string file = Path.Join([_root, .. path]);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, string.Empty);
        return file;
    }

    [Theory]
    [InlineData("de", "EdsDcf-Studio-Handbuch-de.pdf")]
    [InlineData("en", "EdsDcf-Studio-Manual-en.pdf")]
    [InlineData("ja", "EdsDcf-Studio-Manual-en.pdf")]
    public void German_has_its_own_manual_and_every_other_language_the_English_one(string language, string fileName)
    {
        UserManual.FileName(language).Should().Be(fileName);
        UserManual.Online(language).Should().Be(new Uri("https://studio.eds-dcf.net/manual/" + fileName));
    }

    [Fact]
    public void The_manual_is_found_beside_the_executable()
    {
        string file = Place("Manual", "EdsDcf-Studio-Manual-en.pdf");

        UserManual.Find(_root, "en").Should().Be(file);
    }

    [Fact]
    public void The_manual_is_found_in_the_resources_of_a_macOS_bundle()
    {
        string file = Place("Contents", "Resources", "Manual", "EdsDcf-Studio-Handbuch-de.pdf");

        UserManual.Find(Path.Join(_root, "Contents", "MacOS"), "de").Should().Be(file);
    }

    [Fact]
    public void An_executable_that_was_copied_alone_has_no_manual()
        => UserManual.Find(_root, "en").Should().BeNull();
}

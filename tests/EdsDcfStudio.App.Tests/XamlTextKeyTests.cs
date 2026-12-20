using System.Text.RegularExpressions;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.App.Tests;

/// <summary>
/// <c>{l:Tr Some_Key}</c> is checked by nobody at compile time: a typo would ship as
/// <c>!Some_Key!</c> on screen. This reads the views' sources and checks every key.
/// </summary>
public sealed partial class XamlTextKeyTests
{
    [Fact]
    public void Every_text_key_used_in_a_view_exists()
    {
        string appDirectory = Path.Combine(RepositoryRoot(), "src", "EdsDcfStudio.App");

        var used = Directory.EnumerateFiles(appDirectory, "*.axaml", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(file => TrPattern().Matches(File.ReadAllText(file)).Select(m => (File: Path.GetFileName(file), Key: m.Groups[1].Value)))
            .ToList();

        used.Should().NotBeEmpty("the views are expected to take their text from the resources");
        used.Where(u => !Localizer.Keys.Contains(u.Key)).Should().BeEmpty();
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "EdsDcfStudio.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("EdsDcfStudio.slnx was not found above the test assembly.");
    }

    [GeneratedRegex(@"\{l:Tr\s+(?:Key=)?([A-Za-z0-9_]+)\s*\}")]
    private static partial Regex TrPattern();
}

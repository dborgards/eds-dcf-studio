using System.Reflection;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests;

/// <summary>
/// The layering of docs/architecture/arc42.md, section 5, as executable rules: a reference that
/// breaks it fails the build instead of waiting for a review to notice.
/// </summary>
public sealed class ArchitectureTests
{
    private static readonly Assembly Core = typeof(DeviceDocument).Assembly;
    private static readonly Assembly Presentation = typeof(MainWindowViewModel).Assembly;

    [Fact]
    public void Core_knows_neither_a_ui_framework_nor_an_mvvm_library()
        => ReferencesOf(Core).Should().NotContain(name =>
            name.StartsWith("Avalonia", StringComparison.Ordinal)
            || name.StartsWith("CommunityToolkit", StringComparison.Ordinal)
            || name.StartsWith("EdsDcfStudio.", StringComparison.Ordinal));

    [Fact]
    public void Presentation_knows_no_ui_framework()
        => ReferencesOf(Presentation).Should().NotContain(name =>
            name.StartsWith("Avalonia", StringComparison.Ordinal)
            || name == "EdsDcfStudio");

    private static IEnumerable<string> ReferencesOf(Assembly assembly)
        => assembly.GetReferencedAssemblies().Select(a => a.Name!);
}

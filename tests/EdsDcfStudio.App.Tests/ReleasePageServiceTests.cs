using System.Reflection;
using Avalonia.Headless.XUnit;
using Avalonia.Platform.Storage;
using EdsDcfStudio.App.Services;
using EdsDcfStudio.Core.Diagnostics;

namespace EdsDcfStudio.App.Tests;

/// <summary>The way to a new version: an address for the browser, and only outside the stores.</summary>
public sealed class ReleasePageServiceTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_system_gets_the_address_of_the_latest_release(bool opens)
    {
        ILauncher launcher = DispatchProxy.Create<ILauncher, Browser>();
        var browser = (Browser)launcher;
        browser.Opens = opens;

        (await new ReleasePageService(() => launcher).OpenAsync()).Should().Be(opens);

        browser.Asked.Should().Equal(ProjectLinks.LatestRelease);
    }

    [AvaloniaFact]
    public async Task Without_a_window_nothing_opens()
        => (await new ReleasePageService(() => null).OpenAsync()).Should().BeFalse();

    [Fact]
    public void A_build_that_no_store_installed_is_recognised()
        => StoreInstallation.IsCurrent.Should().BeFalse();

    [Fact]
    public void The_package_of_the_Microsoft_Store_is_recognised_by_its_manifest()
    {
        string folder = Directory.CreateTempSubdirectory("EdsDcfStudio.Tests").FullName;
        try
        {
            StoreInstallation.IsWindowsPackage(folder).Should().BeFalse();
            File.WriteAllText(Path.Join(folder, "AppxManifest.xml"), "<Package />");
            StoreInstallation.IsWindowsPackage(folder).Should().BeTrue();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // Avalonia's launcher is not to be implemented by applications, hence the proxy.
    internal class Browser : DispatchProxy
    {
        public bool Opens { get; set; }

        public List<Uri> Asked { get; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Asked.Add((Uri)args![0]!);
            return Task.FromResult(Opens);
        }
    }
}

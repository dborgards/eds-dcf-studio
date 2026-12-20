using Avalonia;
using Avalonia.Headless;
using EdsDcfStudio.App.Tests;

// The views are tested in Avalonia's headless platform: real controls, bindings and styles, no
// window system. That runs on every CI agent, including the ones without a display.
[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

// The headless application and Localizer.Current are process-wide; tests must not interleave.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace EdsDcfStudio.App.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

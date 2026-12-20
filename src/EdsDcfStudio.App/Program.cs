using Avalonia;

namespace EdsDcfStudio.App;

internal static class Program
{
    // Avalonia is not initialized yet when Main starts: nothing here may touch Avalonia types,
    // SynchronizationContext-dependent code or third-party APIs before AppMain is entered.
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    // Also used by the visual designer; keep it free of side effects.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}

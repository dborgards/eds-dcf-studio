using Avalonia;
using EdsDcfStudio.Core.Diagnostics;
using EdsDcfStudio.Core.Settings;

namespace EdsDcfStudio.App;

internal static class Program
{
    // Avalonia is not initialized yet when Main starts: nothing here may touch Avalonia types,
    // SynchronizationContext-dependent code or third-party APIs before AppMain is entered.
    [STAThread]
    public static void Main(string[] args)
    {
        // Every exception nobody caught ends up here, whichever thread it comes from, just before
        // the runtime ends the process. The handler only leaves a report; it does not keep a
        // damaged application running.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LeaveReport(e.ExceptionObject);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Also used by the visual designer; keep it free of side effects.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    private static void LeaveReport(object error)
    {
        if (error is Exception exception)
        {
            CrashReportFile.Beside(JsonSettingsStore.DefaultFilePath).TryWrite(App.ReadInfo(), exception, DateTimeOffset.Now);
        }
    }
}

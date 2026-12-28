using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Xunit.v3;

namespace EdsDcfStudio.App.Tests;

/// <summary>
/// Closes the windows a test left open. Every test gets an application of its own, but Avalonia keeps an
/// open window reachable from static brushes, so each one stayed in memory with its documents until the
/// run ended: about 12 GB for the whole project, more than a CI agent has to spare.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class CloseWindowsAttribute : BeforeAfterTestAttribute
{
    private static readonly List<Window> Open = [];

    static CloseWindowsAttribute()
        => Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => Open.Add(window), RoutingStrategies.Direct);

    public override void After(MethodInfo methodUnderTest, IXunitTest test) => CloseAll();

    internal static void CloseAll()
    {
        if (Open.Count == 0)
        {
            return;
        }

        // Dialogs before their owners.
        foreach (Window window in Open.AsEnumerable().Reverse().ToList())
        {
            // Without its view model the main window does not ask about unsaved changes.
            window.DataContext = null;
            window.Close();
        }

        Open.Clear();
        Dispatcher.UIThread.RunJobs();
    }
}

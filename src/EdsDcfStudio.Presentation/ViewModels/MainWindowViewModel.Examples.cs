using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Examples;

namespace EdsDcfStudio.Presentation.ViewModels;

public sealed partial class MainWindowViewModel
{
    [RelayCommand]
    private async Task ExampleAsync(string example)
    {
        try
        {
            string[] files = ExampleProject.Create(example);
            if (example == "Network")
            {
                await ValidateFolderAsync(Path.GetDirectoryName(files[0])!);
                return;
            }

            if (example == "Compare")
            {
                Task compared = Compare.CompareFilesAsync(files[0], files[1]);
                ActiveView = ShellView.Compare;
                await compared;
                return;
            }

            if (await OpenFileAsync(files[0]) && ActiveDocument is { } tab && tab.Document.FilePath == files[0])
            {
                switch (example)
                {
                    case "Drive": tab.ShowPdos = true; break;
                    case "Valve": tab.ShowProfile = true; break;
                    case "Safety": tab.ShowSrdos = true; break;
                    case "Migrate": SetStatus(l => l["Demo_Guide"]); break;
                    case "Invalid": tab.GoTo(0x1018, 2); break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus(l => l.Format("Demo_Error", ex.Message));
        }
    }
}

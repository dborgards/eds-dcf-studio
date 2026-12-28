using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Files;

namespace EdsDcfStudio.Presentation.ViewModels;

// In a sandbox (the Mac App Store variant) the user gives access to single files. What lies beside
// one is out of reach until they allow its folder (docs/decisions/0059-mac-app-store.md).
public sealed partial class MainWindowViewModel
{
    /// <summary><see langword="true"/> where folders have to be allowed: only then the command is offered.</summary>
    public static bool AsksForFolders => FileGrants.Current is not null;

    /// <summary>
    /// Asks for a folder to work in, starting at the one of the document in front, and checks the open
    /// documents in it again: their EDS and the project's rules can be found now.
    /// </summary>
    [RelayCommand]
    private async Task AllowFolderAsync()
    {
        string? start = Path.GetDirectoryName(ActiveDocument?.Document.FilePath);
        if (FileGrants.Current is not { } grants || await _filePicker.PickFolderToAllowAsync(start) is not { } picked)
        {
            return;
        }

        string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(picked));
        grants.Remember(folder);
        foreach (DocumentViewModel document in Documents.Where(d => d.Document.FilePath is { } path && FileGrants.Covers(folder, Path.GetFullPath(path))))
        {
            document.Validate();
        }

        string name = Path.GetFileName(folder);
        SetStatus(l => l.Format("Status_FolderAllowed", name));
    }

    // Without this, a file would be checked without its EDS and without the project's rules, and look fine.
    private void SayWhatIsOutOfReach(string fullPath)
    {
        if (FileGrants.Current is { } grants && !grants.CanReadFolderOf(fullPath))
        {
            string name = Path.GetFileName(fullPath);
            SetStatus(l => l.Format("Status_FolderNotAllowed", name, l["Action_AllowFolder"]));
        }
    }
}

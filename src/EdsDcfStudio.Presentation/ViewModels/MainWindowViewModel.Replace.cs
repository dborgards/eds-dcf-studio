using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>Copying, pasting and replacing in the document in front (docs/decisions/0047-copied-objects-and-replaced-texts.md).</content>
public sealed partial class MainWindowViewModel
{
    /// <summary>
    /// The "Find and replace" page, for the document in front; <see langword="null"/> while it is
    /// not open. Like the New page it covers the document.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDocument))]
    [NotifyPropertyChangedFor(nameof(ShowReplacePage))]
    [NotifyPropertyChangedFor(nameof(SelectedTab))]
    [NotifyCanExecuteChangedFor(nameof(CloseDocumentCommand))]
    public partial ReplaceViewModel? ReplaceForm { get; private set; }

    /// <summary>The "Find and replace" page shows.</summary>
    public bool ShowReplacePage => IsShowingDocuments && ReplaceForm is not null;

    // The page can be left open and the document changed elsewhere: the comparison takes values over.
    partial void OnReplaceFormChanged(ReplaceViewModel? oldValue, ReplaceViewModel? newValue)
    {
        oldValue?.Unfollow();
        newValue?.Follow();
        RaiseEditStateChanged();
    }

    /// <summary>Shows the page that replaces a text in the names and values of the document in front.</summary>
    [RelayCommand(CanExecute = nameof(CanAddObject))]
    private void Replace()
    {
        // Typed text is applied first, so that it is searched as well.
        if (!CanAddObject() || Palette.IsOpen || !ActiveDocument!.CommitEditing())
        {
            return;
        }

        DocumentViewModel document = ActiveDocument;
        document.CloseStructureForm();
        ReplaceForm = new ReplaceViewModel(_localizer, document, () => ReplaceForm = null);
    }

    /// <summary>Copies the selected objects, to paste them into this or another file.</summary>
    [RelayCommand(CanExecute = nameof(CanSaveObjectGroup))]
    private Task CopyObjectsAsync() => CanSaveObjectGroup() ? ActiveDocument!.CopyObjectsAsync() : Task.CompletedTask;

    /// <summary>Adds the copied objects to the document in front.</summary>
    [RelayCommand(CanExecute = nameof(CanAddObject))]
    private Task PasteObjectsAsync() => CanAddObject() ? ActiveDocument!.PasteObjectsAsync() : Task.CompletedTask;
}

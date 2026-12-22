using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>Objects used in several devices: saving a selection and inserting it elsewhere (docs/decisions/0027-object-groups-are-eds-files.md).</content>
public sealed partial class MainWindowViewModel
{
    /// <summary>
    /// The "Insert objects" page, for the document in front; <see langword="null"/> while it is not
    /// open. Like the New page it covers the document.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDocument))]
    [NotifyPropertyChangedFor(nameof(ShowInsertPage))]
    [NotifyPropertyChangedFor(nameof(SelectedTab))]
    [NotifyCanExecuteChangedFor(nameof(CloseDocumentCommand))]
    public partial InsertObjectsViewModel? InsertForm { get; private set; }

    /// <summary>The "Insert objects" page shows.</summary>
    public bool ShowInsertPage => IsShowingDocuments && InsertForm is not null;

    partial void OnInsertFormChanged(InsertObjectsViewModel? value) => RaiseEditStateChanged();

    /// <summary>Shows the page that copies objects from a template or another file into the document in front.</summary>
    [RelayCommand(CanExecute = nameof(CanAddObject))]
    private void InsertObjects()
    {
        // Typed text is applied first, so that it is in the document the objects are added to.
        if (!CanAddObject() || ActiveDocument is not { } target || !target.CommitEditing())
        {
            return;
        }

        target.CloseStructureForm();
        InsertForm = new InsertObjectsViewModel(
            _localizer,
            target.Document,
            ChooseInsertFileAsync,
            (source, indexes) => InsertFrom(target, source, indexes),
            () => InsertForm = null);
    }

    // A file that is open counts as it is on screen, like everywhere else.
    private async Task ChooseInsertFileAsync()
    {
        if (InsertForm is not { } form || await _filePicker.PickDeviceDescriptionAsync() is not { } path)
        {
            return;
        }

        string fileName = Path.GetFileName(path);
        try
        {
            if (FindOpen(Path.GetFullPath(path)) is not { } open)
            {
                form.UseFile(await _documents.OpenAsync(path));
            }
            else if (open.CommitEditing())
            {
                form.UseFile(open.Document);
            }
            else
            {
                form.RefuseFile(l => l.Format("New_SourceBeingEdited", fileName));
            }
        }
        catch (DeviceDocumentException ex)
        {
            string key = $"Status_Error_{ex.Error}", reason = ex.Message;
            form.RefuseFile(l => l.Format(key, fileName, reason));
        }
    }

    private void InsertFrom(DocumentViewModel target, InsertSourceViewModel source, IReadOnlyCollection<ushort> indexes)
    {
        TakeOverChange change;
        try
        {
            change = ObjectGroup.PrepareInsert(target.Document, source.Document, indexes, _documents.GetPendingText);
        }
        catch (DeviceDocumentException ex)
        {
            string key = $"Status_Error_{ex.Error}", name = source.Name, reason = ex.Message;
            InsertForm?.RefuseFile(l => l.Format(key, name, reason));
            return;
        }

        InsertForm = null;
        if (change.Taken.Count == 0)
        {
            SetStatus(l => l.Format("Status_NoneTakenOver", target.Title));
            return;
        }

        target.InsertObjects(change, source.Name);
    }

    /// <summary>
    /// Writes the selected objects to an EDS of their own, a group that can be inserted into other
    /// files. A selected sub-object stands for its object.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSaveObjectGroup))]
    private async Task SaveObjectGroupAsync()
    {
        if (!CanSaveObjectGroup() || ActiveDocument is not { } active || !active.CommitEditing())
        {
            return;
        }

        ushort[] indexes = [.. active.SelectedIndexes];

        // Made before the dialog opens, so that it holds what was selected then.
        DeviceDocument group;
        try
        {
            group = ObjectGroup.Create(active.Document, indexes, Path.GetFileNameWithoutExtension(active.Title) + "-objects.eds");
        }
        catch (DeviceDocumentException ex)
        {
            ReportFailure(ex, active.Title);
            return;
        }

        if (await _filePicker.PickSaveLocationAsync(group.FileName, DeviceDescriptionFormat.Eds) is not { } path)
        {
            return;
        }

        string fileName = Path.GetFileName(path);
        if (!DeviceDescriptionFormats.TryFromPath(path, out DeviceDescriptionFormat format) || format != DeviceDescriptionFormat.Eds)
        {
            SetStatus(l => l.Format("Status_SaveAsKeepsFormat", ".eds"));
            return;
        }

        if (FindOpen(Path.GetFullPath(path)) is not null)
        {
            SetStatus(l => l.Format("Status_GroupTargetOpen", fileName));
            return;
        }

        try
        {
            group.FileInfo.FileName = fileName;
            await _documents.SaveAsync(group, path);
            int count = group.ObjectDictionary.Objects.Count;
            SetStatus(l => l.Format("Status_GroupSaved", fileName, count));
        }
        catch (DeviceDocumentException ex)
        {
            ReportFailure(ex, fileName);
        }
    }

    private bool CanSaveObjectGroup() => ShowDocument && ActiveDocument is { SelectedIndexes.Count: > 0 };
}

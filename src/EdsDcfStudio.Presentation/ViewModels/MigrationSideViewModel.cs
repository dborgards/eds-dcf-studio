using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// One of the three files of a migration: an open document of a right format, or a file that is not
/// open.
/// </summary>
public sealed partial class MigrationSideViewModel : ObservableObject
{
    private readonly ObservableCollection<DocumentViewModel> _open;
    private readonly IDeviceDocumentService _documents;
    private readonly IFilePickerService _filePicker;
    private readonly Action<MigrationSideViewModel> _changed;
    private readonly Action<string, IReadOnlyList<DeviceDescriptionFormat>> _refused;

    // True while the list is rebuilt: a list that loses its selected item hands an empty choice back,
    // which is not the user's.
    private bool _arranging;

    /// <summary>Creates the side.</summary>
    /// <param name="formats">The formats its file can have.</param>
    /// <param name="open">The open documents; those of the formats are offered.</param>
    /// <param name="documents">Reads the files that are not open.</param>
    /// <param name="filePicker">Asks for a file.</param>
    /// <param name="changed">Called when another file was chosen.</param>
    /// <param name="refused">Called with the name of a chosen file that has another format.</param>
    internal MigrationSideViewModel(
        IReadOnlyList<DeviceDescriptionFormat> formats,
        ObservableCollection<DocumentViewModel> open,
        IDeviceDocumentService documents,
        IFilePickerService filePicker,
        Action<MigrationSideViewModel> changed,
        Action<string, IReadOnlyList<DeviceDescriptionFormat>> refused)
    {
        (Formats, _open, _documents, _filePicker, _changed, _refused) = (formats, open, documents, filePicker, changed, refused);
        Follow();
        open.CollectionChanged += (_, _) => Follow();
    }

    /// <summary>The formats the file can have.</summary>
    public IReadOnlyList<DeviceDescriptionFormat> Formats { get; }

    /// <summary>What is offered: the open documents of the formats and the files that were chosen.</summary>
    public ObservableCollection<CompareSourceViewModel> Sources { get; } = [];

    /// <summary>The chosen one.</summary>
    [ObservableProperty]
    public partial CompareSourceViewModel? Selected { get; set; }

    /// <summary>Chooses a document or a file without telling that the choice changed.</summary>
    internal void Set(CompareSourceViewModel? source)
    {
        _arranging = true;
        Selected = source;
        _arranging = false;
    }

    /// <summary>The source for an open document; <see langword="null"/> when it has another format.</summary>
    internal CompareSourceViewModel? For(DocumentViewModel? document)
        => document is null ? null : Sources.FirstOrDefault(s => ReferenceEquals(s.Document, document));

    /// <summary>The source for a file, that of the open document when it is open.</summary>
    internal CompareSourceViewModel For(string fullPath)
    {
        if (Sources.FirstOrDefault(s => s.Path.Length > 0 && FilePaths.AreSameFile(s.Path, fullPath)) is { } known)
        {
            return known;
        }

        var source = new CompareSourceViewModel(fullPath, _documents);
        Sources.Add(source);
        return source;
    }

    /// <summary>Gives up the choice and the files that were chosen.</summary>
    internal void Clear()
    {
        Set(null);
        foreach (CompareSourceViewModel file in Sources.Where(s => s.Document is null).ToArray())
        {
            Sources.Remove(file);
        }
    }

    [RelayCommand]
    private async Task ChooseFileAsync()
    {
        if (await _filePicker.PickDeviceDescriptionAsync() is not { } path)
        {
            return;
        }

        if (Takes(path))
        {
            Selected = For(Path.GetFullPath(path));
        }
    }

    /// <summary>Whether a file has one of the formats; says so when it has not.</summary>
    internal bool Takes(string path)
    {
        if (DeviceDescriptionFormats.TryFromPath(path, out DeviceDescriptionFormat format) && Formats.Contains(format))
        {
            return true;
        }

        _refused(Path.GetFileName(path), Formats);
        return false;
    }

    partial void OnSelectedChanged(CompareSourceViewModel? value)
    {
        if (!_arranging)
        {
            _changed(this);
        }
    }

    // A document that is opened takes the place of its file; one that is closed leaves its file when it
    // was chosen, and nothing when it was never saved.
    private void Follow()
    {
        CompareSourceViewModel? chosen = Selected;
        _arranging = true;
        foreach (CompareSourceViewModel closed in Sources.Where(s => s.Document is { } d && !_open.Contains(d)).ToArray())
        {
            Sources.Remove(closed);
            if (ReferenceEquals(closed, chosen))
            {
                chosen = closed.Path.Length > 0 ? For(closed.Path) : null;
            }
        }

        foreach (DocumentViewModel opened in _open.Where(d => Formats.Contains(d.Document.Format) && For(d) is null).ToArray())
        {
            var source = new CompareSourceViewModel(opened, _documents);
            if (opened.Document.FilePath is { } path && Sources.FirstOrDefault(s => s.IsFile(path)) is { } file)
            {
                Sources.Remove(file);
                chosen = ReferenceEquals(file, chosen) ? source : chosen;
            }

            Sources.Add(source);
        }

        Selected = chosen;
        _arranging = false;
    }
}

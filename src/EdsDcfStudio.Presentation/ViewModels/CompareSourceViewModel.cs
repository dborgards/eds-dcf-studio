using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>Something that can be compared: an open document, as it is in the editor, or a file that is not open.</summary>
public sealed class CompareSourceViewModel : ObservableObject
{
    private readonly IDeviceDocumentService _documents;
    private readonly string _filePath = string.Empty;

    /// <summary>Creates the source for an open document.</summary>
    /// <param name="document">The document.</param>
    /// <param name="documents">Reads files.</param>
    public CompareSourceViewModel(DocumentViewModel document, IDeviceDocumentService documents)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(documents);
        Document = document;
        _documents = documents;
        document.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(DocumentViewModel.Title))
            {
                OnPropertyChanged(nameof(Title));
                OnPropertyChanged(nameof(Path));
            }
            else if (e.PropertyName is nameof(DocumentViewModel.ShowModifiedMark))
            {
                OnPropertyChanged(nameof(IsModified));
            }
        };
    }

    /// <summary>Creates the source for a file that is not open.</summary>
    /// <param name="filePath">The full path.</param>
    /// <param name="documents">Reads files.</param>
    public CompareSourceViewModel(string filePath, IDeviceDocumentService documents)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(documents);
        _filePath = filePath;
        _documents = documents;
    }

    /// <summary>The open document; <see langword="null"/> for a file that is not open.</summary>
    public DocumentViewModel? Document { get; }

    /// <summary>The file name.</summary>
    public string Title => Document?.Title ?? System.IO.Path.GetFileName(_filePath);

    /// <summary>The full path; empty for a document that was never saved.</summary>
    public string Path => Document is { } open ? open.Document.FilePath ?? string.Empty : _filePath;

    /// <summary><see langword="true"/> for an open document with changes that are not in its file.</summary>
    public bool IsModified => Document?.ShowModifiedMark == true;

    /// <summary>The model to compare: that of the editor, or the file as it is on disk now.</summary>
    /// <exception cref="DeviceDocumentException">The file cannot be read.</exception>
    internal Task<DeviceDocument> ReadAsync()
        => Document is { } open ? Task.FromResult(open.Document) : _documents.OpenAsync(_filePath);

    internal bool IsFile(string fullPath) => Document is null && FilePaths.AreSameFile(_filePath, fullPath);

    /// <summary>The file name, which is what a list of sources is searched for by typing.</summary>
    public override string ToString() => Title;
}

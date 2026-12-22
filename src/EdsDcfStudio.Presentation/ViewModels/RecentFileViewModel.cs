using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>One entry of the list of recently used files.</summary>
public sealed class RecentFileViewModel
{
    public RecentFileViewModel(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        FilePath = filePath;
        FileName = Path.GetFileName(filePath);
        Directory = Path.GetDirectoryName(filePath) ?? string.Empty;
        FormatName = DeviceDescriptionFormats.TryFromPath(filePath, out DeviceDescriptionFormat format)
            ? DocumentViewModel.NameOf(format)
            : string.Empty;
    }

    public string FilePath { get; }

    public string FileName { get; }

    /// <summary>The folder the file is in; tells two files with the same name apart.</summary>
    public string Directory { get; }

    /// <summary><c>EDS</c>, <c>DCF</c>, <c>XDD</c> or <c>XDC</c>.</summary>
    public string FormatName { get; }

    /// <summary>What a screen reader says for the entry.</summary>
    public string AccessibleName => SpokenText.Join(FileName, FormatName, Directory);
}

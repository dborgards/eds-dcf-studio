using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Validation;

/// <summary>Whether a configuration could be held against the EDS it is made from.</summary>
public enum DataSheetStatus
{
    /// <summary>The question does not arise: the document is no DCF, or it has no file yet.</summary>
    NotApplicable,

    /// <summary>The check is switched off.</summary>
    SwitchedOff,

    /// <summary>The DCF names no EDS (<c>LastEDS</c> is empty) and the user chose none.</summary>
    NotNamed,

    /// <summary>The EDS is not there: not in the folder of the DCF, or the chosen file is gone.</summary>
    NotFound,

    /// <summary>The EDS is there and cannot be read.</summary>
    Unreadable,

    /// <summary>The EDS was read; the DCF is checked against it.</summary>
    Applied,
}

/// <summary>
/// The EDS a DCF is based on, as far as it could be found. A plain value without a culture, shared by
/// the problems panel, the folder summary and the reports
/// (docs/decisions/0036-dcf-checked-against-its-eds.md).
/// </summary>
/// <param name="Status">What came of looking for it.</param>
/// <param name="FileName">The name of the EDS: the file that was read, else the one <c>LastEDS</c> names; empty when none is named.</param>
/// <param name="Path">The full path of the file, when one was found.</param>
/// <param name="Error">Why the file could not be read, as the library or the system words it (English).</param>
/// <param name="DataSheet">The EDS; only with <see cref="DataSheetStatus.Applied"/>.</param>
/// <param name="IsChosen"><see langword="true"/> when the user chose the file, <see langword="false"/> when it follows from <c>LastEDS</c>.</param>
public sealed record DataSheetReference(
    DataSheetStatus Status,
    string FileName = "",
    string? Path = null,
    string? Error = null,
    DeviceDocument? DataSheet = null,
    bool IsChosen = false)
{
    /// <summary>For a document that is no DCF, or one without a file.</summary>
    public static DataSheetReference NotApplicable { get; } = new(DataSheetStatus.NotApplicable);

    /// <summary>The path of the EDS the document was checked against; <see langword="null"/> when it was not.</summary>
    public string? CheckedPath => Status == DataSheetStatus.Applied ? Path : null;
}

/// <summary>
/// Finds the EDS a DCF is based on: the file the user chose, else the one <c>LastEDS</c> names, in the
/// folder of the DCF. Never throws for a file that is missing or broken.
/// </summary>
/// <remarks>
/// Only the file name of <c>LastEDS</c> counts, not a path in it: opening a DCF from somewhere else must
/// not make the application reach for a place its author chose, a network share for instance. The file is looked
/// up at every call, and read again only when it changed since the last one. One resolver keeps one
/// EDS, so that validating after every edit, or a folder of nodes of one device, reads it once.
/// </remarks>
public sealed class DataSheetResolver
{
    private Loaded? _last;

    /// <summary>The EDS of <paramref name="document"/>.</summary>
    /// <param name="document">Any document; only a DCF with a file has an EDS to look for.</param>
    /// <param name="isOn">Whether the user wants the check.</param>
    /// <param name="chosenPath">The EDS the user chose for the document; <see langword="null"/> to follow <c>LastEDS</c>.</param>
    public DataSheetReference Resolve(DeviceDocument document, bool isOn = true, string? chosenPath = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document is not { Format: DeviceDescriptionFormat.Dcf, FilePath: { } dcfPath })
        {
            return DataSheetReference.NotApplicable;
        }

        bool isChosen = chosenPath is not null;
        string name = NameIn(chosenPath ?? document.FileInfo.LastEds);
        if (!isOn)
        {
            return new DataSheetReference(DataSheetStatus.SwitchedOff, name, IsChosen: isChosen);
        }

        if (name.Length == 0)
        {
            return new DataSheetReference(DataSheetStatus.NotNamed);
        }

        try
        {
            string? path = chosenPath is null ? Find(System.IO.Path.GetFullPath(dcfPath), name) : File.Exists(chosenPath) ? chosenPath : null;
            if (path is null)
            {
                return new DataSheetReference(DataSheetStatus.NotFound, name, IsChosen: isChosen);
            }

            Loaded loaded = Load(path);
            return new DataSheetReference(
                loaded.DataSheet is null ? DataSheetStatus.Unreadable : DataSheetStatus.Applied,
                System.IO.Path.GetFileName(path),
                path,
                loaded.Error,
                loaded.DataSheet,
                isChosen);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new DataSheetReference(DataSheetStatus.Unreadable, name, chosenPath, ex.Message, IsChosen: isChosen);
        }
    }

    // The last part of a path in either notation: a DCF written on Windows is read on Linux too.
    private static string NameIn(string? path)
    {
        string text = path?.Trim() ?? string.Empty;
        return text[(text.LastIndexOfAny(['/', '\\']) + 1)..];
    }

    // A file system that tells upper from lower case would miss the file a DCF names as Windows would find it.
    private static string? Find(string dcfPath, string name)
    {
        if (!name.EndsWith(".eds", StringComparison.OrdinalIgnoreCase) || System.IO.Path.GetDirectoryName(dcfPath) is not { } folder)
        {
            return null;
        }

        string exact = System.IO.Path.Join(folder, name);
        return File.Exists(exact)
            ? exact
            : Directory.EnumerateFiles(folder)
                .Where(file => System.IO.Path.GetFileName(file).Equals(name, StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.Ordinal)
                .FirstOrDefault();
    }

    private Loaded Load(string path)
    {
        var file = new FileInfo(path);
        (string Path, DateTime Written, long Length) stamp = (path, file.LastWriteTimeUtc, file.Length);
        if (_last is { } last && last.Stamp == stamp)
        {
            return last;
        }

        try
        {
            return _last = new Loaded(stamp, DeviceDocumentService.ReadDataSheet(path), null);
        }
        catch (DeviceDocumentException ex) when (ex.Error == DeviceDocumentError.Malformed)
        {
            return _last = new Loaded(stamp, null, ex.Message);
        }
        catch (DeviceDocumentException ex)
        {
            // Not kept: a file that is locked or not permitted can become readable without being changed.
            return new Loaded(stamp, null, ex.Message);
        }
    }

    private sealed record Loaded((string Path, DateTime Written, long Length) Stamp, DeviceDocument? DataSheet, string? Error);
}

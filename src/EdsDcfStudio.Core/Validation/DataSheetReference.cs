using System.Security.Cryptography;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Validation;

/// <summary>Whether a configuration could be held against the EDS it is made from.</summary>
public enum DataSheetStatus
{
    /// <summary>The question does not arise: the document is no configuration, or it has no file yet.</summary>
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

    /// <summary>The project excludes this data sheet from the folder run.</summary>
    Excluded,

    /// <summary>The EDS was read, but the rules cannot read the configuration.</summary>
    NotCheckable,
}

/// <summary>
/// The EDS a DCF, or the XDD an XDC, is based on, as far as it could be found. A plain value without a culture, shared by
/// the problems panel, the folder summary and the reports
/// (docs/decisions/0036-dcf-checked-against-its-eds.md).
/// </summary>
/// <param name="Status">What came of looking for it.</param>
/// <param name="FileName">The name of the EDS: the file that was read, else the one looked for; empty when none is named.</param>
/// <param name="Path">The full path of the file, when one was found.</param>
/// <param name="Error">Why the file could not be read, as the library or the system words it (English).</param>
/// <param name="DataSheet">The EDS; only with <see cref="DataSheetStatus.Applied"/>.</param>
/// <param name="IsChosen"><see langword="true"/> when the user chose the file, <see langword="false"/> when Studio found it by itself.</param>
/// <param name="IsXml"><see langword="true"/> for an XDC and its XDD, <see langword="false"/> for a DCF and its EDS.</param>
public sealed record DataSheetReference(
    DataSheetStatus Status,
    string FileName = "",
    string? Path = null,
    string? Error = null,
    DeviceDocument? DataSheet = null,
    bool IsChosen = false,
    bool IsXml = false)
{
    /// <summary>The format of the configuration as the standards write it: <c>DCF</c> or <c>XDC</c>.</summary>
    public string ConfigurationName => IsXml ? "XDC" : "DCF";

    /// <summary>The format of the file it is based on: <c>EDS</c> or <c>XDD</c>.</summary>
    public string DataSheetName => IsXml ? "XDD" : "EDS";

    /// <summary>For a document that is no configuration, or one without a file.</summary>
    public static DataSheetReference NotApplicable { get; } = new(DataSheetStatus.NotApplicable);

    /// <summary>The path of the EDS the document was checked against; <see langword="null"/> when it was not.</summary>
    public string? CheckedPath => Status == DataSheetStatus.Applied ? Path : null;
}

/// <summary>
/// Finds the EDS or XDD a configuration is based on: the file the user chose, else, in the folder of the
/// configuration, the EDS that <c>LastEDS</c> of a DCF names, or the XDD with the name of the XDC, which has no
/// such entry. Never throws for a file that is missing or broken.
/// </summary>
/// <remarks>
/// Only the file name of <c>LastEDS</c> counts, not a path in it: opening a DCF from somewhere else must
/// not make the application reach for a place its author chose, a network share for instance. The file is looked
/// up and its content read at every call, because time and length can stay the same over a change. It is
/// taken apart again only when the content is another one: one resolver keeps one EDS, so that validating
/// after every edit, or a folder of nodes of one device, does that once.
/// </remarks>
public sealed class DataSheetResolver
{
    private Loaded? _last;

    // Only folder runs omit excluded files. An opened tab may still use them.
    internal ProjectRulesResolver? FolderRules { get; init; }

    /// <summary>The EDS of <paramref name="document"/>.</summary>
    /// <param name="document">Any document; only a DCF or XDC with a file has something to look for.</param>
    /// <param name="isOn">Whether the user wants the check.</param>
    /// <param name="chosenPath">The EDS the user chose for the document; <see langword="null"/> to look for it.</param>
    public DataSheetReference Resolve(DeviceDocument document, bool isOn = true, string? chosenPath = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Configuration is null || document.FilePath is not { } ownPath)
        {
            return DataSheetReference.NotApplicable;
        }

        bool isChosen = chosenPath is not null;
        bool isXml = document.Format == DeviceDescriptionFormat.Xdc;
        string name = NameIn(chosenPath ?? (isXml ? System.IO.Path.ChangeExtension(ownPath, ".xdd") : document.FileInfo.LastEds));
        if (!isOn)
        {
            return new DataSheetReference(DataSheetStatus.SwitchedOff, name, IsChosen: isChosen, IsXml: isXml);
        }

        if (name.Length == 0)
        {
            return new DataSheetReference(DataSheetStatus.NotNamed);
        }

        try
        {
            string? path = chosenPath is null ? Find(System.IO.Path.GetFullPath(ownPath), name, isXml ? ".xdd" : ".eds") : File.Exists(chosenPath) ? chosenPath : null;
            if (path is null)
            {
                return new DataSheetReference(DataSheetStatus.NotFound, name, IsChosen: isChosen, IsXml: isXml);
            }

            if (!isChosen && FolderRules?.Resolve(path).IsExcluded == true)
            {
                return new DataSheetReference(DataSheetStatus.Excluded, System.IO.Path.GetFileName(path), IsXml: isXml);
            }

            Loaded loaded = Load(path, isXml);
            return new DataSheetReference(
                loaded.DataSheet is null ? DataSheetStatus.Unreadable : DataSheetStatus.Applied,
                System.IO.Path.GetFileName(path),
                path,
                loaded.Error,
                loaded.DataSheet,
                isChosen,
                isXml);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new DataSheetReference(DataSheetStatus.Unreadable, name, chosenPath, ex.Message, IsChosen: isChosen, IsXml: isXml);
        }
    }

    // The last part of a path in either notation: a DCF written on Windows is read on Linux too.
    internal static string NameIn(string? path)
    {
        string text = path?.Trim() ?? string.Empty;
        return text[(text.LastIndexOfAny(['/', '\\']) + 1)..];
    }

    // A file system that tells upper from lower case would miss the file a DCF names as Windows would find it.
    internal static string? Find(string ownPath, string name, string extension)
    {
        if (!name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string folder = System.IO.Path.GetDirectoryName(ownPath)!;
        string exact = System.IO.Path.Join(folder, name);
        return File.Exists(exact)
            ? exact
            : Directory.EnumerateFiles(folder)
                .Where(file => System.IO.Path.GetFileName(file).Equals(name, StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.Ordinal)
                .FirstOrDefault();
    }

    private Loaded Load(string path, bool isXml)
    {
        byte[] content;
        try
        {
            content = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // What was read before stays: a file that is locked can become readable without being changed.
            return new Loaded(path, [], null, ex.Message);
        }

        byte[] hash = SHA256.HashData(content);
        if (_last is { } last && last.Path == path && last.Hash.AsSpan().SequenceEqual(hash))
        {
            return last;
        }

        try
        {
            return _last = new Loaded(path, hash, DeviceDocumentService.ReadDataSheet(path, content, isXml), null);
        }
        catch (DeviceDocumentException ex)
        {
            return _last = new Loaded(path, hash, null, ex.Message);
        }
    }

    private sealed record Loaded(string Path, byte[] Hash, DeviceDocument? DataSheet, string? Error);
}

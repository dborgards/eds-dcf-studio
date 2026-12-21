using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Core.Folders;

/// <summary>A device description found in a folder.</summary>
/// <param name="FullPath">The full path of the file.</param>
/// <param name="RelativePath">The path relative to the scanned folder, with <c>/</c> as separator on every platform.</param>
public sealed record FolderFile(string FullPath, string RelativePath);

/// <summary>
/// The device descriptions a folder holds, in a stable order, and what could not be looked at
/// while finding them.
/// </summary>
/// <param name="FolderPath">The full path of the folder that was scanned.</param>
/// <param name="Files">The files with the extension <c>.eds</c>, <c>.dcf</c>, <c>.xdd</c> or <c>.xdc</c>, ordinal by relative path.</param>
/// <param name="SkippedFolders">
/// The number of subfolders that were not entered: folders that may not be read, and folders that
/// are links (which are not followed, so that a link cannot lead the scan in circles).
/// </param>
public sealed record FolderListing(string FolderPath, IReadOnlyList<FolderFile> Files, int SkippedFolders);

/// <summary>How a file of a folder came out.</summary>
public enum FolderFileStatus
{
    /// <summary>It was read and has no findings.</summary>
    Clean,

    /// <summary>It was read and has warnings, but no errors.</summary>
    WarningsOnly,

    /// <summary>It was read and has at least one error.</summary>
    Errors,

    /// <summary>It could not be read: malformed, or an I/O error.</summary>
    Unreadable,
}

/// <summary>
/// The result for one file of a folder: the report a document tab would show for it, or the
/// reason it could not be read.
/// </summary>
/// <param name="File">The file.</param>
/// <param name="Format">The format its extension names.</param>
/// <param name="Report">The findings, as a report of the single file; <see langword="null"/> for an unreadable file.</param>
/// <param name="Failure">Why the file could not be read; <see langword="null"/> for a file that was.</param>
/// <param name="FailureMessage">The reason, as the library or the system words it (English); <see langword="null"/> for a file that was read.</param>
public sealed record FolderFileResult(
    FolderFile File,
    DeviceDescriptionFormat Format,
    ValidationReport? Report,
    DeviceDocumentError? Failure,
    string? FailureMessage)
{
    /// <summary>Creates the result of a file that was read.</summary>
    public static FolderFileResult Read(FolderFile file, DeviceDescriptionFormat format, ValidationReport report)
        => new(file, format, report, null, null);

    /// <summary>Creates the result of a file that could not be read.</summary>
    public static FolderFileResult Unreadable(FolderFile file, DeviceDescriptionFormat format, DeviceDocumentError failure, string message)
        => new(file, format, null, failure, message);

    /// <summary>The number of errors; 0 for an unreadable file.</summary>
    public int ErrorCount => Report?.ErrorCount ?? 0;

    /// <summary>The number of warnings; 0 for an unreadable file.</summary>
    public int WarningCount => Report?.WarningCount ?? 0;

    /// <summary>How the file came out.</summary>
    public FolderFileStatus Status => Report is null
        ? FolderFileStatus.Unreadable
        : ErrorCount > 0 ? FolderFileStatus.Errors : WarningCount > 0 ? FolderFileStatus.WarningsOnly : FolderFileStatus.Clean;
}

/// <summary>The sums over the files of a folder.</summary>
/// <param name="Files">All files.</param>
/// <param name="FilesWithErrors">Files with at least one error.</param>
/// <param name="FilesWithWarningsOnly">Files with warnings and no error.</param>
/// <param name="CleanFiles">Files without findings.</param>
/// <param name="UnreadableFiles">Files that could not be read.</param>
/// <param name="Errors">The errors of all files.</param>
/// <param name="Warnings">The warnings of all files.</param>
public sealed record FolderTotals(int Files, int FilesWithErrors, int FilesWithWarningsOnly, int CleanFiles, int UnreadableFiles, int Errors, int Warnings)
{
    /// <summary>No files.</summary>
    public static FolderTotals None { get; } = new(0, 0, 0, 0, 0, 0, 0);

    /// <summary>Adds up <paramref name="results"/>.</summary>
    public static FolderTotals Of(IEnumerable<FolderFileResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        FolderFileResult[] all = [.. results];
        return new FolderTotals(
            all.Length,
            all.Count(r => r.Status == FolderFileStatus.Errors),
            all.Count(r => r.Status == FolderFileStatus.WarningsOnly),
            all.Count(r => r.Status == FolderFileStatus.Clean),
            all.Count(r => r.Status == FolderFileStatus.Unreadable),
            all.Sum(r => r.ErrorCount),
            all.Sum(r => r.WarningCount));
    }
}

/// <summary>
/// What a folder report says: the folder, what was checked, by which tool and when, and the
/// result for every file. A plain model without a culture, like <see cref="ValidationReport"/>.
/// </summary>
/// <param name="FolderPath">The full path of the folder.</param>
/// <param name="ToolName">The name of the tool that made the report.</param>
/// <param name="ToolVersion">The tool's version.</param>
/// <param name="GeneratedAt">When the report was made; passed in, so that a report is reproducible.</param>
/// <param name="ProfileCheckRan"><see langword="true"/> when the device profiles of EDS and DCF files were checked.</param>
/// <param name="ReaderDiagnosticsRan"><see langword="true"/> when the reader's diagnostics were included for EDS and DCF files.</param>
/// <param name="IsComplete"><see langword="false"/> when the scan was cancelled: the files are those reached so far.</param>
/// <param name="SkippedFolders">The number of subfolders that were not entered.</param>
/// <param name="Files">The result for each file, in the scan's order.</param>
public sealed record FolderReport(
    string FolderPath,
    string ToolName,
    string ToolVersion,
    DateTimeOffset GeneratedAt,
    bool ProfileCheckRan,
    bool ReaderDiagnosticsRan,
    bool IsComplete,
    int SkippedFolders,
    IReadOnlyList<FolderFileResult> Files)
{
    /// <summary>The sums over <see cref="Files"/>.</summary>
    public FolderTotals Totals => FolderTotals.Of(Files);

    /// <summary>The time of <see cref="GeneratedAt"/> in UTC as ISO 8601, e.g. <c>2026-12-21T09:30:00Z</c>.</summary>
    public string GeneratedAtText => GeneratedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The name of the folder (the last part of its path), for headings.</summary>
    public string FolderName
        => Path.GetFileName(Path.TrimEndingDirectorySeparator(FolderPath)) is { Length: > 0 } name ? name : FolderPath;

    /// <summary>The checks that ran on EDS and DCF files, in words, after the model validation that every file gets.</summary>
    public IReadOnlyList<string> ChecksRun
        => ["model validation", "text validation (EDS, DCF)", .. ProfileCheckRan ? new[] { "device profile (EDS, DCF)" } : [], .. ReaderDiagnosticsRan ? new[] { "reader diagnostics (EDS, DCF)" } : []];
}

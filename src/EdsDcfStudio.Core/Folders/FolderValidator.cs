using System.Runtime.CompilerServices;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Folders;

/// <summary>
/// Validates every device description of a folder, each exactly the way a document tab does
/// (<see cref="DocumentChecker"/>), without opening any as a tab.
/// </summary>
/// <param name="documents">Opens and validates the files.</param>
/// <param name="rulesLoader">Finds and reads the project configurations (<c>edsdcf-check.json</c>); <see langword="null"/> means EdsDcfNet's own lookup.</param>
public sealed class FolderValidator(IDeviceDocumentService documents, IProjectRulesLoader? rulesLoader = null)
{
    /// <summary>
    /// Finds the device descriptions in <paramref name="folderPath"/> and its subfolders: files
    /// with the extension <c>.eds</c>, <c>.dcf</c>, <c>.xdd</c> or <c>.xdc</c>, in any case, in
    /// ordinal order of their relative paths. Folders that are links are not followed, and folders
    /// that may not be read are skipped and counted.
    /// </summary>
    /// <param name="folderPath">The folder to scan.</param>
    /// <param name="cancellationToken">Stops the listing.</param>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder itself may not be read.</exception>
    /// <exception cref="IOException">The folder itself cannot be read.</exception>
    public static FolderListing List(string folderPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

        string root = Path.GetFullPath(folderPath);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"The folder '{root}' does not exist.");
        }

        List<FolderFile> files = [];
        int skipped = 0;
        Stack<string> pending = new([root]);
        while (pending.TryPop(out string? directory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool isRoot = string.Equals(directory, root, StringComparison.Ordinal);
            try
            {
                // Lazily, entry by entry; only names and attributes are looked at, never contents.
                foreach (FileSystemInfo entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
                {
                    if (entry is DirectoryInfo subfolder)
                    {
                        // A link to a folder could lead back into the tree and make the scan endless.
                        if (subfolder.Attributes.HasFlag(FileAttributes.ReparsePoint) || subfolder.LinkTarget is not null)
                        {
                            skipped++;
                        }
                        else
                        {
                            pending.Push(subfolder.FullName);
                        }
                    }
                    else if (DeviceDescriptionFormats.TryFromPath(entry.Name, out _))
                    {
                        files.Add(new FolderFile(entry.FullName, RelativeTo(root, entry.FullName)));
                    }
                }
            }
            catch (Exception ex) when (!isRoot && ex is IOException or UnauthorizedAccessException)
            {
                // A subfolder that may not be read, or vanished meanwhile, is counted and left out.
                skipped++;
            }
        }

        files.Sort((a, b) => string.CompareOrdinal(a.RelativePath, b.RelativePath));
        return new FolderListing(root, files, skipped);
    }

    /// <summary><see cref="List"/> on a thread of the pool, so that a large folder does not hold the caller's thread.</summary>
    /// <param name="folderPath">The folder to scan.</param>
    /// <param name="cancellationToken">Stops the listing.</param>
    public Task<FolderListing> ListAsync(string folderPath, CancellationToken cancellationToken = default)
        => Task.Run(() => List(folderPath, cancellationToken), cancellationToken);

    /// <summary>
    /// Reads and validates one file the way an opened document is validated, with the same merged
    /// findings. A file that cannot be read is a result of its own, with the reason.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="options">The validation options; <see langword="null"/> means the base rules only.</param>
    /// <param name="toolVersion">The version of the application, for the report's tool entry.</param>
    /// <param name="generatedAt">The time to stamp the file's report with.</param>
    /// <param name="rules">
    /// Finds the project configuration of the file; <see langword="null"/> looks it up and reads it
    /// anew. A run passes one resolver that caches, so that a configuration is read once.
    /// </param>
    /// <param name="cancellationToken">Stops reading the file.</param>
    /// <remarks>
    /// A file the project configuration excludes is not opened and not checked, like
    /// <c>edsdcf-check</c> does; its result says so. A configuration that cannot be used does not
    /// stop the check: the file is checked without it and the report says that it was found invalid.
    /// </remarks>
    public Task<FolderFileResult> CheckFileAsync(
        FolderFile file,
        SourceValidationOptions? options,
        string toolVersion,
        DateTimeOffset generatedAt,
        ProjectRulesResolver? rules = null,
        CancellationToken cancellationToken = default)
    {
        rules ??= new ProjectRulesResolver(rulesLoader);
        return CheckFileAsync(file, options, toolVersion, generatedAt, rules, new DataSheetResolver { FolderRules = rules }, cancellationToken);
    }

    private async Task<FolderFileResult> CheckFileAsync(
        FolderFile file,
        SourceValidationOptions? options,
        string toolVersion,
        DateTimeOffset generatedAt,
        ProjectRulesResolver rules,
        DataSheetResolver dataSheets,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(toolVersion);

        // The listing only returns files with a known extension.
        DeviceDescriptionFormats.TryFromPath(file.FullPath, out DeviceDescriptionFormat format);
        ProjectRules projectRules = rules.Resolve(file.FullPath);
        if (projectRules.IsExcluded)
        {
            return FolderFileResult.Excluded(file, format, projectRules);
        }

        try
        {
            DeviceDocument document = await documents.OpenAsync(file.FullPath, cancellationToken).ConfigureAwait(false);
            var node = NetworkDevice.Of(file, document);
            return FolderFileResult.Read(file, format, DocumentChecker.CreateReport(document, documents, options, toolVersion, generatedAt, projectRules, dataSheets)) with
            {
                Node = node,
                Assignments = node is null ? [] : DeviceAnalysis.NetworkRows(document, node.NodeId),
            };
        }
        catch (DeviceDocumentException ex)
        {
            return FolderFileResult.Unreadable(file, format, ex.Error, ex.Message, projectRules);
        }
#pragma warning disable CA1031 // A parser meets arbitrary files: one that fails in a way the library did not foresee must become a row, not end a scan of thousands of files.
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
#pragma warning restore CA1031
        {
            return FolderFileResult.Unreadable(file, format, DeviceDocumentError.Malformed, ex.Message, projectRules);
        }
    }

    /// <summary>
    /// Validates the files of <paramref name="listing"/> one after the other, off the caller's
    /// thread, and returns each result as soon as it is ready, in the order of the listing.
    /// Cancelling ends the sequence with an <see cref="OperationCanceledException"/>; what was
    /// received by then is what was found so far.
    /// </summary>
    /// <param name="listing">The files to check.</param>
    /// <param name="options">The validation options; <see langword="null"/> means the base rules only.</param>
    /// <param name="toolVersion">The version of the application, for the reports' tool entry.</param>
    /// <param name="generatedAt">The time to stamp the reports with.</param>
    /// <param name="cancellationToken">Stops the sequence between two files, or while a file is read.</param>
    public async IAsyncEnumerable<FolderFileResult> ValidateAsync(
        FolderListing listing,
        SourceValidationOptions? options,
        string toolVersion,
        DateTimeOffset generatedAt,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(listing);
        ArgumentNullException.ThrowIfNull(toolVersion);

        // One resolver for the run: a configuration file is read once, however many files it covers,
        // and the next run reads it again, so that an edited file takes effect.
        var rules = new ProjectRulesResolver(rulesLoader, cache: true);
        var dataSheets = new DataSheetResolver { FolderRules = rules };
        foreach (FolderFile file in listing.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // The parsing and the validation are work for the pool, not for the UI thread that consumes the results.
            yield return await Task.Run(() => CheckFileAsync(file, options, toolVersion, generatedAt, rules, dataSheets, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
    }

    private static string RelativeTo(string root, string fullPath)
    {
        string relative = Path.GetRelativePath(root, fullPath);
        return Path.DirectorySeparatorChar == '/' ? relative : relative.Replace(Path.DirectorySeparatorChar, '/');
    }
}

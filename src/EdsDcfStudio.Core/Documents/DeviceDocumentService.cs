using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using EdsDcfNet;
using EdsDcfNet.Diagnostics;
using EdsDcfNet.Exceptions;
using EdsDcfNet.Models;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Files;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Documents;

/// <inheritdoc />
/// <param name="timeProvider">Supplies the creation and modification time stamps written into files.</param>
public sealed partial class DeviceDocumentService(TimeProvider timeProvider) : IDeviceDocumentService
{
    /// <summary>Name written to <c>CreatedBy</c> and <c>ModifiedBy</c> of a new device.</summary>
    public const string ToolName = "EdsDcf Studio";

    // Code pages such as windows-1252 are not built into .NET, and the library looks up the encoding an
    // XML declaration names. Registering the provider twice does nothing.
    static DeviceDocumentService() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public DeviceDocumentService()
        : this(TimeProvider.System)
    {
    }

    /// <inheritdoc />
    public async Task<DeviceDocument> OpenAsync(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!DeviceDescriptionFormats.TryFromPath(filePath, out DeviceDescriptionFormat format))
        {
            throw UnsupportedFormat(filePath);
        }

        try
        {
            // The file is read once. The model and the text shown beside it come from the same bytes.
            byte[] bytes = await File.ReadAllBytesAsync(filePath, cancellationToken).ConfigureAwait(false);
            DecodedSource decoded = SourceTextDecoder.Decode(bytes, isXml: !format.IsIni());
            string text = decoded.Text;
            SourceEncoding encoding = decoded.Encoding;
            using var stream = new MemoryStream(bytes, writable: false);

            IReadOnlyList<ParseDiagnostic>? diagnostics = null;
            T Capture<T>(CanOpenReadResult<T> result)
            {
                diagnostics = result.Diagnostics;
                return result.Model;
            }

            DeviceDocument opened = format switch
            {
                DeviceDescriptionFormat.Eds => DeviceDocument.ForDataSheet(filePath, format, Capture(CanOpenFile.Eds.ReadStringWithDiagnostics(text)), text, encoding),
                DeviceDescriptionFormat.Dcf => DeviceDocument.ForConfiguration(filePath, format, Capture(CanOpenFile.Dcf.ReadStringWithDiagnostics(text)), text, encoding),
                DeviceDescriptionFormat.Xdd => DeviceDocument.ForDataSheet(
                    filePath, format, Capture(await CanOpenFile.Xdd.ReadStreamWithDiagnosticsAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false)), text, encoding),
                DeviceDescriptionFormat.Xdc => DeviceDocument.ForConfiguration(
                    filePath, format, Capture(await CanOpenFile.Xdc.ReadStreamWithDiagnosticsAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false)), text, encoding),
                _ => throw UnsupportedFormat(filePath),
            };
            opened.ReaderDiagnostics = diagnostics;
            opened.FileHash = SHA256.HashData(bytes);
            return opened;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new DeviceDocumentException(DeviceDocumentError.Unreadable, ex.Message, ex);
        }
        catch (Exception ex) when (ex is EdsParseException or XmlException or FormatException)
        {
            throw new DeviceDocumentException(DeviceDocumentError.Malformed, ex.Message, ex);
        }
    }

    /// <summary>
    /// Reads the EDS or XDD at <paramref name="filePath"/> at once, for the validation, which is not
    /// asynchronous; otherwise like <see cref="OpenAsync"/>.
    /// </summary>
    /// <exception cref="DeviceDocumentException">The file cannot be read or parsed in that format.</exception>
    internal static DeviceDocument ReadDataSheet(string filePath, byte[] bytes, bool isXml)
    {
        try
        {
            DecodedSource decoded = SourceTextDecoder.Decode(bytes, isXml);
            using var stream = new MemoryStream(bytes, writable: false);
            return isXml
                ? DeviceDocument.ForDataSheet(filePath, DeviceDescriptionFormat.Xdd, CanOpenFile.Xdd.ReadStream(stream), decoded.Text, decoded.Encoding)
                : DeviceDocument.ForDataSheet(filePath, DeviceDescriptionFormat.Eds, CanOpenFile.Eds.ReadString(decoded.Text), decoded.Text, decoded.Encoding);
        }
        catch (Exception ex) when (ex is EdsParseException or XmlException or FormatException)
        {
            throw new DeviceDocumentException(DeviceDocumentError.Malformed, ex.Message, ex);
        }
    }

    /// <inheritdoc />
    public DeviceDocument CreateFromTemplate(DeviceTemplate template, NewDeviceOptions options)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(options);

        ElectronicDataSheet dataSheet = CanOpenFile.Eds.ReadString(template.ReadContent());
        string productName = string.IsNullOrWhiteSpace(options.ProductName) ? NewDeviceOptions.DefaultProductName : options.ProductName.Trim();
        string fileName = SuggestFileName(productName);

        dataSheet.DeviceInfo.VendorName = options.VendorName.Trim();
        dataSheet.DeviceInfo.ProductName = productName;
        dataSheet.DeviceInfo.OrderCode = options.OrderCode.Trim();

        // A new device starts at revision 1.0 of its own file, whatever the template said.
        dataSheet.FileInfo.FileName = fileName;
        dataSheet.FileInfo.FileVersion = 1;
        dataSheet.FileInfo.FileRevision = 0;
        dataSheet.FileInfo.CreatedBy = ToolName;
        StampCreation(dataSheet.FileInfo);
        StampModification(dataSheet.FileInfo);
        dataSheet.FileInfo.ModifiedBy = ToolName;

        DeviceDocument document = DeviceDocument.ForNewDataSheet(fileName, dataSheet);
        NewDeviceSetup.Apply(document, options);
        return document;
    }

    /// <inheritdoc />
    public DeviceDocument CreateConfiguration(DeviceDocument dataSheet, DcfOptions options)
    {
        ArgumentNullException.ThrowIfNull(dataSheet);
        ArgumentNullException.ThrowIfNull(options);
        if (dataSheet.DataSheet is not { } model)
        {
            throw new ArgumentException("A configuration is made from an EDS or XDD.", nameof(dataSheet));
        }

        DeviceDescriptionFormat format = dataSheet.Format.IsIni() ? DeviceDescriptionFormat.Dcf : DeviceDescriptionFormat.Xdc;

        // The file on disk, not what [FileInfo] calls it; a document that was never saved has none.
        // An XDC has no entry for it.
        string lastEds = dataSheet.IsNew || format == DeviceDescriptionFormat.Xdc ? string.Empty : dataSheet.FileName;
        string fileName = $"{Path.GetFileNameWithoutExtension(dataSheet.FileName)}.{format.ToString().ToLowerInvariant()}";
        DeviceConfigurationFile configuration = DcfFromEds.Convert(model, lastEds, options);

        configuration.FileInfo.FileName = fileName;
        configuration.FileInfo.CreatedBy = ToolName;
        configuration.FileInfo.ModifiedBy = ToolName;
        StampCreation(configuration.FileInfo);
        StampModification(configuration.FileInfo);

        DeviceDocument made = DeviceDocument.ForNewConfiguration(fileName, configuration, format);
        SrdoSignature.Follow(dataSheet, made);
        return made;
    }

    /// <inheritdoc />
    public ConversionResult Convert(DeviceDocument source)
    {
        ArgumentNullException.ThrowIfNull(source);

        DeviceDescriptionFormat target = FormatConversion.CounterpartOf(source.Format);
        ConvertedModel converted = FormatConversion.Convert(source, target);
        string fileName = $"{Path.GetFileNameWithoutExtension(source.FileName)}.{target.ToString().ToLowerInvariant()}";

        // A new file: description, version and revision stay (as far as the format carries them).
        EdsFileInfo fileInfo = converted.DataSheet?.FileInfo ?? converted.Configuration!.FileInfo;
        fileInfo.FileName = fileName;
        fileInfo.CreatedBy = ToolName;
        fileInfo.ModifiedBy = ToolName;
        StampCreation(fileInfo);
        StampModification(fileInfo);

        DeviceDocument document = converted.DataSheet is { } dataSheet
            ? DeviceDocument.ForNewDataSheet(fileName, dataSheet, target)
            : DeviceDocument.ForNewConfiguration(fileName, converted.Configuration!, target);
        return new ConversionResult(document, converted.Losses);
    }

    /// <inheritdoc />
    public async Task<DeviceDocument> SaveAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        return document.IsNew
            ? (await SaveNewAsync(document, filePath, replaces: true, cancellationToken).ConfigureAwait(false))!
            : await SaveOpenedAsync(document, filePath, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<DeviceDocument?> SaveAsNewFileAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        return document.IsNew
            ? SaveNewAsync(document, filePath, replaces: false, cancellationToken)
            : throw new ArgumentException("The document has a file already.", nameof(document));
    }

    // Null when there is a file that is not to be replaced.
    private async Task<DeviceDocument?> SaveNewAsync(DeviceDocument document, string filePath, bool replaces, CancellationToken cancellationToken)
    {
        ElectronicDataSheet? dataSheet = document.DataSheet;
        DeviceConfigurationFile? configuration = document.Configuration;

        // A new EDS may become an XDD as well; every other new document keeps its format.
        if (!DeviceDescriptionFormats.TryFromPath(filePath, out DeviceDescriptionFormat format)
            || (format != document.Format && !(document.Format == DeviceDescriptionFormat.Eds && format == DeviceDescriptionFormat.Xdd)))
        {
            throw UnsupportedFormat(filePath);
        }

        // ModifiedBy is not touched here: a new device carries the tool's name from the start, and
        // the user may have entered another one.
        EdsFileInfo fileInfo = document.FileInfo;
        FileStamp previous = FileStamp.Of(fileInfo);
        fileInfo.FileName = Path.GetFileName(filePath);
        StampModification(fileInfo, format);
        if (!format.IsIni() && FileInfoDate.TryParseTime(fileInfo.CreationTime, out TimeOnly created))
        {
            fileInfo.CreationTime = created.ToString(TimeFormat(format), CultureInfo.InvariantCulture);
        }

        // The same bytes on every platform, for EDS, DCF, XDD and XDC alike: the library's default line
        // ending is the platform's.
        var options = new CanOpenWriteOptions { Encoding = NewEdsEncoding, NewLine = "\r\n" };

        // The document stays editable while the file is written, so both are taken from the model as it
        // is now: what this XML format has no place for (a description of an EDS, say), and the bytes.
        // A change made meanwhile is not in the file, nor does it pass as something the format cannot say.
        IReadOnlySet<string>? notCarried = format.IsIni() ? null : NotCarriedBy(format, dataSheet, configuration);

        bool isWritten = false;
        byte[] fileHash;
        try
        {
            byte[] content = Render(format, dataSheet, configuration, options);
            if (replaces)
            {
                fileHash = await ReplaceFileAsync(
                    filePath,
                    expectedHash: null,
                    (temporaryPath, token) => File.WriteAllBytesAsync(temporaryPath, content, token),
                    cancellationToken).ConfigureAwait(false);
            }
            else if (await TryCreateFileAsync(filePath, content, cancellationToken).ConfigureAwait(false))
            {
                fileHash = SHA256.HashData(content);
            }
            else
            {
                return null;
            }

            isWritten = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WriteException or ModelValidationException)
        {
            throw new DeviceDocumentException(DeviceDocumentError.Unwritable, ex.Message, ex);
        }
        finally
        {
            if (!isWritten)
            {
                previous.Restore(fileInfo);
            }
        }

        // What the file holds now, as the next open would read it. The file is written at this
        // point: when it cannot be read back, the document is saved all the same and shows the
        // text the library renders instead.
        DecodedSource? written = await TryReadBackAsync(filePath, isXml: !format.IsIni(), cancellationToken).ConfigureAwait(false);
        DeviceDocument saved = configuration is null
            ? DeviceDocument.ForDataSheet(filePath, format, dataSheet!, written?.Text, written?.Encoding)
            : DeviceDocument.ForConfiguration(filePath, format, configuration, written?.Text, written?.Encoding);

        saved.FileHash = fileHash;

        // They are not changes that a later save has to write.
        if (notCarried is not null)
        {
            saved.NotCarried = notCarried;
        }

        return saved;
    }

    private static byte[] Render(
        DeviceDescriptionFormat format, ElectronicDataSheet? dataSheet, DeviceConfigurationFile? configuration, CanOpenWriteOptions options)
    {
        using var content = new MemoryStream();
        if (format == DeviceDescriptionFormat.Xdc)
        {
            CanOpenFile.Xdc.WriteStream(configuration!, content, options);
        }
        else if (configuration is not null)
        {
            CanOpenFile.Dcf.WriteStream(configuration, content, options);
        }
        else if (format == DeviceDescriptionFormat.Eds)
        {
            CanOpenFile.Eds.WriteStream(dataSheet!, content, options);
        }
        else
        {
            CanOpenFile.Xdd.WriteStream(dataSheet!, content, options);
        }

        return content.ToArray();
    }

    private static IReadOnlySet<string>? NotCarriedBy(DeviceDescriptionFormat format, ElectronicDataSheet? dataSheet, DeviceConfigurationFile? configuration)
    {
        try
        {
            object model = format == DeviceDescriptionFormat.Xdc ? configuration! : dataSheet!;
            string text = model is DeviceConfigurationFile written
                ? CanOpenFile.Xdc.WriteToString(written)
                : CanOpenFile.Xdd.WriteToString((ElectronicDataSheet)model);
            return TryRead(format, text) is { } read ? XmlSaveCheck.Differences(model, Model(read)) : null;
        }
        catch (Exception ex) when (ex is WriteException or ModelValidationException)
        {
            // The write that follows reports it.
            return null;
        }
    }

    private async Task<DeviceDocument> SaveOpenedAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken)
    {
        // "Save as" keeps the format: converting between formats is not offered yet.
        if (!DeviceDescriptionFormats.TryFromPath(filePath, out DeviceDescriptionFormat format) || format != document.Format)
        {
            throw UnsupportedFormat(filePath);
        }

        if (document.SourceText is not { } originalText || document.SourceEncoding is not { } encoding)
        {
            throw new InvalidOperationException("The document does not carry the text and encoding it was read with.");
        }

        EdsFileInfo fileInfo = document.FileInfo;
        bool isOwnFile = RecentFileList.PathComparer.Equals(Path.GetFullPath(document.FilePath!), Path.GetFullPath(filePath));
        FileStamp previous = FileStamp.Of(fileInfo);
        string newText;
        byte[] fileHash;
        bool written = false;
        try
        {
            newText = Update(document, originalText);

            // A file that says what it said, saved to itself, stays as it is. Otherwise the file
            // records when it was changed, and under which name it was written.
            if (!isOwnFile || !string.Equals(newText, originalText, StringComparison.Ordinal))
            {
                StampModification(fileInfo, format);
                if (!isOwnFile)
                {
                    fileInfo.FileName = Path.GetFileName(filePath);
                }

                newText = Update(document, originalText);
            }

            // The document's own file, by whatever path, must still be the one that was read. Another
            // file is the user's choice to overwrite.
            byte[]? expectedHash = FilePaths.AreSameFile(document.FilePath!, filePath)
                ? document.FileHash ?? SHA256.HashData(Encode(originalText, encoding))
                : null;
            try
            {
                // Text that is the same can have been written with other bytes, and those stay.
                byte[] bytes = expectedHash is not null && string.Equals(newText, originalText, StringComparison.Ordinal)
                    ? await ReadUnchangedAsync(filePath, expectedHash, cancellationToken).ConfigureAwait(false) ?? Encode(newText, encoding)
                    : Encode(newText, encoding);
                fileHash = await ReplaceFileAsync(
                    filePath,
                    expectedHash,
                    (temporaryPath, token) => File.WriteAllBytesAsync(temporaryPath, bytes, token),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new DeviceDocumentException(DeviceDocumentError.Unwritable, ex.Message, ex);
            }

            written = true;
        }
        finally
        {
            // A failed or cancelled save leaves the model as it was.
            if (!written)
            {
                previous.Restore(fileInfo);
            }
        }

        // The file holds exactly this text in exactly this encoding. It is not read back: detecting
        // the encoding again could decide differently (Windows-1252 bytes that happen to be valid UTF-8).
        DeviceDocument saved = document.DataSheet is { } sheet
            ? DeviceDocument.ForDataSheet(filePath, document.Format, sheet, newText, encoding)
            : DeviceDocument.ForConfiguration(filePath, document.Format, document.Configuration!, newText, encoding);
        saved.NotCarried = document.NotCarried;
        saved.FileHash = fileHash;
        return saved;
    }

    // What the file holds, as long as it is what was read; otherwise the write that follows says what is wrong.
    private static async Task<byte[]?> ReadUnchangedAsync(string filePath, byte[] expectedHash, CancellationToken cancellationToken)
    {
        try
        {
            byte[] bytes = await File.ReadAllBytesAsync(filePath, cancellationToken).ConfigureAwait(false);
            return SHA256.HashData(bytes).AsSpan().SequenceEqual(expectedHash) ? bytes : null;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // Also a link whose file is gone.
            return null;
        }
    }

    // Only the lines that carry a change are touched; never the rewriting writer, which would
    // drop comments, ordering and spelling.
    private static string Update(DeviceDocument document, string originalText)
    {
        try
        {
            using IDisposable? projected = document.Format.IsIni() ? null : XmlProjection.Apply(document, originalText);
            string text = document.Format switch
            {
                DeviceDescriptionFormat.Eds => CanOpenFile.Eds.UpdateString(originalText, document.DataSheet!),
                DeviceDescriptionFormat.Dcf => WithoutAssumedNodeId(document, CanOpenFile.Dcf.UpdateString(WithNodeId(document, originalText), document.Configuration!)),
                DeviceDescriptionFormat.Xdd => CanOpenFile.Xdd.UpdateString(originalText, document.DataSheet!),
                _ => CanOpenFile.Xdc.UpdateString(originalText, document.Configuration!),
            };
            if (projected is not null)
            {
                projected.Dispose();
                EnsureCarried(document, text);
            }

            return text;
        }
        catch (Exception ex) when (ex is WriteException or ModelValidationException or ArgumentException or EdsParseException or XmlException or FormatException)
        {
            throw new DeviceDocumentException(DeviceDocumentError.Unwritable, ex.Message, ex);
        }
    }

    // The library compares numbers: a node-ID 1 that somebody entered is the 1 it takes for a missing one, and
    // is not written. It is when the text has another one before. The model is left alone (LeavesModelAlone).
    private static string WithNodeId(DeviceDocument document, string originalText)
    {
        if (document.SourceStatesNodeId || document.NodeId != 1)
        {
            return originalText;
        }

        DeviceConfigurationFile source = CanOpenFile.Dcf.ReadString(originalText);
        source.DeviceCommissioning.NodeId = 2;
        return CanOpenFile.Dcf.UpdateString(originalText, source);
    }

    // The other way round: undo can take back the node-ID that was saved to a file without one, and the library
    // would write the 1 that only stands for it.
    private static string WithoutAssumedNodeId(DeviceDocument document, string text)
        => StatedNodeId.IsAssumed(document.Commissioning!) && !StatedNodeId.IsAssumed(CanOpenFile.Dcf.ReadString(text).DeviceCommissioning)
            ? NodeIdValue().Replace(text, "${key}", 1)
            : text;

    [GeneratedRegex(@"(?<key>(?<=^|[\r\n])[ \t]*\[DeviceComm?issioning\][^\r\n]*(?:[\r\n]+(?![ \t]*\[)[^\r\n]*)*?[\r\n]+[ \t]*NodeID[ \t]*=)[^\r\n]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NodeIdValue();

    // UpdateString checks its result against what the library's writer writes, so a value the
    // writer ignores is left out without an error. Read the text back and refuse to lose it.
    private static void EnsureCarried(DeviceDocument document, string text)
    {
        DeviceDocument read = TryRead(document.Format, text)
            ?? throw new DeviceDocumentException(DeviceDocumentError.Unwritable, "The updated XML text cannot be read back.");
        string[] lost = [.. XmlSaveCheck.Differences(Model(document), Model(read)).Except(document.NotCarried).Order(StringComparer.Ordinal)];
        if (lost.Length > 0)
        {
            throw new DeviceDocumentException(
                DeviceDocumentError.Unwritable,
                $"The XML file cannot keep this change: {string.Join(", ", lost.Take(3))}{(lost.Length > 3 ? ", …" : string.Empty)}");
        }
    }

    private static object Model(DeviceDocument document) => (object?)document.DataSheet ?? document.Configuration!;

    private static DeviceDocument? TryRead(DeviceDescriptionFormat format, string text)
    {
        try
        {
            return format.IsConfiguration()
                ? DeviceDocument.ForNewConfiguration("read-back", format == DeviceDescriptionFormat.Dcf ? CanOpenFile.Dcf.ReadString(text) : CanOpenFile.Xdc.ReadString(text), format)
                : DeviceDocument.ForNewDataSheet("read-back", format == DeviceDescriptionFormat.Eds ? CanOpenFile.Eds.ReadString(text) : CanOpenFile.Xdd.ReadString(text), format);
        }
        catch (Exception ex) when (ex is EdsParseException or XmlException or FormatException)
        {
            return null;
        }
    }

    private static byte[] Encode(string text, SourceEncoding encoding)
    {
        try
        {
            return encoding.GetBytes(text);
        }
        catch (EncoderFallbackException ex)
        {
            throw new DeviceDocumentException(
                DeviceDocumentError.UnencodableText,
                $"The text contains a character that the file's encoding ({encoding.Encoding.WebName}) cannot represent: {ex.Message}",
                ex);
        }
    }

    // What a save writes into [FileInfo] by itself, to take it back when the file is not written.
    private readonly record struct FileStamp(string ModificationDate, string ModificationTime, string CreationTime, string FileName)
    {
        public static FileStamp Of(EdsFileInfo info) => new(info.ModificationDate, info.ModificationTime, info.CreationTime, info.FileName);

        public void Restore(EdsFileInfo info)
        {
            info.ModificationDate = ModificationDate;
            info.ModificationTime = ModificationTime;
            info.CreationTime = CreationTime;
            info.FileName = FileName;
        }
    }

    private static async Task<DecodedSource?> TryReadBackAsync(string filePath, bool isXml, CancellationToken cancellationToken)
    {
        try
        {
            return SourceTextDecoder.Decode(await File.ReadAllBytesAsync(filePath, cancellationToken).ConfigureAwait(false), isXml);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return null; // The save itself succeeded.
        }
    }

    private static readonly UTF8Encoding NewEdsEncoding = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Puts the file that <paramref name="writeTemporary"/> writes at <paramref name="targetPath"/> without ever
    /// leaving a half-written target: the content goes to a temporary file first, and then replaces
    /// the target, which survives as <c>&lt;name&gt;.bak</c> (<see cref="ReplacementFile"/>). When the
    /// target already holds exactly these bytes, nothing is touched and no backup is made.
    /// </summary>
    /// <param name="targetPath">The file to write.</param>
    /// <param name="expectedHash">
    /// The SHA-256 of what the target is expected to hold. When it holds something else, nothing is
    /// touched, the backup included. <see langword="null"/> to replace whatever is there. A target that
    /// is missing is written: there is nothing to lose.
    /// </param>
    /// <param name="writeTemporary">Writes the content to the path it is given.</param>
    /// <param name="cancellationToken">Cancels before the target is replaced.</param>
    /// <returns>The SHA-256 of what the target holds now.</returns>
    /// <exception cref="DeviceDocumentException">
    /// The target does not hold what was expected (<see cref="DeviceDocumentError.ChangedOnDisk"/>).
    /// </exception>
    private static async Task<byte[]> ReplaceFileAsync(string targetPath, byte[]? expectedHash, Func<string, CancellationToken, Task> writeTemporary, CancellationToken cancellationToken)
    {
        string fullPath = Path.GetFullPath(targetPath);
        if (new FileInfo(fullPath).LinkTarget is not null && File.ResolveLinkTarget(fullPath, returnFinalTarget: true) is { } linked)
        {
            // A link stays a link: the file it points to is replaced, and the backup lies beside that file.
            fullPath = linked.FullName;
        }

        using ReplacementFile replacement = await ReplacementFile.CreateAsync(
            fullPath, temporaryPath => writeTemporary(temporaryPath, cancellationToken)).ConfigureAwait(false);
        byte[] newHash = await HashFileAsync(replacement.TemporaryPath, cancellationToken).ConfigureAwait(false);

        if (!File.Exists(fullPath))
        {
            replacement.Move(overwrite: false);
            return newHash;
        }

        // Compared last, right before the replacement: what somebody else writes while the new
        // content is prepared counts as well. By content, because a time stamp can stay the
        // same over a change and change without one.
        byte[] currentHash = await HashFileAsync(fullPath, cancellationToken).ConfigureAwait(false);
        if (currentHash.AsSpan().SequenceEqual(newHash))
        {
            return newHash;
        }

        if (expectedHash is not null && !currentHash.AsSpan().SequenceEqual(expectedHash))
        {
            throw new DeviceDocumentException(
                DeviceDocumentError.ChangedOnDisk, $"'{fullPath}' has changed since it was read or last saved.");
        }

        if (File.GetAttributes(fullPath).HasFlag(FileAttributes.ReadOnly))
        {
            // Replacing needs write access to the folder only; a write-protected file stays as it is.
            throw new UnauthorizedAccessException($"'{fullPath}' is read-only.");
        }

        if (!OperatingSystem.IsWindows())
        {
            // The replacement is a new file; it keeps the permissions of the one it replaces.
            File.SetUnixFileMode(replacement.TemporaryPath, File.GetUnixFileMode(fullPath));
        }

        replacement.ReplaceWithBackup();
        return newHash;
    }

    // The file system decides whether the name is free, in one step with taking it: a check before that
    // would miss a file that appears in between.
    private static async Task<bool> TryCreateFileAsync(string targetPath, byte[] content, CancellationToken cancellationToken)
    {
        string fullPath = Path.GetFullPath(targetPath);
        using ReplacementFile created = await ReplacementFile.CreateAsync(
            fullPath, temporaryPath => File.WriteAllBytesAsync(temporaryPath, content, cancellationToken)).ConfigureAwait(false);
        try
        {
            created.Move(overwrite: false);
            return true;
        }
        catch (IOException) when (File.Exists(fullPath))
        {
            return false;
        }
    }

    private static async Task<byte[]> HashFileAsync(string path, CancellationToken cancellationToken)
        => SHA256.HashData(await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false));

    /// <inheritdoc />
    public string? GetSourceText(DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        return document.SourceText ?? Render(document).Text;
    }

    /// <inheritdoc />
    public PendingText GetPendingText(DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document.SourceText is not { } originalText)
        {
            // A saved document without its text is shown as the library writes it, and cannot be
            // saved: a save updates the text the file was read from.
            PendingText rendered = Render(document);
            return document.IsNew || rendered.Error is not null
                ? rendered
                : rendered with { Error = DeviceDocumentError.SourceTextMissing };
        }

        // No StampModification here: a save records the date and time of the save, which would make
        // every pending text differ from the one before and from the file, without a change of the user's.
        string text;
        try
        {
            text = Update(document, originalText);
        }
        catch (DeviceDocumentException ex)
        {
            return new PendingText(null, ex.Error, ex.Message);
        }

        // The save encodes the text in the file's encoding, and fails where that cannot be done.
        try
        {
            if (document.SourceEncoding is { } encoding)
            {
                _ = encoding.Encoding.GetByteCount(text);
            }
        }
        catch (EncoderFallbackException ex)
        {
            return new PendingText(text, DeviceDocumentError.UnencodableText, ex.Message);
        }

        return new PendingText(text);
    }

    /// <inheritdoc />
    public DeviceDocument? ReadSavedState(DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document is not { FilePath: { } path, SourceText: { } text })
        {
            return null;
        }

        try
        {
            return document.Format switch
            {
                DeviceDescriptionFormat.Eds => DeviceDocument.ForDataSheet(path, document.Format, CanOpenFile.Eds.ReadString(text), text, document.SourceEncoding),
                DeviceDescriptionFormat.Dcf => DeviceDocument.ForConfiguration(path, document.Format, CanOpenFile.Dcf.ReadString(text), text, document.SourceEncoding),
                DeviceDescriptionFormat.Xdd => DeviceDocument.ForDataSheet(path, document.Format, CanOpenFile.Xdd.ReadString(text), text, document.SourceEncoding),
                _ => DeviceDocument.ForConfiguration(path, document.Format, CanOpenFile.Xdc.ReadString(text), text, document.SourceEncoding),
            };
        }
        catch (Exception ex) when (ex is EdsParseException or XmlException or FormatException)
        {
            return null;
        }
    }

    // A document without text of its own (a new one, or one that was saved and could not be read
    // back): what the library writes for it, in the format the document has.
    private static PendingText Render(DeviceDocument document)
    {
        try
        {
            return new PendingText(document.Format switch
            {
                DeviceDescriptionFormat.Eds => CanOpenFile.Eds.WriteToString(document.DataSheet!),
                DeviceDescriptionFormat.Xdd => CanOpenFile.Xdd.WriteToString(document.DataSheet!),
                DeviceDescriptionFormat.Dcf => CanOpenFile.Dcf.WriteToString(document.Configuration!),
                DeviceDescriptionFormat.Xdc => CanOpenFile.Xdc.WriteToString(document.Configuration!),
                _ => null,
            });
        }
        catch (Exception ex) when (ex is WriteException or ModelValidationException)
        {
            return new PendingText(null, DeviceDocumentError.Unwritable, ex.Message);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<IniValidationIssue> ValidateSource(DeviceDocument document, string sourceText, SourceValidationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(sourceText);

        return document.Format.IsIni() ? ValidateIni(document, sourceText, options ?? SourceValidationOptions.BaseRules) : [];
    }

    // The text is that of an EDS or DCF, or an XDD or XDC written as one (ProfileCheck). An override
    // given here goes before those of the project configuration.
    internal static IReadOnlyList<IniValidationIssue> ValidateIni(DeviceDocument document, string sourceText, SourceValidationOptions options, string? silencedRule = null)
    {
        CanOpenIniFormat format = document.Format.IsConfiguration() ? CanOpenIniFormat.Dcf : CanOpenIniFormat.Eds;
        var validatorOptions = new CanOpenIniValidationOptions
        {
            IncludeProfileValidation = options.CheckProfile,
            IncludeReaderDiagnostics = options.IncludeReaderDiagnostics,
            DataSheet = options.DataSheet?.DataSheet,
            DataSheetName = options.DataSheet?.FileName,
            SeverityOverrides = silencedRule is null ? new Dictionary<string, IniValidationSeverity?>() : new Dictionary<string, IniValidationSeverity?> { [silencedRule] = null },
        };
        if (options.Rules is { } rules && document.FilePath is { } path)
        {
            // The project configuration of edsdcf-check.json: severities per rule, as the tool applies them.
            validatorOptions = rules.Apply(path, validatorOptions);
        }

        // From the model, which was read from this text: the reader decides what a file with a
        // commented section header or a duplicate entry declares, and the panel's chip asks it too.
        bool profileHasRules = DeviceProfiles.GetDeviceProfile(document) is { } profile && DeviceProfiles.IsChecked(profile);
        try
        {
            return [.. CanOpenIniValidator.ValidateString(sourceText, format, document.FileName, validatorOptions, CancellationToken.None)
                .Where(i => IsWorthShowing(i, profileHasRules))];
        }
#pragma warning disable CA1031 // A finding that cannot be computed must never take the source view down with it.
        catch (Exception ex) when (ex is not OutOfMemoryException)
#pragma warning restore CA1031
        {
            return [];
        }
    }

    // The base rules report facts the model validation reports as well (a missing mandatory
    // object), and the panel would show them twice; only those with a line are kept, because the
    // line is what the model's finding lacks. Profile findings, reader diagnostics and
    // what contradicts the data sheet have no counterpart in the model validation, so they stay with or without a line. The exception is
    // PRF004 for a profile the library has no rules for (profile 0 is the common case): "no
    // implemented rule set" says nothing about the file, and the panel's profile chip tells the
    // same without counting as a warning. For a profile it does check, PRF004 names what could
    // not be checked in this file (an unknown control mode of a CiA 408 device), and stays.
    internal static bool IsWorthShowing(IniValidationIssue issue, bool profileHasRules)
        => (profileHasRules || !string.Equals(issue.Code, "PRF004", StringComparison.OrdinalIgnoreCase))
            && (issue.Line is > 0 || FindingOrigins.OfRaw(issue.Code) is FindingOrigin.Profile or FindingOrigin.Reader or FindingOrigin.DataSheet);

    // Beyond the library's defaults: what CiA 306 makes mandatory must be there. That is the
    // objects 1000h, 1001h and 1018h, a name for every object, a data type for every VAR, the
    // file, vendor and product name, and for a DCF its node-ID and bit rate.
    private static readonly CanOpenValidationOptions ValidationOptions = new() { RequireMandatoryEntries = true };

    /// <inheritdoc />
    public IReadOnlyList<ValidationIssue> Validate(DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        return document.DataSheet is { } dataSheet
            ? CanOpenFile.Validate(dataSheet, ValidationOptions)
            : CanOpenFile.Validate(document.Configuration!, ValidationOptions);
    }

    /// <summary>"Sample Valve Controller" → <c>sample-valve-controller.eds</c>.</summary>
    internal static string SuggestFileName(string productName)
    {
        var name = new StringBuilder(productName.Length);
        foreach (char c in productName.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                name.Append(c);
            }
            else if (name.Length > 0 && name[^1] != '-')
            {
                name.Append('-');
            }
        }

        string slug = name.ToString().Trim('-');
        return (slug.Length == 0 ? "device" : slug) + ".eds";
    }

    private static DeviceDocumentException UnsupportedFormat(string filePath) => new(
        DeviceDocumentError.UnsupportedFormat,
        $"'{Path.GetExtension(filePath)}' is not a supported device description format.");

    // CiA 306 prescribes these two formats: "hh:mm(AM|PM)" and "mm-dd-yyyy". XML keeps the time as xs:time,
    // which is what the reader hands back; a time in the form of CiA 306 would be written converted and
    // read back as another text.
    private static string TimeFormat(DeviceDescriptionFormat format) => format.IsIni() ? "hh:mmtt" : "HH:mm:ss";

    private void StampCreation(EdsFileInfo fileInfo)
    {
        DateTimeOffset now = timeProvider.GetLocalNow();
        fileInfo.CreationTime = now.ToString(TimeFormat(DeviceDescriptionFormat.Eds), CultureInfo.InvariantCulture);
        fileInfo.CreationDate = now.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture);
    }

    private void StampModification(EdsFileInfo fileInfo, DeviceDescriptionFormat format = DeviceDescriptionFormat.Eds)
    {
        DateTimeOffset now = timeProvider.GetLocalNow();
        fileInfo.ModificationTime = now.ToString(TimeFormat(format), CultureInfo.InvariantCulture);
        fileInfo.ModificationDate = now.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture);
    }
}

using System.Globalization;
using System.Text;
using System.Xml;
using EdsDcfNet;
using EdsDcfNet.Exceptions;
using EdsDcfNet.Models;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Templates;

namespace EdsDcfStudio.Core.Documents;

/// <inheritdoc />
/// <param name="timeProvider">Supplies the creation and modification time stamps written into files.</param>
public sealed class DeviceDocumentService(TimeProvider timeProvider) : IDeviceDocumentService
{
    /// <summary>Name written to <c>CreatedBy</c> and <c>ModifiedBy</c>.</summary>
    public const string ToolName = "EdsDcf Studio";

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
            string text = SourceTextDecoder.Decode(bytes, isXml: !format.IsIni());
            using var stream = new MemoryStream(bytes, writable: false);

            return format switch
            {
                DeviceDescriptionFormat.Eds => DeviceDocument.ForDataSheet(filePath, format, CanOpenFile.Eds.ReadString(text), text),
                DeviceDescriptionFormat.Dcf => DeviceDocument.ForConfiguration(filePath, format, CanOpenFile.Dcf.ReadString(text), text),
                DeviceDescriptionFormat.Xdd => DeviceDocument.ForDataSheet(
                    filePath, format, await CanOpenFile.Xdd.ReadStreamAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false), text),
                DeviceDescriptionFormat.Xdc => DeviceDocument.ForConfiguration(
                    filePath, format, await CanOpenFile.Xdc.ReadStreamAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false), text),
                _ => throw UnsupportedFormat(filePath),
            };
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

    /// <inheritdoc />
    public DeviceDocument CreateFromTemplate(DeviceTemplate template, NewDeviceOptions options)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(options);

        ElectronicDataSheet dataSheet = CanOpenFile.Eds.ReadString(template.ReadContent());
        string productName = string.IsNullOrWhiteSpace(options.ProductName) ? "New device" : options.ProductName.Trim();
        string fileName = SuggestFileName(productName);

        dataSheet.DeviceInfo.VendorName = options.VendorName.Trim();
        dataSheet.DeviceInfo.ProductName = productName;

        // A new device starts at revision 1.0 of its own file, whatever the template said.
        dataSheet.FileInfo.FileName = fileName;
        dataSheet.FileInfo.FileVersion = 1;
        dataSheet.FileInfo.FileRevision = 0;
        dataSheet.FileInfo.CreatedBy = ToolName;
        StampCreation(dataSheet.FileInfo);
        StampModification(dataSheet.FileInfo);

        return DeviceDocument.ForNewDataSheet(fileName, dataSheet);
    }

    /// <inheritdoc />
    public async Task<DeviceDocument> SaveAsync(DeviceDocument document, string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!document.IsNew || document.DataSheet is not { } dataSheet)
        {
            throw new InvalidOperationException("Only a new document can be saved; see IDeviceDocumentService.SaveAsync.");
        }

        if (!DeviceDescriptionFormats.TryFromPath(filePath, out DeviceDescriptionFormat format) || format.IsConfiguration())
        {
            throw UnsupportedFormat(filePath);
        }

        dataSheet.FileInfo.FileName = Path.GetFileName(filePath);
        StampModification(dataSheet.FileInfo);

        try
        {
            if (format == DeviceDescriptionFormat.Eds)
            {
                await CanOpenFile.Eds.WriteFileAsync(dataSheet, filePath, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await CanOpenFile.Xdd.WriteFileAsync(dataSheet, filePath, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WriteException or ModelValidationException)
        {
            throw new DeviceDocumentException(DeviceDocumentError.Unwritable, ex.Message, ex);
        }

        // What the file holds now, as the next open would read it. The file is written at this
        // point: when it cannot be read back, the document is saved all the same and shows the
        // text the library renders instead.
        string? written = null;
        try
        {
            written = SourceTextDecoder.Decode(await File.ReadAllBytesAsync(filePath, cancellationToken).ConfigureAwait(false), isXml: format == DeviceDescriptionFormat.Xdd);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            // Nothing to add: the save itself succeeded.
        }

        return DeviceDocument.ForDataSheet(filePath, format, dataSheet, written);
    }

    /// <inheritdoc />
    public string? GetSourceText(DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document.SourceText is not null || document.DataSheet is not { } dataSheet)
        {
            return document.SourceText;
        }

        try
        {
            // A new document, which is an EDS, or one that was saved and could not be read back:
            // the text in the format the document has.
            return document.Format switch
            {
                DeviceDescriptionFormat.Eds => CanOpenFile.Eds.WriteToString(dataSheet),
                DeviceDescriptionFormat.Xdd => CanOpenFile.Xdd.WriteToString(dataSheet),
                _ => null,
            };
        }
        catch (Exception ex) when (ex is WriteException or ModelValidationException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<IniValidationIssue> ValidateSource(DeviceDocument document, string sourceText)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(sourceText);

        if (!document.Format.IsIni())
        {
            return [];
        }

        CanOpenIniFormat format = document.Format == DeviceDescriptionFormat.Dcf ? CanOpenIniFormat.Dcf : CanOpenIniFormat.Eds;
        try
        {
            return [.. CanOpenIniValidator.ValidateString(sourceText, format, document.FileName).Where(i => i.Line is > 0)];
        }
#pragma warning disable CA1031 // A finding that cannot be computed must never take the source view down with it.
        catch (Exception ex) when (ex is not OutOfMemoryException)
#pragma warning restore CA1031
        {
            return [];
        }
    }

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

    // CiA 306 prescribes these two formats: "hh:mm(AM|PM)" and "mm-dd-yyyy".
    private void StampCreation(EdsFileInfo fileInfo)
    {
        DateTimeOffset now = timeProvider.GetLocalNow();
        fileInfo.CreationTime = now.ToString("hh:mmtt", CultureInfo.InvariantCulture);
        fileInfo.CreationDate = now.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture);
    }

    private void StampModification(EdsFileInfo fileInfo)
    {
        DateTimeOffset now = timeProvider.GetLocalNow();
        fileInfo.ModificationTime = now.ToString("hh:mmtt", CultureInfo.InvariantCulture);
        fileInfo.ModificationDate = now.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture);
        fileInfo.ModifiedBy = ToolName;
    }
}

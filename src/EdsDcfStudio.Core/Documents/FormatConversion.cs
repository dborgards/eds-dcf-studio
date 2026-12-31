using System.Globalization;
using System.Xml;
using EdsDcfNet;
using EdsDcfNet.Exceptions;
using EdsDcfNet.Models;

namespace EdsDcfStudio.Core.Documents;

/// <summary>What happened to something of the source that the converted document does not say the same way.</summary>
public enum ConversionLossKind
{
    /// <summary>The converted document does not have it.</summary>
    Dropped,

    /// <summary>The converted document says something else.</summary>
    Altered,

    /// <summary>The converted document says something the source did not.</summary>
    Added,
}

/// <summary>One difference between a source document and what its conversion carries.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Place">
/// Where, as the source format spells it: a section (<c>[DeviceInfo]</c>) or an XML element path
/// (<c>TransportLayers/PhysicalLayer/baudRate</c>); <see cref="CommentsPlace"/> for comments of the source file.
/// </param>
/// <param name="Item">
/// The key, attribute (<c>@name</c>) or child element; empty when the whole section or element is meant.
/// </param>
/// <param name="Before">The value in the source; empty when it has none.</param>
/// <param name="After">The value in the converted document; empty when it has none.</param>
/// <param name="Index">The object the difference belongs to, when it belongs to one.</param>
/// <param name="SubIndex">The sub-object, when it belongs to one.</param>
public sealed record ConversionLoss(
    ConversionLossKind Kind,
    string Place,
    string Item = "",
    string Before = "",
    string After = "",
    ushort? Index = null,
    byte? SubIndex = null)
{
    /// <summary>
    /// The <see cref="Place"/> of the comments of the source file (<c>;</c> lines, XML comments);
    /// <see cref="Before"/> is their number.
    /// </summary>
    public const string CommentsPlace = "comments";
}

/// <summary>A converted model and the report of what it does not carry as the source had it.</summary>
/// <param name="DataSheet">The model of an EDS or XDD; otherwise <see langword="null"/>.</param>
/// <param name="Configuration">The model of a DCF or XDC; otherwise <see langword="null"/>.</param>
/// <param name="Losses">The differences, in the order of the source format.</param>
public sealed record ConvertedModel(
    ElectronicDataSheet? DataSheet,
    DeviceConfigurationFile? Configuration,
    IReadOnlyList<ConversionLoss> Losses);

/// <summary>
/// Converts between the INI and XML formats of the same kind of description (EDS and XDD, DCF and
/// XDC). EdsDcfNet reads both into one model, so a conversion is writing the model in the other
/// format and reading it back; what is read back is the new document, and the report is what
/// differs from the source when both are written in the source's format
/// (docs/decisions/0022-conversion-reports-its-losses.md).
/// </summary>
public static class FormatConversion
{
    /// <summary>The format <paramref name="format"/> converts into: EDS and XDD, DCF and XDC.</summary>
    public static DeviceDescriptionFormat CounterpartOf(DeviceDescriptionFormat format) => format switch
    {
        DeviceDescriptionFormat.Eds => DeviceDescriptionFormat.Xdd,
        DeviceDescriptionFormat.Xdd => DeviceDescriptionFormat.Eds,
        DeviceDescriptionFormat.Dcf => DeviceDescriptionFormat.Xdc,
        DeviceDescriptionFormat.Xdc => DeviceDescriptionFormat.Dcf,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown format."),
    };

    /// <summary>
    /// The model of <paramref name="source"/> as it is now, converted to <paramref name="target"/>.
    /// The source is not changed.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="target"/> is not the counterpart of the source's format.</exception>
    /// <exception cref="DeviceDocumentException">The model cannot be written or read back.</exception>
    public static ConvertedModel Convert(DeviceDocument source, DeviceDescriptionFormat target)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (target != CounterpartOf(source.Format))
        {
            throw new ArgumentException($"A {source.Format} converts to {CounterpartOf(source.Format)} only.", nameof(target));
        }

        try
        {
            string written = Write(source.DataSheet, source.Configuration, target);
            DeviceDocument read = Read(written, source.FileName, target);
            ElectronicDataSheet? dataSheet = read.DataSheet;
            DeviceConfigurationFile? configuration = read.Configuration;

            string before = Write(source.DataSheet, source.Configuration, source.Format);
            string after = Write(dataSheet, configuration, source.Format);
            List<ConversionLoss> losses = [.. ConversionComparison.Compare(before, after, source.Format.IsIni())];
            if (source.Format.IsIni())
            {
                losses.RemoveAll(loss => IsOnlyUnwritten(loss, source.ObjectDictionary, dataSheet?.ObjectDictionary ?? configuration!.ObjectDictionary));
            }
            if (source.SourceText is { } text && ConversionComparison.CountComments(text, source.Format.IsIni()) is > 0 and var comments)
            {
                losses.Insert(0, new ConversionLoss(ConversionLossKind.Dropped, ConversionLoss.CommentsPlace, Before: comments.ToString(CultureInfo.InvariantCulture)));
            }

            // The other format cannot leave the node-ID out, so the 1 the reader took is written. The report says so.
            if (source.Configuration is { } node && StatedNodeId.IsAssumed(node.DeviceCommissioning))
            {
                losses.Add(new ConversionLoss(ConversionLossKind.Added, "[DeviceComissioning]", "NodeID", After: node.DeviceCommissioning.NodeId.ToString(CultureInfo.InvariantCulture)));
            }

            return new ConvertedModel(dataSheet, configuration, losses);
        }
        catch (Exception ex) when (ex is WriteException or ModelValidationException or EdsParseException or XmlException or FormatException)
        {
            throw new DeviceDocumentException(DeviceDocumentError.Unwritable, ex.Message, ex);
        }
    }

    /// <summary>
    /// The text the library writes for <paramref name="document"/> in its own format: one spelling
    /// and one order for whatever the file had. Not for saving.
    /// </summary>
    /// <exception cref="DeviceDocumentException">The model cannot be written.</exception>
    internal static string WriteCanonical(DeviceDocument document) => WriteAs(document, document.Format);

    /// <summary>The text the library writes for <paramref name="document"/> in its own format or its counterpart. Not for saving.</summary>
    /// <exception cref="DeviceDocumentException">The model cannot be written in that format.</exception>
    internal static string WriteAs(DeviceDocument document, DeviceDescriptionFormat format)
    {
        try
        {
            return Write(document.DataSheet, document.Configuration, format);
        }
        catch (Exception ex) when (ex is WriteException or ModelValidationException)
        {
            throw new DeviceDocumentException(DeviceDocumentError.Unwritable, ex.Message, ex);
        }
    }

    /// <summary>Reads <paramref name="text"/> as a document without a file. The library's exceptions are the caller's to handle.</summary>
    internal static DeviceDocument Read(string text, string fileName, DeviceDescriptionFormat format) => format switch
    {
        DeviceDescriptionFormat.Eds => DeviceDocument.ForNewDataSheet(fileName, CanOpenFile.Eds.ReadString(text), format),
        DeviceDescriptionFormat.Dcf => DeviceDocument.ForNewConfiguration(fileName, CanOpenFile.Dcf.ReadString(text), format),
        DeviceDescriptionFormat.Xdd => DeviceDocument.ForNewDataSheet(fileName, CanOpenFile.Xdd.ReadString(text), format),
        _ => DeviceDocument.ForNewConfiguration(fileName, CanOpenFile.Xdc.ReadString(text), format),
    };

    private static string Write(ElectronicDataSheet? dataSheet, DeviceConfigurationFile? configuration, DeviceDescriptionFormat format) => format switch
    {
        DeviceDescriptionFormat.Eds => CanOpenFile.Eds.WriteToString(dataSheet!),
        DeviceDescriptionFormat.Dcf => CanOpenFile.Dcf.WriteToString(configuration!),
        DeviceDescriptionFormat.Xdd => CanOpenFile.Xdd.WriteToString(dataSheet!),
        _ => CanOpenFile.Xdc.WriteToString(configuration!),
    };

    // The INI writers state type, access, default and mapping of an array or record only while it is
    // stored with CompactSubObj. Expanded, the object still holds them (and the XML carries them),
    // so the text comparison alone would call them lost.
    private static bool IsOnlyUnwritten(ConversionLoss loss, ObjectDictionary source, ObjectDictionary converted)
    {
        if (loss is not { Kind: ConversionLossKind.Dropped, Index: { } index, SubIndex: null }
            || !source.Objects.TryGetValue(index, out CanOpenObject? original)
            || original.CompactSubObj is not > 0
            || !converted.Objects.TryGetValue(index, out CanOpenObject? entry))
        {
            return false;
        }

        return loss.Item switch
        {
            "DataType" => entry.DataType == original.DataType,
            "AccessType" => entry.AccessType == original.AccessType,
            "DefaultValue" => entry.DefaultValue == original.DefaultValue,
            "PDOMapping" => entry.PdoMapping == original.PdoMapping,
            _ => false,
        };
    }
}

using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Comparison;

/// <summary>
/// Compares two device descriptions by what they say, not by their lines
/// (docs/decisions/0023-comparison-by-meaning.md). Objects are paired by index and sub-index and
/// compared attribute by attribute; every other section is compared in the form the library's
/// writer gives it, so that spelling and order do not count.
/// </summary>
/// <remarks>
/// What one of the two formats has no place for is no difference: an EDS and an XDD are both
/// brought into the form that survives a conversion, and an EDS and a DCF are compared without
/// what only a configuration has. The comments of the files (<c>;</c> lines, XML comments) are
/// not part of the model and are not compared.
/// </remarks>
public static class DocumentComparison
{
    /// <summary>The differences from <paramref name="left"/> to <paramref name="right"/>: other sections first, then the objects by index.</summary>
    /// <param name="left">The document compared from, usually the older one.</param>
    /// <param name="right">The document compared to.</param>
    /// <exception cref="DeviceDocumentException">A model cannot be brought into the form it is compared in.</exception>
    public static IReadOnlyList<ComparisonEntry> Compare(DeviceDocument left, DeviceDocument right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        (left, right) = InOneSyntax(left, right);
        bool xml = !left.Format.IsIni();
        bool sameKind = (left.Configuration is null) == (right.Configuration is null);
        return
        [
            .. SectionComparison.Compare(FormatConversion.WriteCanonical(left), FormatConversion.WriteCanonical(right), !xml, sameKind),
            .. ObjectComparison.Compare(left, right, xml),
        ];
    }

    /// <summary>The documents as they are compared: an INI file and an XML file both as INI, with what either can say.</summary>
    /// <exception cref="DeviceDocumentException">A model cannot be brought into that form.</exception>
    internal static (DeviceDocument Left, DeviceDocument Right) InOneSyntax(DeviceDocument left, DeviceDocument right)
        => left.Format.IsIni() == right.Format.IsIni() ? (left, right) : (ToCommonForm(left), ToCommonForm(right));

    // An INI file and an XML file meet in the INI model, and the INI side goes through XML first:
    // both sides then lack what either format cannot say (ADR 0022 lists what that is).
    private static DeviceDocument ToCommonForm(DeviceDocument document)
        => document.Format.IsIni() ? Convert(Convert(document)) : Convert(document);

    /// <summary>The document in the other syntax: an EDS as an XDD, an XDC as a DCF, and so on.</summary>
    /// <exception cref="DeviceDocumentException">The model cannot be written or read back.</exception>
    internal static DeviceDocument Convert(DeviceDocument document)
    {
        DeviceDescriptionFormat target = FormatConversion.CounterpartOf(document.Format);
        ConvertedModel converted = FormatConversion.Convert(document, target);
        return converted.DataSheet is { } dataSheet
            ? DeviceDocument.ForNewDataSheet(document.FileName, dataSheet, target)
            : DeviceDocument.ForNewConfiguration(document.FileName, converted.Configuration!, target);
    }
}

using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Validation;

/// <summary>
/// Brings a document to the profile rules of EdsDcfNet, which read EDS and DCF text. An XDD is
/// written as an EDS and an XDC as a DCF for that, in memory only
/// (docs/decisions/0028-profile-objects-from-the-validation-rules.md).
/// </summary>
internal static class ProfileCheck
{
    /// <summary>The text the profile rules read for <paramref name="document"/>, and its dialect.</summary>
    /// <param name="document">The document as it is now.</param>
    /// <param name="text">The text of the document as it is now; for an EDS or DCF the rules read it as it is.</param>
    /// <returns>
    /// <see langword="null"/> for a document without text, and for an XDD or XDC with something no
    /// EDS or DCF can hold, such as a name with a line break.
    /// </returns>
    internal static (string Text, CanOpenIniFormat Format)? TextFor(DeviceDocument document, string? text)
    {
        string? readable = text is null || document.Format.IsIni() ? text : WriteAsIni(document);
        return readable is null ? null : (readable, document.Format.IsConfiguration() ? CanOpenIniFormat.Dcf : CanOpenIniFormat.Eds);
    }

    /// <summary>What the profile rules find in an XDD or XDC. The findings name objects, but no line: the file has none of the lines the rules read. The merge with the text's map gives each finding the line of its path.</summary>
    /// <param name="document">The XDD or XDC as it is now.</param>
    /// <param name="options">The options of the validation; the severities of its project configuration apply.</param>
    /// <returns><see langword="null"/> when the rules cannot read the document.</returns>
    internal static IReadOnlyList<DocumentFinding>? FindInXml(DeviceDocument document, SourceValidationOptions options)
    {
        if (WriteAsIni(document) is not { } text)
        {
            return null;
        }

        SourceMap map = SourceMap.Parse(SourceMap.SplitLines(text));
        SourceValidationOptions profileOnly = options with { CheckProfile = true, IncludeReaderDiagnostics = false };
        return [.. DeviceDocumentService.ValidateIni(document, text, profileOnly)
            .Where(i => FindingOrigins.OfRaw(i.Code) == FindingOrigin.Profile)
            .Select(i => DocumentFinding.FromText(i, map) with { Line = null })];
    }

    private static string? WriteAsIni(DeviceDocument document)
    {
        try
        {
            return FormatConversion.WriteAs(document, FormatConversion.CounterpartOf(document.Format));
        }
        catch (DeviceDocumentException)
        {
            return null;
        }
    }
}

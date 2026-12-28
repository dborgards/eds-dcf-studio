using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Validation;

/// <summary>
/// Brings a document to the rules of EdsDcfNet that read EDS and DCF text only: those of the CAN-IDs, those
/// of the device profiles, and those that hold a configuration against its data sheet. An XDD is
/// written as an EDS and an XDC as a DCF for that, in memory only
/// (docs/decisions/0028-profile-objects-from-the-validation-rules.md).
/// </summary>
internal static class ProfileCheck
{
    // Nothing else tells the values of an XDC that are outside its own limits, so the check against the
    // XDD must not leave them to this rule.
    private const string OutsideOwnLimits = "VAL004";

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

    /// <summary>What these rules find in an XDD or XDC. The findings name objects, but no line: the file has none of the lines the rules read. The merge with the text's map gives each finding the line of its path.</summary>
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
        return [.. DeviceDocumentService.ValidateIni(document, text, options with { IncludeReaderDiagnostics = false }, OutsideOwnLimits)
            .Select(i => DocumentFinding.FromText(i, map) with { Line = null })
            .Where(f => f.Origin is FindingOrigin.Profile or FindingOrigin.DataSheet || IsAboutCanId(f.Code))
            .Select(f => f.Origin == FindingOrigin.DataSheet ? InXdc(f) : f)];
    }

    // COB001 to COB003. The other base rules are about the structure of an EDS or DCF, which the file does not
    // have, or about what the model validation reports for it already.
    private static bool IsAboutCanId(string? code) => code?.StartsWith("COB", StringComparison.OrdinalIgnoreCase) == true;

    // An XDC has no sections: beside the objects the place is the path in the model, as for the model validation.
    private static DocumentFinding InXdc(DocumentFinding finding)
    {
        DocumentFinding named = finding with
        {
            Section = null,
            IsFromSource = false,
            IsXml = true,
            Message = finding.Message.Replace(" are missing in the DCF: ", " are missing in the XDC: ", StringComparison.Ordinal),
        };
        if (finding.ObjectIndex is not null || finding.Key is null)
        {
            return named;
        }

        string path = $"{(finding.Section == "DeviceInfo" ? "DeviceInfo" : "DeviceCommissioning")}.{finding.Key}";
        return named with { Key = null, Path = path, Location = path };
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

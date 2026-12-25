using System.Reflection;
using EdsDcfNet.Diagnostics;

namespace EdsDcfStudio.Core.Validation;

/// <summary>Which pass of the validation a finding comes from.</summary>
public enum FindingOrigin
{
    /// <summary>The model validation (<c>CanOpenFile.Validate</c>): a path in the model, no line.</summary>
    Model,

    /// <summary>The base rules of the raw-text validator: a line, a section and a key.</summary>
    Text,

    /// <summary>The device-profile rules (<c>PRFnnn</c>) of the raw-text validator.</summary>
    Profile,

    /// <summary>A diagnostic of the EdsDcfNet reader: something it tolerated, or the reason it gave up.</summary>
    Reader,

    /// <summary>The check of a DCF against the EDS it is based on (<c>REFnnn</c>, <see cref="DataSheetCheck"/>).</summary>
    DataSheet,
}

/// <summary>Tells the origin of a raw-text finding from its rule code.</summary>
public static class FindingOrigins
{
    // Reader diagnostics keep their own codes (INVALID_NODE_ID, INI_DUPLICATE_KEY, …); the two
    // that the validator invents for a diagnostic without code and for an aborted read are LIB001 and LIB002.
    private static readonly HashSet<string> ReaderCodes = new(
        typeof(ParseDiagnosticCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Concat(["LIB001", "LIB002"]),
        StringComparer.OrdinalIgnoreCase);

    /// <summary>The origin of a finding of the raw-text validator with the given code.</summary>
    /// <param name="code">The finding's rule code; may be <see langword="null"/>.</param>
    public static FindingOrigin OfRaw(string? code)
    {
        if (string.IsNullOrEmpty(code))
        {
            return FindingOrigin.Text;
        }

        if (code.StartsWith("PRF", StringComparison.OrdinalIgnoreCase))
        {
            return FindingOrigin.Profile;
        }

        return ReaderCodes.Contains(code) ? FindingOrigin.Reader : FindingOrigin.Text;
    }
}

using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Objects;

/// <summary>Sets the configured value of an entry (<c>ParameterValue</c> of a DCF or XDC) from its default value.</summary>
public static class ConfiguredValues
{
    /// <summary>
    /// The configured value that makes an entry what its default value says: the default as written,
    /// with a <c>$NODEID</c> expression evaluated as a new DCF has it (<see cref="DcfFromEds"/>). An
    /// expression without a result stays an expression.
    /// </summary>
    /// <param name="configured">The value the entry has.</param>
    /// <param name="defaultValue"><c>DefaultValue</c> as written.</param>
    /// <param name="dataType">The CiA 301 data type index of the entry.</param>
    /// <param name="nodeId">The node-ID of the configuration, if it has one.</param>
    /// <returns>
    /// The value to set, or <see langword="null"/> when there is nothing to change: no default value,
    /// or a configured value that is the same, also in another notation (<c>10</c> and <c>0x0A</c>).
    /// </returns>
    public static string? FromDefault(string? configured, string? defaultValue, ushort? dataType, byte? nodeId)
    {
        if (string.IsNullOrWhiteSpace(defaultValue))
        {
            return null;
        }

        string value = DcfFromEds.ConfiguredValue(null, defaultValue, dataType, nodeId ?? 0)!;
        return IsSame(configured, value, dataType) ? null : value;
    }

    private static bool IsSame(string? configured, string value, ushort? dataType)
        => string.Equals(configured, value, StringComparison.Ordinal)
            || (dataType is { } type
                && ValueNotation.IsInteger(type)
                && ValueNotation.ReadInteger(configured, type) is { } number
                && number == ValueNotation.ReadInteger(value, type));
}

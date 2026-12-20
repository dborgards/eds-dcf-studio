namespace EdsDcfStudio.Core.Documents;

/// <summary>The CANopen device description formats the studio can open.</summary>
public enum DeviceDescriptionFormat
{
    /// <summary>Electronic Data Sheet (CiA 306, INI syntax).</summary>
    Eds,

    /// <summary>Device Configuration File (CiA 306, INI syntax).</summary>
    Dcf,

    /// <summary>XML Device Description (CiA 311).</summary>
    Xdd,

    /// <summary>XML Device Configuration (CiA 311).</summary>
    Xdc,
}

/// <summary>Maps file names to <see cref="DeviceDescriptionFormat"/> values.</summary>
public static class DeviceDescriptionFormats
{
    /// <summary>The file extensions the studio opens, lower case, with the leading dot.</summary>
    public static IReadOnlyList<string> Extensions { get; } = [".eds", ".dcf", ".xdd", ".xdc"];

    /// <summary>Determines the format from the extension of <paramref name="path"/>.</summary>
    /// <returns><see langword="false"/> when the extension is not a supported format.</returns>
    public static bool TryFromPath(string path, out DeviceDescriptionFormat format)
    {
        ArgumentNullException.ThrowIfNull(path);

        DeviceDescriptionFormat? detected = Path.GetExtension(path).ToUpperInvariant() switch
        {
            ".EDS" => DeviceDescriptionFormat.Eds,
            ".DCF" => DeviceDescriptionFormat.Dcf,
            ".XDD" => DeviceDescriptionFormat.Xdd,
            ".XDC" => DeviceDescriptionFormat.Xdc,
            _ => null,
        };

        format = detected ?? default;
        return detected.HasValue;
    }

    /// <summary>
    /// <see langword="true"/> for the formats that describe a configured node (DCF, XDC) rather
    /// than a device type (EDS, XDD).
    /// </summary>
    public static bool IsConfiguration(this DeviceDescriptionFormat format)
        => format is DeviceDescriptionFormat.Dcf or DeviceDescriptionFormat.Xdc;

    /// <summary>
    /// <see langword="true"/> for the formats written as INI text (EDS, DCF), <see langword="false"/>
    /// for the XML formats (XDD, XDC).
    /// </summary>
    public static bool IsIni(this DeviceDescriptionFormat format)
        => format is DeviceDescriptionFormat.Eds or DeviceDescriptionFormat.Dcf;
}

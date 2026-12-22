using System.Reflection;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Templates;

/// <summary>
/// A device description to start a new device from. Each template is a complete, valid EDS that
/// ships inside the application.
/// </summary>
/// <param name="Id">Stable identifier; also the name of the embedded <c>&lt;id&gt;.eds</c> file.</param>
/// <param name="DeviceProfile">
/// The number of the CiA device profile the template follows (401, 402, 404, 406, 408), or
/// <see langword="null"/> for a device that implements the CiA 301 communication profile only.
/// </param>
public sealed record DeviceTemplate(string Id, int? DeviceProfile)
{
    /// <summary>The template's EDS text.</summary>
    public string ReadContent()
    {
        Assembly assembly = typeof(DeviceTemplate).Assembly;
        string resourceName = $"{typeof(DeviceTemplate).Namespace}.{Id}.eds";

        using Stream stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"The template '{Id}' is not embedded in {assembly.GetName().Name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>What a device made from the template has unless the user states otherwise.</summary>
    public DeviceTemplateDefaults ReadDefaults()
    {
        DeviceInfo info = CanOpenFile.Eds.ReadString(ReadContent()).DeviceInfo;
        return new DeviceTemplateDefaults(DcfFromEds.SupportedBitRates(info.SupportedBaudRates), info.NrOfRxPdo, info.NrOfTxPdo);
    }
}

/// <summary>What a template states about the device beside its objects.</summary>
/// <param name="BitRates">The supported bit rates in kbit/s, ascending.</param>
/// <param name="RxPdos">The number of RPDOs; a device made from the template has at least these.</param>
/// <param name="TxPdos">The number of TPDOs; a device made from the template has at least these.</param>
public sealed record DeviceTemplateDefaults(IReadOnlyList<ushort> BitRates, int RxPdos, int TxPdos);

/// <summary>The templates the application ships.</summary>
public static class DeviceTemplates
{
    /// <summary>A device with the CiA 301 mandatory objects and nothing else.</summary>
    public static DeviceTemplate Generic { get; } = new("cia301", null);

    /// <summary>All templates, the generic one first, then by profile number.</summary>
    public static IReadOnlyList<DeviceTemplate> All { get; } =
    [
        Generic,
        new("cia401", 401),
        new("cia402", 402),
        new("cia404", 404),
        new("cia406", 406),
        new("cia408", 408),
    ];
}

/// <summary>What the user states about a new device.</summary>
/// <param name="VendorName">
/// The manufacturer's name (<c>VendorName</c>). CiA 306 requires it: a device created without one
/// does not pass validation.
/// </param>
/// <param name="ProductName">
/// The product's name (<c>ProductName</c>); <see cref="DefaultProductName"/> when empty.
/// </param>
/// <param name="OrderCode">
/// The product's order code (<c>OrderCode</c>). Optional: left empty, the file has an empty entry,
/// which validation warns about.
/// </param>
public sealed record NewDeviceOptions(string VendorName, string ProductName, string OrderCode = "")
{
    /// <summary>The vendor-ID that CAN in Automation assigned: <c>VendorNumber</c> and object 1018h sub 1; 0 when not stated.</summary>
    public uint VendorNumber { get; init; }

    /// <summary>The product code: <c>ProductNumber</c> and object 1018h sub 2; 0 when not stated.</summary>
    public uint ProductNumber { get; init; }

    /// <summary>The revision number of the product: <c>RevisionNumber</c> and object 1018h sub 3; 0 when not stated.</summary>
    public uint RevisionNumber { get; init; }

    /// <summary>
    /// The supported bit rates in kbit/s, out of <see cref="DcfFromEds.BitRates"/>;
    /// <see langword="null"/> takes those of the template.
    /// </summary>
    public IReadOnlyCollection<ushort>? BitRates { get; init; }

    /// <summary>The number of RPDOs; fewer than the template has, or <see langword="null"/>, takes those of the template.</summary>
    public int? RxPdos { get; init; }

    /// <summary>The number of TPDOs; fewer than the template has, or <see langword="null"/>, takes those of the template.</summary>
    public int? TxPdos { get; init; }

    /// <summary>What the file names a product that was given no name. File content, not translated.</summary>
    public const string DefaultProductName = "New device";
}

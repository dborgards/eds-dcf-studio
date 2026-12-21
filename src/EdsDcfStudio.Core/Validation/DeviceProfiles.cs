using System.Numerics;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Validation;

/// <summary>Which device profile a document declares, and which profiles EdsDcfNet can check.</summary>
public static class DeviceProfiles
{
    /// <summary>
    /// The profile numbers EdsDcfNet 1.19.0 has rule sets for (CiA 401, 402, 404, 406 and 408).
    /// The library does not publish this list, so it is kept here; for any other number it
    /// reports "no implemented rule set" (PRF004). A test compares the list with what the
    /// library does, so a new version of it that adds a profile is noticed.
    /// </summary>
    public static IReadOnlyList<ushort> Checked { get; } = [401, 402, 404, 406, 408];

    /// <summary>Whether EdsDcfNet has a rule set for the profile with the given number.</summary>
    public static bool IsChecked(ushort profile) => Checked.Contains(profile);

    /// <summary>
    /// The device profile the document declares: the lower 16 bits of the device type, object
    /// 1000h, as a number (<c>0x00010191</c> is CiA 401). EdsDcfNet's model does not expose it.
    /// </summary>
    /// <returns><see langword="null"/> when the document has no object 1000h, its value is missing
    /// or not a number, or the profile is 0 ("no standardised profile").</returns>
    public static ushort? GetDeviceProfile(DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (!document.ObjectDictionary.Objects.TryGetValue(0x1000, out CanOpenObject? deviceType)
            || !ValueNotation.TryParseInteger(deviceType.DefaultValue, out BigInteger value)
            || value.Sign < 0 || value > uint.MaxValue)
        {
            return null;
        }

        return FromDeviceType(value);
    }

    private static ushort? FromDeviceType(BigInteger value)
    {
        ushort profile = (ushort)(value & 0xFFFF);
        return profile == 0 ? null : profile;
    }
}

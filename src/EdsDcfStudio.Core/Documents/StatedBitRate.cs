using EdsDcfNet.Models;

namespace EdsDcfStudio.Core.Documents;

/// <summary>
/// The bit rate a configuration states, as <see cref="StatedNodeId"/> for the node-ID: the reader takes
/// 250 kbit/s for a DCF whose <c>Baudrate</c> is missing or no number, and marks it as assumed.
/// </summary>
public static class StatedBitRate
{
    /// <summary>The bit rate in kbit/s; <see langword="null"/> when the configuration states none.</summary>
    /// <param name="commissioning">The commissioning of a configuration.</param>
    public static ushort? Of(DeviceCommissioning commissioning)
    {
        ArgumentNullException.ThrowIfNull(commissioning);
        return commissioning.IsBaudrateAssumed ? null : commissioning.Baudrate;
    }

    /// <summary>Takes over the bit rate of another configuration, also that it states none.</summary>
    /// <param name="to">The commissioning that is changed.</param>
    /// <param name="from">The commissioning whose bit rate it gets.</param>
    public static void Copy(DeviceCommissioning to, DeviceCommissioning from)
    {
        ArgumentNullException.ThrowIfNull(from);
        Set(to, from.Baudrate, from.IsBaudrateAssumed);
    }

    /// <summary>Sets the bit rate, or puts back one that was only assumed.</summary>
    /// <param name="commissioning">The commissioning of a configuration.</param>
    /// <param name="rate">The bit rate in kbit/s.</param>
    /// <param name="isAssumed">Whether the configuration states none afterwards.</param>
    public static void Set(DeviceCommissioning commissioning, ushort rate, bool isAssumed = false)
    {
        ArgumentNullException.ThrowIfNull(commissioning);

        // The library takes every bit rate that is set for a stated one.
        commissioning.Baudrate = rate;
        commissioning.IsBaudrateAssumed = isAssumed;
    }
}

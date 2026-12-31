using System.Runtime.CompilerServices;
using EdsDcfNet.Models;

namespace EdsDcfStudio.Core.Documents;

/// <summary>
/// The node-ID a configuration states. The reader takes 1 for a DCF whose <c>NodeID</c> is missing or no
/// number, and only marks it as assumed. Whoever needs the node-ID asks here, so that the 1 passes for the
/// address of a node nowhere.
/// </summary>
public static class StatedNodeId
{
    /// <summary>The node-ID, 1 to 127; <see langword="null"/> when the configuration states none.</summary>
    /// <param name="configuration">The configuration; <see langword="null"/> for a device type, which has none.</param>
    public static byte? Of(DeviceConfigurationFile? configuration)
        => configuration?.DeviceCommissioning is { NodeId: >= 1 and <= CommissioningInput.MaxNodeId } node && !IsAssumed(node) ? node.NodeId : null;

    /// <summary>Whether the node-ID is only the one the reader took, because the file states none.</summary>
    /// <param name="commissioning">The commissioning of a configuration.</param>
    public static bool IsAssumed(DeviceCommissioning commissioning)
    {
        ArgumentNullException.ThrowIfNull(commissioning);
        return GetAssumed(commissioning);
    }

    /// <summary>Sets the node-ID, or puts back one that was only assumed.</summary>
    /// <param name="commissioning">The commissioning of a configuration.</param>
    /// <param name="nodeId">The node-ID.</param>
    /// <param name="isAssumed">What <see cref="IsAssumed"/> says afterwards.</param>
    public static void Set(DeviceCommissioning commissioning, byte nodeId, bool isAssumed = false)
    {
        ArgumentNullException.ThrowIfNull(commissioning);

        // The library takes every node-ID that is set for a stated one.
        commissioning.NodeId = nodeId;
        SetAssumed(commissioning, isAssumed);
    }

    // EdsDcfNet keeps the mark to itself. Its ConfiguredNetworkNode reads it, but nothing puts it back, which undo needs.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_IsNodeIdAssumed")]
    private static extern bool GetAssumed(DeviceCommissioning commissioning);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_IsNodeIdAssumed")]
    private static extern void SetAssumed(DeviceCommissioning commissioning, bool value);
}

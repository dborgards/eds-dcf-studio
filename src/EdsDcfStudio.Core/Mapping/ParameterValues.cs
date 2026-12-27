using System.Numerics;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>Reads the values of communication and mapping parameters, of PDOs and SRDOs alike.</summary>
/// <param name="IsConfiguration">Whether configured values count before defaults.</param>
/// <param name="NodeId">The node-ID that resolves <c>$NODEID</c>; <see langword="null"/> when none is known.</param>
internal readonly record struct ParameterValues(bool IsConfiguration, byte? NodeId)
{
    /// <summary>For the parameters of <paramref name="document"/>.</summary>
    public static ParameterValues Of(DeviceDocument document)
        => new(document.Configuration is not null, document.Commissioning is { NodeId: > 0 and var id } ? id : null);

    /// <summary>What the device starts with: the configured value where there is one, else the default.</summary>
    public string? Raw(CanOpenObject? holder, byte subIndex)
    {
        if (holder?.SubObjects.GetValueOrDefault(subIndex) is not { } sub)
        {
            return null;
        }

        return Raw(sub.ParameterValue, sub.DefaultValue);
    }

    /// <summary>The same for an object without sub-objects.</summary>
    public string? Raw(CanOpenObject holder) => Raw(holder.ParameterValue, holder.DefaultValue);

    private string? Raw(string? configured, string? initial)
    {
        string? raw = IsConfiguration && !string.IsNullOrWhiteSpace(configured) ? configured : initial;
        return string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
    }

    public PdoParameter? Parameter(CanOpenObject? holder, byte subIndex)
        => Raw(holder, subIndex) is { } raw ? new PdoParameter(subIndex, raw, Resolve(raw, NodeId)) : null;

    // A configured node must use its own result, even if the expression overflows.
    // Without a node, only infer flags shared by all legal assignments. Never infer an identifier.
    public static uint? CobIdFlags(string? raw, byte? nodeId, uint? resolved)
    {
        const uint mask = 0xE0000000;
        if (resolved is not null || nodeId is not null || raw is null)
        {
            return resolved & mask;
        }

        if (Resolve(raw, 1) is not { } first)
        {
            return null;
        }

        uint flags = first & mask;
        for (byte id = 2; id <= CommissioningInput.MaxNodeId; id++)
        {
            if ((Resolve(raw, id) & mask) != flags)
            {
                return null;
            }
        }

        return flags;
    }

    public static uint? Resolve(string raw, byte? nodeId)
    {
        BigInteger? number = ValueNotation.TryParseInteger(raw, out BigInteger literal)
            ? literal
            : nodeId is { } id ? ValueNotation.ResolveNodeIdNumber(raw, CanOpenDataType.Unsigned32, id) : null;
        return number is { Sign: >= 0 } value && value <= uint.MaxValue ? (uint)value : null;
    }
}

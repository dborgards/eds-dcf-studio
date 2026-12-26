using System.Numerics;

namespace EdsDcfStudio.Core.Objects;

/// <summary>A COB-ID parameter as CiA 301 lays it out: the identifier in the lower bits, flags above it.</summary>
internal readonly record struct CobId(uint Identifier, bool IsExtended, bool IsTooLong, bool IsReserved, bool IsSent)
{
    private const uint Bit31 = 1u << 31;
    private const uint Bit30 = 1u << 30;
    private const uint Bit29 = 1u << 29;
    private const uint ExtendedIdentifier = 0x1FFFFFFF;
    public const uint BaseIdentifier = 0x7FF;

    // SYNC, TIME, EMCY, the SDO servers and clients and the PDOs.
    public static bool IsAt(ushort index, byte? subIndex) => index switch
    {
        0x1005 or 0x1012 or 0x1014 => subIndex is null or 0,
        >= 0x1200 and <= 0x12FF => subIndex is 1 or 2,
        (>= 0x1400 and <= 0x15FF) or (>= 0x1800 and <= 0x19FF) => subIndex is 1,
        _ => false,
    };

    // Null without a value, and for a communication object that is switched off.
    public static CobId? Read(ushort index, byte subIndex, BigInteger? value, byte nodeId)
    {
        if (value is not { } number || number < 0 || number > uint.MaxValue)
        {
            return null;
        }

        var raw = (uint)number;
        bool isUsed = index switch
        {
            // SYNC has no such flag. TIME says separately whether it is received and sent.
            0x1005 => true,
            0x1012 => (raw & (Bit31 | Bit30)) != 0,
            _ => (raw & Bit31) == 0,
        };
        if (!isUsed)
        {
            return null;
        }

        bool isSent = index switch
        {
            0x1005 or 0x1012 => (raw & Bit30) != 0,
            0x1014 => true,
            <= 0x127F => subIndex == 2,
            <= 0x12FF => subIndex == 1,
            _ => index >= 0x1800,
        };
        bool isExtended = (raw & Bit29) != 0;
        uint identifier = raw & ExtendedIdentifier;
        return new CobId(
            identifier,
            isExtended,
            !isExtended && identifier > BaseIdentifier,
            !isExtended && IsRestricted(index, subIndex, identifier, nodeId),
            isSent);
    }

    // CiA 301, restricted CAN-IDs. Those of the default SDO are allowed in their own direction:
    // 0x600 + node-ID to the server, 0x580 + node-ID from it.
    private static bool IsRestricted(ushort index, byte subIndex, uint identifier, byte nodeId) => identifier switch
    {
        <= 0x07F or (>= 0x101 and <= 0x180) => true,
        >= 0x581 and <= 0x5FF => subIndex != 2 || !IsDefaultSdo(index, identifier - 0x580, nodeId),
        >= 0x601 and <= 0x67F => subIndex != 1 || !IsDefaultSdo(index, identifier - 0x600, nodeId),
        (>= 0x6E0 and <= 0x6FF) or (>= 0x701 and <= 0x7FF) => true,
        _ => false,
    };

    // The first server uses the identifiers of its own node, a client those of the node it talks to.
    private static bool IsDefaultSdo(ushort index, uint serverNodeId, byte nodeId)
        => index is 0x1200 ? serverNodeId == nodeId : index is >= 0x1280 and <= 0x12FF;
}

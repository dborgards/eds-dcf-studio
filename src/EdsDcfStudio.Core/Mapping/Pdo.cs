using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>Which way a PDO goes, seen from the device.</summary>
public enum PdoDirection
{
    /// <summary>An RPDO: the device receives it.</summary>
    Receive,

    /// <summary>A TPDO: the device sends it.</summary>
    Transmit,
}

/// <summary>What sub-index 0 of the mapping parameter says about the mapping (CiA 301).</summary>
public enum PdoMappingState
{
    /// <summary>The file has no mapping parameter for the PDO, or no number of entries in it.</summary>
    Unknown,

    /// <summary>0: the mapping is switched off.</summary>
    Off,

    /// <summary>1 to 64: that many entries are mapped one after the other.</summary>
    Mapped,

    /// <summary>254 or 255: a multiplexed PDO, whose frame names the object it carries.</summary>
    Multiplexed,

    /// <summary>A number CiA 301 does not define.</summary>
    Invalid,
}

/// <summary>One value of a PDO communication parameter.</summary>
/// <param name="SubIndex">The sub-index it is stored in.</param>
/// <param name="Raw">The value as the file writes it: the configured one of a DCF, otherwise the default.</param>
/// <param name="Number">The value as a number; <see langword="null"/> when it is none, or depends on a node-ID that is not known.</param>
public sealed record PdoParameter(byte SubIndex, string Raw, uint? Number);

/// <summary>The COB-ID of a PDO: the identifier of its CAN frame and the flags beside it.</summary>
/// <param name="Raw">The value as the file writes it, often <c>$NODEID+0x180</c>.</param>
/// <param name="Identifier">The CAN identifier; <see langword="null"/> when it depends on a node-ID that is not known.</param>
/// <param name="IsExtended">Whether the identifier has 29 bits (bit 29).</param>
/// <param name="IsSwitchedOff">Whether bit 31 says that the PDO does not exist, that is, is not used.</param>
public sealed record PdoCobId(string Raw, uint? Identifier, bool IsExtended, bool IsSwitchedOff);

/// <summary>One entry of a PDO mapping parameter.</summary>
/// <param name="SubIndex">The sub-index of the entry, from 1.</param>
/// <param name="Raw">The value as the file writes it; empty when it has none.</param>
/// <param name="Target">What the entry points at; <see langword="null"/> for an unused or unreadable entry.</param>
/// <param name="StartBit">
/// The first bit it takes in the frame; <see langword="null"/> for an entry that is not part of the
/// mapping, because sub-index 0 does not count it.
/// </param>
public sealed record PdoEntry(byte SubIndex, string Raw, PdoMappingEntry? Target, int? StartBit)
{
    /// <summary>Whether sub-index 0 counts the entry.</summary>
    public bool IsActive => StartBit is not null;

    /// <summary>How many bits it takes; 0 for an unused entry.</summary>
    public int BitLength => Target?.BitLength ?? 0;
}

/// <summary>One RPDO or TPDO of a device description: its communication and its mapping parameter.</summary>
public sealed record Pdo
{
    /// <summary>How many bits a CAN frame carries.</summary>
    public const int FrameBits = 64;

    /// <summary>Whether the device receives or sends it.</summary>
    public required PdoDirection Direction { get; init; }

    /// <summary>The number of the PDO, from 1 to 512.</summary>
    public required int Number { get; init; }

    /// <summary>The index of its communication parameter, whether or not the file has it.</summary>
    public required ushort CommunicationIndex { get; init; }

    /// <summary>The index of its mapping parameter, whether or not the file has it.</summary>
    public required ushort MappingIndex { get; init; }

    /// <summary>Whether the file has the communication parameter.</summary>
    public required bool HasCommunication { get; init; }

    /// <summary>Whether the file has the mapping parameter.</summary>
    public required bool HasMapping { get; init; }

    /// <summary>Sub-index 1; <see langword="null"/> without a value.</summary>
    public PdoCobId? CobId { get; init; }

    /// <summary>Sub-index 2; <see langword="null"/> without a value.</summary>
    public PdoParameter? TransmissionType { get; init; }

    /// <summary>Sub-index 3, in units of 100 µs; <see langword="null"/> without a value.</summary>
    public PdoParameter? InhibitTime { get; init; }

    /// <summary>Sub-index 5, in milliseconds; <see langword="null"/> without a value.</summary>
    public PdoParameter? EventTimer { get; init; }

    /// <summary>What sub-index 0 of the mapping parameter says.</summary>
    public required PdoMappingState State { get; init; }

    /// <summary>How many entries sub-index 0 counts; 0 unless <see cref="State"/> is <see cref="PdoMappingState.Mapped"/>.</summary>
    public required int MappedCount { get; init; }

    /// <summary>The entries of the mapping parameter by sub-index, the ones that are not counted included.</summary>
    public required IReadOnlyList<PdoEntry> Entries { get; init; }

    /// <summary>How many bits the entries take together; more than <see cref="FrameBits"/> does not fit.</summary>
    public int UsedBits => Entries.Where(e => e.IsActive).Sum(e => e.BitLength);

    /// <summary>How many bits of the frame are left.</summary>
    public int FreeBits => Math.Max(0, FrameBits - UsedBits);
}

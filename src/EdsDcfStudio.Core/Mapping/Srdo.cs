using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>What the information direction of an SRDO says (sub-index 1 of its communication parameter), seen from the device.</summary>
public enum SrdoDirection
{
    /// <summary>The file states no direction, or a number that is none.</summary>
    Unknown,

    /// <summary>0: the SRDO is not used.</summary>
    Off,

    /// <summary>1: the device sends it.</summary>
    Transmit,

    /// <summary>2: the device receives it.</summary>
    Receive,
}

/// <summary>Why the signature of an SRDO is, or is not, the one of its parameters.</summary>
public enum SrdoSignatureState
{
    /// <summary>The file has no entry for it in 0x13FF, or one without a value.</summary>
    Missing,

    /// <summary>The stored value is no number, whatever the node-ID.</summary>
    Unreadable,

    /// <summary>A value it is calculated from is missing or is no number.</summary>
    NotCalculable,

    /// <summary>The stored value and the parameters are formulas, and no node-ID gives both of them a number.</summary>
    NotComparable,

    /// <summary>The values depend on the node-ID, which the file does not have, and no signature is stored.</summary>
    DependsOnNodeId,

    /// <summary>The values depend on the node-ID, which the file does not have. The stored signature is that of <see cref="Srdo.SignatureNodeId"/>.</summary>
    MatchesNodeId,

    /// <summary>The stored signature is the calculated one.</summary>
    Matches,

    /// <summary>
    /// The stored signature is another one, whatever the node-ID when that is not known. A device
    /// refuses such a configuration.
    /// </summary>
    Differs,
}

/// <summary>A plain entry of an SRDO mapping and the inverted one that belongs to it.</summary>
/// <param name="Number">The number of the pair, from 1.</param>
/// <param name="Plain">The entry with the odd sub-index, sent in the first frame; <see langword="null"/> when the file lacks it.</param>
/// <param name="Inverted">The entry behind it, sent in the second frame; <see langword="null"/> when the mapping ends before it or the file lacks it.</param>
public sealed record SrdoPair(int Number, PdoEntry? Plain, PdoEntry? Inverted)
{
    /// <summary>The entries that are there, the plain one first.</summary>
    public IEnumerable<PdoEntry> Entries => new[] { Plain, Inverted }.OfType<PdoEntry>();

    /// <summary>Whether both entries take the same number of bits; one alone contradicts nothing.</summary>
    public bool HasSameLength => Entries.Select(e => e.BitLength).Distinct().Count() < 2;
}

/// <summary>
/// One safety-relevant data object (EN 50325-5): the same data in two CAN frames, the second one
/// with every bit inverted.
/// </summary>
public sealed record Srdo
{
    /// <summary>The number of the SRDO, from 1 to 64.</summary>
    public required int Number { get; init; }

    /// <summary>The index of its communication parameter, whether or not the file has it.</summary>
    public required ushort CommunicationIndex { get; init; }

    /// <summary>The index of its mapping parameter, whether or not the file has it.</summary>
    public required ushort MappingIndex { get; init; }

    /// <summary>Whether the file has the communication parameter.</summary>
    public required bool HasCommunication { get; init; }

    /// <summary>Whether the file has the mapping parameter.</summary>
    public required bool HasMapping { get; init; }

    /// <summary>Sub-index 1 of the communication parameter.</summary>
    public required SrdoDirection Direction { get; init; }

    /// <summary>Sub-index 2, in milliseconds: how often it is sent, or how long the receiver waits for the next one.</summary>
    public PdoParameter? CycleTime { get; init; }

    /// <summary>Sub-index 3, in milliseconds: how far the two frames may be apart.</summary>
    public PdoParameter? ValidationTime { get; init; }

    /// <summary>Sub-index 5: the COB-ID of the frame with the plain data.</summary>
    public PdoParameter? PlainCobId { get; init; }

    /// <summary>Sub-index 6: the COB-ID of the frame with the inverted data.</summary>
    public PdoParameter? InvertedCobId { get; init; }

    /// <summary>What sub-index 0 of the mapping parameter says: <see langword="null"/> without a number.</summary>
    public uint? MappedCount { get; init; }

    /// <summary>
    /// The entries of the mapping parameter by sub-index, the ones that are not counted included. The
    /// start bit is the one in the frame the entry belongs to.
    /// </summary>
    public required IReadOnlyList<PdoEntry> Entries { get; init; }

    /// <summary>The entries that sub-index 0 counts, by twos.</summary>
    public required IReadOnlyList<SrdoPair> Pairs { get; init; }

    /// <summary>What 0x13FF has for this SRDO; <see langword="null"/> without a value.</summary>
    public PdoParameter? StoredSignature { get; init; }

    /// <summary>The signature of the parameters as they are; <see langword="null"/> when it cannot be calculated.</summary>
    public ushort? CalculatedSignature { get; init; }

    /// <summary>
    /// The lowest node-ID the parameters can be evaluated with and the signature they then have, when it
    /// or the stored one depends on a node-ID that is not known; <see langword="null"/> in every other
    /// case. The data sheet of a device type has no node-ID.
    /// </summary>
    public (byte NodeId, ushort Signature)? SignatureExample { get; init; }

    /// <summary>Whether the stored signature is a formula that gives a number with a node-ID that is not known.</summary>
    public bool IsStoredSignatureFormula { get; init; }

    /// <summary>Whether a node-ID that is not known gives both the stored signature and the parameters a number.</summary>
    public bool HasComparableNodeId { get; init; }

    /// <summary>The lowest node-ID the stored signature is right for, when the parameters depend on one that is not known.</summary>
    public byte? SignatureNodeId { get; init; }

    /// <summary>The values that are needed to calculate the signature and are missing or no numbers.</summary>
    public required IReadOnlyList<(ushort Index, byte SubIndex)> MissingValues { get; init; }

    /// <summary>How many bits the entries of the plain frame take together.</summary>
    public int UsedBits => Pairs.Sum(p => p.Plain?.BitLength ?? 0);

    /// <summary>How many bits of a frame are left.</summary>
    public int FreeBits => Math.Max(0, Pdo.FrameBits - UsedBits);

    /// <summary>How the stored signature compares with the calculated one.</summary>
    public SrdoSignatureState SignatureState => (StoredSignature, CalculatedSignature) switch
    {
        (null, _) => SrdoSignatureState.Missing,
        ({ Number: { } stored }, { } calculated) => stored == calculated ? SrdoSignatureState.Matches : SrdoSignatureState.Differs,
        _ when SignatureNodeId is not null => SrdoSignatureState.MatchesNodeId,
        ({ Number: null }, _) when !IsStoredSignatureFormula => SrdoSignatureState.Unreadable,
        _ when SignatureExample is null => SrdoSignatureState.NotCalculable,
        ({ Number: 0 }, _) => SrdoSignatureState.DependsOnNodeId,
        _ when !HasComparableNodeId => SrdoSignatureState.NotComparable,
        _ => SrdoSignatureState.Differs,
    };
}

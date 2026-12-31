using System.Numerics;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>One object that two versions of a PDO carry, or only one of them.</summary>
/// <param name="Left">Its place in the first version; <see langword="null"/> when that does not carry it.</param>
/// <param name="Right">Its place in the second version; <see langword="null"/> when that does not carry it.</param>
public sealed record PdoSignalPair(PdoSignal? Left, PdoSignal? Right)
{
    /// <summary>
    /// Whether the two versions read something else out of <paramref name="data"/>. An object only one
    /// of them knows is always something else. Where both state how the value is scaled and its unit,
    /// that counts as well.
    /// </summary>
    /// <param name="data">The bytes of a frame.</param>
    public bool Differs(IReadOnlyList<byte> data)
        => Left is null || Right is null || (Left.Read(data), Right.Read(data)) switch
        {
            (null, null) => false,
            ({ } left, { } right) => !MeanTheSame(left, right),
            _ => true,
        };

    private bool MeanTheSame(PdoValue left, PdoValue right)
    {
        if (Left!.Scaling is not { IsReadable: true } scaling || Right!.Scaling is not { IsReadable: true } other
            || scaling.IsSilentBeside(other) || other.IsSilentBeside(scaling))
        {
            return left.MeansTheSameAs(right);
        }

        if (scaling.HasOtherUnitThan(other))
        {
            return false;
        }

        return (scaling.Offset, scaling.Multiplier) != (other.Offset, other.Multiplier) && scaling.Apply(left) is { } scaled && other.Apply(right) is { } otherScaled
            ? scaled == otherScaled
            : left.MeansTheSameAs(right);
    }

    // Zeros in an object that only one version knows show nobody that it is there.
    internal bool ShowsDifference(IReadOnlyList<byte> data)
        => Differs(data) && ((Left is not null && Right is not null) || (Left ?? Right)!.Read(data) is { Pattern: not 0 });
}

/// <summary>
/// Sets two versions of a PDO side by side, by the objects they carry, and looks for a frame they
/// read differently.
/// </summary>
/// <param name="Left">The first version.</param>
/// <param name="Right">The second version.</param>
public sealed record PdoLayoutComparison(PdoLayout Left, PdoLayout Right)
{
    /// <summary>The objects of the first version in their order, then those only the second one has. Gaps are left out.</summary>
    public IReadOnlyList<PdoSignalPair> Pairs { get; } = Pair(Left, Right);

    /// <summary>
    /// Whether the two are sent with different CAN identifiers. A formula counts as the same as a
    /// number that a node-ID gives for it; the flags of the COB-ID do not count.
    /// </summary>
    public bool HasOtherIdentifier => (Left.Pdo.CobId, Right.Pdo.CobId) switch
    {
        ({ } left, { } right) when left.IsExtended != right.IsExtended => true,
        ({ Identifier: { } left }, { Identifier: { } right }) => left != right,
        ({ Identifier: { } left }, { } right) => PdoReader.NodeIdFor(right, left) is null,
        ({ } left, { Identifier: { } right }) => PdoReader.NodeIdFor(left, right) is null,

        // The numbers themselves: one that fits no frame is no identifier, but still another one.
        // Two formulas can give the same one for one node and not for another.
        ({ } left, { } right) => Enumerable.Range(1, CommissioningInput.MaxNodeId).Any(id => NumberOf(left, (byte)id) != NumberOf(right, (byte)id)),
        var (left, right) => (left is null) != (right is null),
    };

    private static uint? NumberOf(PdoCobId cobId, byte nodeId) => ParameterValues.Resolve(cobId.Raw, nodeId) & PdoReader.ExtendedIdentifier;

    /// <summary>
    /// A frame that the two versions read differently, or <see langword="null"/> when they read every
    /// frame alike. Taken is one that shows as many differences as possible, with as few bits set as
    /// possible.
    /// </summary>
    /// <remarks>
    /// It misses none. A whole number is a sum of its bits, each with a weight of its own, so two ways
    /// to read one that differ at all differ for a frame with a single bit set. A REAL with a single
    /// bit set is no whole number of the same bits either. Every such frame is tried. An offset can
    /// show for zeros alone, and another scaling of a REAL needs a number of ordinary size.
    /// </remarks>
    public IReadOnlyList<byte>? FindCounterexample()
    {
        int length = Math.Max(Left.Length, Right.Length);
        return Candidates(length).Append(Ones(length))
            .Select(frame => (Frame: frame, Shown: Pairs.Count(p => p.ShowsDifference(frame))))
            .Where(c => c.Shown > 0)
            .OrderByDescending(c => c.Shown)
            .ThenBy(c => c.Frame.Sum(b => BitOperations.PopCount(b)))
            .Select(c => c.Frame)
            .FirstOrDefault();
    }

    // Every REAL with the value 1.
    private byte[] Ones(int length)
    {
        IReadOnlyList<byte> frame = new byte[length];
        foreach (PdoSignal signal in Left.Signals.Where(s => s.Kind == PdoValueKind.Real))
        {
            signal.TryParse("1", out PdoValue one);
            frame = signal.Write(frame, one);
        }

        return [.. frame];
    }

    private static IEnumerable<byte[]> Candidates(int length)
    {
        yield return new byte[length];
        for (int bit = 0; bit < length * 8; bit++)
        {
            var frame = new byte[length];
            frame[bit / 8] = (byte)(1 << (bit % 8));
            yield return frame;
        }

        // Every object other than zero, its sign set or not, no two bytes alike.
        yield return Fill(i => i + 1);
        yield return Fill(i => 0x80 + i);
        yield return Fill(_ => 0x80);
        yield return Fill(_ => 0xFF);

        byte[] Fill(Func<int, int> value) => [.. Enumerable.Range(0, length).Select(i => (byte)value(i))];
    }

    private static List<PdoSignalPair> Pair(PdoLayout left, PdoLayout right)
    {
        List<PdoSignal> rest = [.. right.Signals.Where(s => !s.IsGap)];
        List<PdoSignalPair> pairs = [];
        foreach (PdoSignal signal in left.Signals.Where(s => !s.IsGap))
        {
            PdoSignal? same = rest.Find(s => (s.Index, s.SubIndex, s.Occurrence) == (signal.Index, signal.SubIndex, signal.Occurrence));
            pairs.Add(new PdoSignalPair(signal, same));
            if (same is not null)
            {
                rest.Remove(same);
            }
        }

        pairs.AddRange(rest.Select(s => new PdoSignalPair(null, s)));
        return pairs;
    }
}

namespace EdsDcfStudio.Core.Mapping;

/// <summary>What a DBC file has otherwise than the device description.</summary>
public enum DbcDifferenceKind
{
    /// <summary>No message has the identifier of the PDO.</summary>
    MessageMissing,

    /// <summary>The frame has another number of bytes.</summary>
    Length,

    /// <summary>No signal is at the bits of the object.</summary>
    SignalMissing,

    /// <summary>A signal is where the PDO maps no object.</summary>
    SignalExtra,

    /// <summary>The signal takes other bits than the object, and some of the same.</summary>
    Place,

    /// <summary>The bits are the same, in another order.</summary>
    ByteOrder,

    /// <summary>One reads a sign or a REAL, the other does not.</summary>
    Type,

    /// <summary>Another factor or offset.</summary>
    Scaling,

    /// <summary>Another unit.</summary>
    Unit,

    /// <summary>The signal is only in some of the frames, the object in all of them.</summary>
    Multiplexed,

    /// <summary>Several signals share the bits of the object, such as the single bits of a status word.</summary>
    Divided,

    /// <summary>The same, and some of the bits have no signal, such as the reserved ones.</summary>
    DividedPartly,

    /// <summary>The device description says nothing about the scaling, the DBC file does.</summary>
    ScalingAdded,

    /// <summary>Only the device description names a unit.</summary>
    UnitMissing,

    /// <summary>Another value range.</summary>
    Range,

    /// <summary>Another time between two frames.</summary>
    Cycle,

    /// <summary>A message has the identifier of a PDO that is switched off or has no complete mapping.</summary>
    NotCompared,
}

/// <summary>A difference between a device description and a DBC file.</summary>
/// <param name="Kind">What is different.</param>
/// <param name="Pdo">The PDO.</param>
/// <param name="Own">The object; <see langword="null"/> when it is about the whole message or about a signal without one.</param>
/// <param name="Message">The message of the DBC file; <see langword="null"/> when that has none.</param>
/// <param name="Signals">Its signals this is about.</param>
public sealed record DbcDifference(DbcDifferenceKind Kind, Pdo Pdo, DbcSignal? Own, DbcMessage? Message, IReadOnlyList<DbcSignal> Signals)
{
    /// <summary>
    /// Whether the two read every frame alike all the same. The DBC file says more or less then, or says it in
    /// another way.
    /// </summary>
    public bool IsNote => Kind >= DbcDifferenceKind.Divided;
}

/// <summary>
/// Compares the PDOs of a device with a DBC file that is there already. Messages belong together by their
/// identifier and signals by their bits: the names in a DBC file are free
/// (docs/decisions/0064-compare-with-a-dbc-file.md).
/// </summary>
public sealed class DbcComparison
{
    private readonly List<DbcDifference> _differences = [];

    /// <summary>Compares the two.</summary>
    /// <param name="device">The PDOs of the device, as they would be exported.</param>
    /// <param name="database">The DBC file.</param>
    public DbcComparison(DbcFile device, DbcDatabase database)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(database);
        Dictionary<uint, DbcMessage> others = database.Messages.ToDictionary(m => m.Identifier);
        foreach (DbcMessage own in device.Messages)
        {
            if (others.Remove(own.Identifier, out DbcMessage? other))
            {
                ComparedCount++;
                Compare(own, other);
            }
            else
            {
                _differences.Add(new(DbcDifferenceKind.MessageMissing, own.Pdo!, null, null, []));
            }
        }

        (Pdo, DbcMessage?)[] omitted = [.. device.Omitted.Select(o => (o.Pdo, Take(o.Pdo))).Where(o => o.Item2 is not null)];
        foreach ((Pdo pdo, DbcMessage? unused) in omitted)
        {
            _differences.Add(new(DbcDifferenceKind.NotCompared, pdo, null, unused, []));
        }

        OtherMessageCount = others.Count;

        DbcMessage? Take(Pdo pdo) => DbcFile.Identifier(pdo.CobId) is { } identifier && others.Remove(identifier, out DbcMessage? found) ? found : null;
    }

    /// <summary>What is different, PDO by PDO.</summary>
    public IReadOnlyList<DbcDifference> Differences => _differences;

    /// <summary>How many PDOs were compared.</summary>
    public int ComparedCount { get; }

    /// <summary>How many messages of the DBC file belong to no PDO of the device: those of other devices and other services.</summary>
    public int OtherMessageCount { get; }

    private void Compare(DbcMessage own, DbcMessage other)
    {
        Pdo pdo = own.Pdo!;
        if (own.Length != other.Length)
        {
            Add(DbcDifferenceKind.Length, null);
        }

        foreach (DbcSignal signal in own.Signals)
        {
            DbcSignal[] there = [.. other.Signals.Where(s => s.Bits.Intersect(signal.Bits).Any())];
            DbcSignal[] same = [.. there.Where(s => s.BitLength == signal.BitLength && !s.Bits.Except(signal.Bits).Any())];
            DbcSignal[] beyond = [.. there.Where(s => s.Bits.Except(signal.Bits).Any())];
            if (there.Length == 0)
            {
                Add(DbcDifferenceKind.SignalMissing, signal);
            }
            else if (there.Any(s => s.IsMultiplexed))
            {
                Add(DbcDifferenceKind.Multiplexed, signal, there);
            }
            else if (same.Length > 0)
            {
                // A DBC file can read the same bits more than once. Single bits beside the whole object are no difference.
                foreach (DbcSignal alias in same)
                {
                    foreach (DbcDifferenceKind kind in Compare(signal, alias))
                    {
                        Add(kind, signal, alias);
                    }
                }

                if (beyond.Length > 0)
                {
                    Add(DbcDifferenceKind.Place, signal, beyond);
                }
            }
            else if (there.Length == 1 || beyond.Length > 0)
            {
                Add(DbcDifferenceKind.Place, signal, there);
            }
            else
            {
                Add(signal.Bits.Except(there.SelectMany(s => s.Bits)).Any() ? DbcDifferenceKind.DividedPartly : DbcDifferenceKind.Divided, signal, there);
            }
        }

        HashSet<int> mapped = [.. own.Signals.SelectMany(s => s.Bits)];
        DbcSignal[] extras = [.. other.Signals.Where(s => !mapped.Overlaps(s.Bits))];
        foreach (DbcSignal extra in extras)
        {
            Add(DbcDifferenceKind.SignalExtra, null, extra);
        }

        if (own.Cycle is { } cycle && other.Cycle is { } otherCycle && cycle != otherCycle)
        {
            Add(DbcDifferenceKind.Cycle, null);
        }

        void Add(DbcDifferenceKind kind, DbcSignal? signal, params DbcSignal[] signals)
            => _differences.Add(new(kind, pdo, signal, other, signals));
    }

    // Two that take the same bits.
    private static IEnumerable<DbcDifferenceKind> Compare(DbcSignal own, DbcSignal other)
    {
        if (!own.Bits.SequenceEqual(other.Bits))
        {
            yield return DbcDifferenceKind.ByteOrder;
        }

        // A single bit is written with either sign.
        if (own.Kind != PdoValueKind.Bits && own.Kind != other.Kind && own.BitLength > 1)
        {
            yield return DbcDifferenceKind.Type;
        }

        bool isScaledAlike = AreClose(own.Factor, other.Factor) && AreClose(own.Offset, other.Offset);
        if (!isScaledAlike)
        {
            yield return own.HasScaling ? DbcDifferenceKind.Scaling : DbcDifferenceKind.ScalingAdded;
            yield break;
        }

        if (own.Unit.Length > 0 && !DbcFile.IsSameUnit(own.Unit, other.Unit))
        {
            yield return other.Unit.Length > 0 ? DbcDifferenceKind.Unit : DbcDifferenceKind.UnitMissing;
        }

        if (own.HasRange && other.HasRange && !(AreClose(own.Low, other.Low) && AreClose(own.High, other.High)))
        {
            yield return DbcDifferenceKind.Range;
        }
    }

    // Tools write 0.1 as 0.10000000000000001.
    private static bool AreClose(decimal left, decimal right)
        => left == right || Math.Abs((double)left - (double)right) <= 1e-9 * Math.Max(Math.Abs((double)left), Math.Abs((double)right));
}

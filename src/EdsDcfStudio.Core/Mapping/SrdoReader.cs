using System.Numerics;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>
/// Reads the SRDOs of a device description out of its communication parameters (0x1301…0x1340),
/// mapping parameters (0x1381…0x13C0) and signatures (0x13FF), as EN 50325-5 defines them.
/// </summary>
public static class SrdoReader
{
    /// <summary>The most entries a mapping can have: 64 bits, each plain and inverted.</summary>
    internal const int MaxEntries = 2 * Pdo.FrameBits;

    /// <summary>The most SRDOs a device can have.</summary>
    internal const int MaxSrdos = 64;

    private const ushort FirstCommunication = 0x1301;
    private const ushort FirstMapping = 0x1381;

    /// <summary>How far the mapping parameter of an SRDO is behind its communication parameter.</summary>
    internal const ushort MappingOffset = FirstMapping - FirstCommunication;

    /// <summary>All SRDOs of <paramref name="document"/> that have one of the two parameters, by number.</summary>
    /// <param name="document">The document. Of a configuration the configured values count, and its node-ID resolves <c>$NODEID</c>.</param>
    public static IReadOnlyList<Srdo> Read(DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var values = ParameterValues.Of(document);
        return [.. Enumerable.Range(1, MaxSrdos).Select(number => Read(document, values, number)).OfType<Srdo>()];
    }

    /// <summary>Whether <paramref name="document"/> has a parameter of an SRDO.</summary>
    /// <param name="document">The document.</param>
    public static bool HasAny(DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.ObjectDictionary.Objects.Keys.Any(i => i is >= FirstCommunication and < FirstCommunication + MaxSrdos || PdoMappingEntry.IsSrdoMappingParameter(i));
    }

    private static Srdo? Read(DeviceDocument document, ParameterValues values, int number)
    {
        var communicationIndex = (ushort)(FirstCommunication + number - 1);
        var mappingIndex = (ushort)(FirstMapping + number - 1);
        Dictionary<ushort, CanOpenObject> objects = document.ObjectDictionary.Objects;
        CanOpenObject? communication = objects.GetValueOrDefault(communicationIndex);
        CanOpenObject? mapping = objects.GetValueOrDefault(mappingIndex);
        if (communication is null && mapping is null)
        {
            return null;
        }

        uint? count = values.Parameter(mapping, 0)?.Number;
        List<PdoEntry> entries = mapping is null ? [] : Entries(values, mapping, count ?? 0);
        (ushort? signature, IReadOnlyList<(ushort, byte)> missing) = SrdoSignature.Calculate(values, communication, communicationIndex, mapping, mappingIndex);
        return new Srdo
        {
            Number = number,
            CommunicationIndex = communicationIndex,
            MappingIndex = mappingIndex,
            HasCommunication = communication is not null,
            HasMapping = mapping is not null,
            Direction = DirectionOf(values.Parameter(communication, 1)?.Number),
            CycleTime = values.Parameter(communication, 2),
            ValidationTime = values.Parameter(communication, 3),
            PlainCobId = values.Parameter(communication, 5),
            InvertedCobId = values.Parameter(communication, 6),
            MappedCount = count,
            Entries = entries,
            Pairs = Pairs(entries),
            StoredSignature = values.Parameter(objects.GetValueOrDefault(SrdoSignature.Index), (byte)number),
            CalculatedSignature = signature,
            MissingValues = missing,
        };
    }

    // What sub-index 1 of the communication parameter says.
    internal static SrdoDirection DirectionOf(BigInteger? value) => value is { } number && number >= 0 && number <= 2
        ? (int)number switch
        {
            0 => SrdoDirection.Off,
            1 => SrdoDirection.Transmit,
            _ => SrdoDirection.Receive,
        }
        : SrdoDirection.Unknown;

    // Odd sub-indices are the plain data in one frame, even ones the inverted data in the other.
    private static List<PdoEntry> Entries(ParameterValues values, CanOpenObject mapping, uint count)
    {
        List<PdoEntry> entries = [];
        int[] bits = [0, 0];
        foreach (byte subIndex in mapping.SubObjects.Keys.Where(s => s is not (0 or 0xFF)).Order())
        {
            string raw = values.Raw(mapping, subIndex) ?? string.Empty;
            ref int bit = ref bits[subIndex % 2];
            PdoEntry entry = new(subIndex, raw, PdoMappingEntry.Parse(raw, values.NodeId), subIndex <= count ? bit : null);
            entries.Add(entry);
            bit += entry.IsActive ? entry.BitLength : 0;
        }

        return entries;
    }

    // By the number and not by the plain entry: the file can lack either half.
    private static List<SrdoPair> Pairs(List<PdoEntry> entries)
        => [.. entries
            .Where(e => e.IsActive)
            .GroupBy(e => (e.SubIndex + 1) / 2)
            .Select(p => new SrdoPair(p.Key, p.FirstOrDefault(e => e.SubIndex % 2 == 1), p.FirstOrDefault(e => e.SubIndex % 2 == 0)))];
}

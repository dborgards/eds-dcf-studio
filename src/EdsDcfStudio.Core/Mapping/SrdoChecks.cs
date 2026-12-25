using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>What is wrong with an SRDO, as far as the file shows it.</summary>
public enum SrdoProblemKind
{
    /// <summary>The information direction is none of 0, 1 and 2.</summary>
    Direction,

    /// <summary>The first COB-ID is not odd or not from 0x101 to 0x17F, or the second one is not the next number.</summary>
    CobIds,

    /// <summary>The refresh time or the validation time is 0, so that nothing would be monitored.</summary>
    Times,

    /// <summary>The number of mapped entries is odd, so that one has no counterpart.</summary>
    OddCount,

    /// <summary>More bits are mapped than a CAN frame carries.</summary>
    TooLong,

    /// <summary>The plain and the inverted entry of a pair do not have the same length.</summary>
    PairLength,

    /// <summary>An entry names an object the file does not have, or is no mapping value.</summary>
    ObjectMissing,

    /// <summary>An entry names an object whose <c>SRDOMapping</c> says that it cannot be mapped.</summary>
    NotMappable,

    /// <summary>The length in an entry is not the one of the data type of its object.</summary>
    ObjectLength,

    /// <summary>The access type of a mapped object does not fit the direction.</summary>
    Access,

    /// <summary><c>InvertedSRAD</c> of the plain object names another object than the pair has.</summary>
    Counterpart,
}

/// <summary>One problem of an SRDO.</summary>
/// <param name="Kind">What is wrong.</param>
/// <param name="Pair">The number of the pair it is about; <see langword="null"/> for the SRDO as a whole.</param>
public readonly record struct SrdoProblem(SrdoProblemKind Kind, int? Pair = null);

/// <summary>
/// Checks what a file says about an SRDO: its communication parameters, the lengths of its mapping
/// and the objects that are mapped. This is a check of the file. It says nothing about whether a
/// device or a machine is functionally safe.
/// </summary>
public static class SrdoChecks
{
    /// <summary>The problems of <paramref name="srdo"/>, those of the whole first and then by pair.</summary>
    /// <param name="document">The document.</param>
    /// <param name="srdo">An SRDO that was read from the document as it is now.</param>
    public static IReadOnlyList<SrdoProblem> Of(DeviceDocument document, Srdo srdo)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(srdo);
        return [.. OfWhole(srdo).Select(kind => new SrdoProblem(kind)), .. srdo.Pairs.SelectMany(pair => OfPair(document, srdo, pair).Distinct().Select(kind => new SrdoProblem(kind, pair.Number)))];
    }

    private static IEnumerable<SrdoProblemKind> OfWhole(Srdo srdo)
    {
        if (srdo.HasCommunication && srdo.Direction == SrdoDirection.Unknown)
        {
            yield return SrdoProblemKind.Direction;
        }

        // EN 50325-5: 0x101 … 0x180, an odd number for the plain data and the next one for the inverted.
        if (srdo.PlainCobId?.Number is { } plain && srdo.InvertedCobId?.Number is { } inverted
            && (plain is < 0x101 or > 0x17F || plain % 2 == 0 || inverted != plain + 1))
        {
            yield return SrdoProblemKind.CobIds;
        }

        if (srdo.Direction != SrdoDirection.Off && (IsZero(srdo.CycleTime) || IsZero(srdo.ValidationTime)))
        {
            yield return SrdoProblemKind.Times;
        }

        if (srdo.Pairs.Any(p => p.Inverted is null))
        {
            yield return SrdoProblemKind.OddCount;
        }

        if (Math.Max(srdo.UsedBits, srdo.Pairs.Sum(p => p.Inverted?.BitLength ?? 0)) > Pdo.FrameBits)
        {
            yield return SrdoProblemKind.TooLong;
        }
    }

    private static IEnumerable<SrdoProblemKind> OfPair(DeviceDocument document, Srdo srdo, SrdoPair pair)
    {
        if (!pair.HasSameLength)
        {
            yield return SrdoProblemKind.PairLength;
        }

        foreach (PdoEntry entry in new[] { pair.Plain, pair.Inverted }.OfType<PdoEntry>())
        {
            foreach (SrdoProblemKind problem in OfEntry(document, srdo, entry))
            {
                yield return problem;
            }
        }

        if (pair is { Plain.Target: { } from, Inverted.Target: { } to }
            && InvertedOf(document, from.Index, from.SubIndex) is { } stated
            && stated != new InvertedSrad(to.Index, to.SubIndex))
        {
            yield return SrdoProblemKind.Counterpart;
        }
    }

    private static IEnumerable<SrdoProblemKind> OfEntry(DeviceDocument document, Srdo srdo, PdoEntry entry)
    {
        if (entry.Target is not { } target)
        {
            yield return SrdoProblemKind.ObjectMissing;
            yield break;
        }

        // Below 0x1000 a data type fills a gap.
        if (target.IsDummy)
        {
            yield break;
        }

        if (PdoMapping.Find(document, target.Index, target.SubIndex) is not { } found)
        {
            yield return SrdoProblemKind.ObjectMissing;
            yield break;
        }

        if (!MayBeMapped(document, target.Index, target.SubIndex))
        {
            yield return SrdoProblemKind.NotMappable;
        }

        if (PdoMapping.BitLength(found.DataType) is { } bits && bits != target.BitLength)
        {
            yield return SrdoProblemKind.ObjectLength;
        }

        if (!Fits(found.Access, srdo.Direction))
        {
            yield return SrdoProblemKind.Access;
        }
    }

    private static InvertedSrad? InvertedOf(DeviceDocument document, ushort index, byte subIndex)
    {
        CanOpenObject? holder = document.ObjectDictionary.Objects.GetValueOrDefault(index);
        return InvertedSrad.Parse(holder?.SubObjects.GetValueOrDefault(subIndex)?.InvertedSrad ?? holder?.InvertedSrad);
    }

    // A file that does not have the key SRDOMapping says nothing.
    private static bool MayBeMapped(DeviceDocument document, ushort index, byte subIndex)
    {
        CanOpenObject holder = document.ObjectDictionary.Objects[index];
        return holder.SubObjects.TryGetValue(subIndex, out CanOpenSubObject? sub)
            ? sub.SrdoMapping || !sub.SrdoMappingSpecified
            : holder.SrdoMapping || !holder.SrdoMappingSpecified;
    }

    // For an SRDO that says no direction, both will do.
    private static bool Fits(AccessType access, SrdoDirection direction) => direction switch
    {
        SrdoDirection.Transmit => PdoMapping.Fits(access, PdoMappingMode.Optional, PdoDirection.Transmit),
        SrdoDirection.Receive => PdoMapping.Fits(access, PdoMappingMode.Optional, PdoDirection.Receive),
        _ => true,
    };

    private static bool IsZero(PdoParameter? time) => time?.Number == 0;
}

using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>A stored signature that is written anew, which can be taken back.</summary>
public sealed class SrdoSignatureChange
{
    private readonly CanOpenSubObject _entry;
    private readonly bool _configured;
    private readonly string? _previous;
    private readonly string _value;

    internal SrdoSignatureChange(int number, CanOpenSubObject entry, bool configured, string value)
        => (Number, _entry, _configured, _previous, _value) = (number, entry, configured, configured ? entry.ParameterValue : entry.DefaultValue, value);

    /// <summary>The number of the SRDO, which is the sub-index in 0x13FF.</summary>
    public int Number { get; }

    /// <summary>Writes the signature.</summary>
    public void Apply() => Set(_value);

    /// <summary>Puts back what was there.</summary>
    public void Revert() => Set(_previous);

    private void Set(string? value)
    {
        if (_configured)
        {
            _entry.ParameterValue = value;
        }
        else
        {
            _entry.DefaultValue = value;
        }
    }
}

/// <summary>A stored signature that is the one of the parameters.</summary>
/// <param name="Raw">The value as it is written.</param>
/// <param name="NodeId">The node-ID it is right for, when the parameters depend on one the file does not have.</param>
public readonly record struct RightSignature(string Raw, byte? NodeId);

/// <summary>
/// The safety configuration signature (0x13FF): a checksum over the parameters of each SRDO, which the
/// device calculates as well and compares (EN 50325-5; the terms and their order as in CiA 406-C,
/// Table 16). See docs/decisions/0040-srdo-view.md.
/// </summary>
public static class SrdoSignature
{
    /// <summary>The object with the signatures; the sub-index is the number of the SRDO.</summary>
    public const ushort Index = 0x13FF;

    /// <summary>The object that says the configuration was confirmed (0xA5). Only the device is to say so, so nothing here writes it.</summary>
    public const ushort ConfirmationIndex = 0x13FE;

    /// <summary>CRC-16 with the polynomial x¹⁶ + x¹² + x⁵ + 1 and the start value 0.</summary>
    /// <param name="data">The bytes.</param>
    public static ushort Crc(IEnumerable<byte> data)
    {
        ArgumentNullException.ThrowIfNull(data);
        ushort crc = 0;
        foreach (byte value in data)
        {
            crc ^= (ushort)(value << 8);
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1);
            }
        }

        return crc;
    }

    /// <summary>The change that stores the calculated signature of an SRDO.</summary>
    /// <param name="document">The document.</param>
    /// <param name="srdo">An SRDO that was read from the document as it is now.</param>
    /// <returns><see langword="null"/> when it is stored already, cannot be calculated or cannot be written.</returns>
    public static SrdoSignatureChange? Store(DeviceDocument document, Srdo srdo)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(srdo);
        if (srdo.CalculatedSignature is not { } signature || srdo.SignatureState is SrdoSignatureState.Matches or SrdoSignatureState.MatchesNodeId || Entry(document, srdo.Number) is not { } entry)
        {
            return null;
        }

        string value = srdo.StoredSignature?.Raw is { } like && ValueNotation.TryParseInteger(like, out var stored) && !stored.IsZero
            ? ValueNotation.WriteLike(signature, like, CanOpenDataType.Unsigned16)
            : ObjectDescriptions.Index(signature);
        return new SrdoSignatureChange(srdo.Number, entry, document.Configuration is not null, value);
    }

    /// <summary>
    /// Remembers which signatures are right, so that they can be kept right after a change
    /// (<see cref="Outdated"/>). One that is wrong is left out: it says that the parameters were not
    /// confirmed, and writing it anew would hide that. So is a formula, which a number would replace.
    /// </summary>
    /// <param name="document">The document before the change.</param>
    /// <returns>The stored signatures by the number of the SRDO.</returns>
    public static IReadOnlyDictionary<int, RightSignature> Right(DeviceDocument document)
        => SrdoReader.Read(document)
            .Where(s => (s.SignatureState is SrdoSignatureState.Matches or SrdoSignatureState.MatchesNodeId) && ValueNotation.TryParseInteger(s.StoredSignature!.Raw, out _))
            .ToDictionary(s => s.Number, s => new RightSignature(s.StoredSignature!.Raw, s.SignatureNodeId));

    /// <summary>The SRDOs whose signature was right and is not any more, although nobody changed the signature itself.</summary>
    /// <param name="document">The document after the change.</param>
    /// <param name="right">What <see cref="Right"/> returned before it.</param>
    /// <returns>
    /// The SRDOs as they are now. The calculated signature of one that was right for a node-ID is that
    /// of the same node-ID.
    /// </returns>
    public static IReadOnlyList<Srdo> Outdated(DeviceDocument document, IReadOnlyDictionary<int, RightSignature> right)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(right);
        return right.Count == 0
            ? []
            : [.. SrdoReader.Read(document)
                .Where(s => right.TryGetValue(s.Number, out RightSignature before) && before.Raw == s.StoredSignature?.Raw)
                .Select(s => s.CalculatedSignature is null && right[s.Number].NodeId is { } nodeId
                    ? s with { CalculatedSignature = SrdoReader.SignatureWith(document, s.Number, nodeId) }
                    : s)
                .Where(s => s.SignatureState is SrdoSignatureState.Differs or SrdoSignatureState.NotCalculable)];
    }

    /// <summary>
    /// Calculates the signatures of a configuration that was made from <paramref name="source"/> anew, where the
    /// source has the right one: mostly it is that of node-ID 1. One that is wrong there stays as it is.
    /// </summary>
    /// <param name="source">The EDS or XDD.</param>
    /// <param name="made">The configuration; it is changed.</param>
    internal static void Follow(DeviceDocument source, DeviceDocument made)
    {
        foreach (Srdo srdo in Outdated(made, Right(source)))
        {
            Store(made, srdo)?.Apply();
        }
    }

    /// <summary>
    /// The numbers of SRDOs that have a signature although the file has neither of their parameters.
    /// A 0 is no signature: a device can have an entry for each SRDO it could have.
    /// </summary>
    /// <param name="document">The document.</param>
    public static IReadOnlyList<int> WithoutSrdo(DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        CanOpenObject? holder = document.ObjectDictionary.Objects.GetValueOrDefault(Index);
        var values = ParameterValues.Of(document);
        return [.. Enumerable.Range(1, SrdoReader.MaxSrdos)
            .Where(number => values.Parameter(holder, (byte)number)?.Number > 0)
            .Except(SrdoReader.Read(document).Select(s => s.Number))];
    }

    // The entry a save writes: not one the device does not let be written, nor a default that a
    // compact object has in common for all entries.
    private static CanOpenSubObject? Entry(DeviceDocument document, int number)
        => document.ObjectDictionary.Objects.TryGetValue(Index, out CanOpenObject? holder)
            && holder.SubObjects.TryGetValue((byte)number, out CanOpenSubObject? entry)
            && (document.Configuration is not null ? entry.AccessType is not (AccessType.ReadOnly or AccessType.Constant) : !ObjectStructure.IsCompact(holder))
                ? entry
                : null;

    internal static (ushort? Signature, IReadOnlyList<(ushort Index, byte SubIndex)> Missing) Calculate(
        ParameterValues values, CanOpenObject? communication, ushort communicationIndex, CanOpenObject? mapping, ushort mappingIndex)
    {
        List<byte> data = [];
        List<(ushort, byte)> missing = [];

        // The transmission type (sub-index 4) is not part of it.
        Append(communication, communicationIndex, 1, 1);
        Append(communication, communicationIndex, 2, 2);
        Append(communication, communicationIndex, 3, 1);
        Append(communication, communicationIndex, 5, 4);
        Append(communication, communicationIndex, 6, 4);
        uint count = Append(mapping, mappingIndex, 0, 1) ?? 0;
        for (byte entry = 1; entry <= count; entry++)
        {
            data.Add(entry);
            Append(mapping, mappingIndex, entry, 4);
        }

        return (missing.Count == 0 ? Crc(data) : null, missing);

        // The lowest byte first.
        uint? Append(CanOpenObject? holder, ushort index, byte subIndex, int bytes)
        {
            uint limit = subIndex == 0 ? SrdoReader.MaxEntries : uint.MaxValue >> (32 - (8 * bytes));
            if (values.Parameter(holder, subIndex)?.Number is not { } number || number > limit)
            {
                missing.Add((index, subIndex));
                return null;
            }

            for (int i = 0; i < bytes; i++)
            {
                data.Add((byte)(number >> (8 * i)));
            }

            return number;
        }
    }
}

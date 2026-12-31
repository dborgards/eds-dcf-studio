using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>
/// Reads the PDOs of a device description out of its communication parameters (0x1400…0x15FF,
/// 0x1800…0x19FF) and mapping parameters (0x1600…0x17FF, 0x1A00…0x1BFF), as CiA 301 defines them.
/// It describes what the file says and judges nothing; the validation does.
/// </summary>
public static class PdoReader
{
    private const int PerDirection = 512;
    private const int MappingOffset = 0x200;

    private const uint SwitchedOffFlag = 1u << 31;
    private const uint ExtendedFlag = 1u << 29;
    internal const uint ExtendedIdentifier = 0x1FFFFFFF;

    /// <summary>All PDOs of <paramref name="document"/> that have one of the two parameters: the RPDOs, then the TPDOs.</summary>
    /// <param name="document">The document. Of a configuration the configured values count, and its node-ID resolves <c>$NODEID</c>.</param>
    public static IReadOnlyList<Pdo> Read(DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Read(document, ParameterValues.Of(document));
    }

    /// <summary>The same with <paramref name="nodeId"/> in place of the document's own node-ID.</summary>
    internal static IReadOnlyList<Pdo> Read(DeviceDocument document, byte nodeId)
        => Read(document, ParameterValues.Of(document) with { NodeId = nodeId });

    private static IReadOnlyList<Pdo> Read(DeviceDocument document, ParameterValues values)
        => [.. Read(document, values, PdoDirection.Receive, 0x1400), .. Read(document, values, PdoDirection.Transmit, 0x1800)];

    /// <summary>The node-ID with which a COB-ID that depends on it has <paramref name="identifier"/>; <see langword="null"/> when there is none.</summary>
    internal static byte? NodeIdFor(PdoCobId cobId, uint identifier)
    {
        // Its node-ID is known, and gives no identifier.
        if (cobId.IsTooLong)
        {
            return null;
        }

        for (byte nodeId = 1; nodeId <= 127; nodeId++)
        {
            if (IdentifierFor(cobId, nodeId) == identifier)
            {
                return nodeId;
            }
        }

        return null;
    }

    /// <summary>The CAN identifier a COB-ID stands for with a node-ID.</summary>
    internal static uint? IdentifierFor(PdoCobId cobId, byte nodeId) => IdentifierIn(ParameterValues.Resolve(cobId.Raw, nodeId), cobId.IsExtended).Identifier;

    // Without its upper bits a number that is too large for 11 bits would be the identifier of another frame.
    private static (uint? Identifier, bool IsTooLong) IdentifierIn(uint? cobId, bool isExtended)
        => (cobId & ExtendedIdentifier) is { } identifier && (isExtended || identifier <= Objects.CobId.BaseIdentifier)
            ? (identifier, false)
            : (null, cobId is not null);

    private static IEnumerable<Pdo> Read(DeviceDocument document, ParameterValues values, PdoDirection direction, int first)
    {
        var objects = document.ObjectDictionary.Objects;
        for (int i = 0; i < PerDirection; i++)
        {
            var communicationIndex = (ushort)(first + i);
            var mappingIndex = (ushort)(communicationIndex + MappingOffset);
            CanOpenObject? communication = objects.GetValueOrDefault(communicationIndex);
            CanOpenObject? mapping = objects.GetValueOrDefault(mappingIndex);
            if (communication is null && mapping is null)
            {
                continue;
            }

            (PdoMappingState state, int count) = Count(values, mapping);
            yield return new Pdo
            {
                Direction = direction,
                Number = i + 1,
                CommunicationIndex = communicationIndex,
                MappingIndex = mappingIndex,
                HasCommunication = communication is not null,
                HasMapping = mapping is not null,
                CobId = CobId(values, communication),
                TransmissionType = values.Parameter(communication, 2),
                InhibitTime = values.Parameter(communication, 3),
                EventTimer = values.Parameter(communication, 5),
                State = state,
                MappedCount = count,
                Entries = mapping is null ? [] : Entries(values, mapping, count),
            };
        }
    }

    private static (PdoMappingState State, int Count) Count(ParameterValues values, CanOpenObject? mapping)
        => values.Parameter(mapping, 0)?.Number switch
        {
            null => (PdoMappingState.Unknown, 0),
            0 => (PdoMappingState.Off, 0),
            <= 64 and var count => (PdoMappingState.Mapped, (int)count),
            254 or 255 => (PdoMappingState.Multiplexed, 0),
            _ => (PdoMappingState.Invalid, 0),
        };

    private static PdoCobId? CobId(ParameterValues values, CanOpenObject? communication)
    {
        if (values.Parameter(communication, 1) is not { } parameter)
        {
            return null;
        }

        uint flags = ParameterValues.CobIdFlags(parameter.Raw, values.NodeId, parameter.Number) ?? 0;
        bool extended = (flags & ExtendedFlag) != 0;
        (uint? identifier, bool isTooLong) = IdentifierIn(parameter.Number, extended);
        return new PdoCobId(parameter.Raw, identifier, extended, (flags & SwitchedOffFlag) != 0) { IsTooLong = isTooLong };
    }

    // The entries follow one another without a gap, in the order of their sub-indices.
    private static List<PdoEntry> Entries(ParameterValues values, CanOpenObject mapping, int count)
    {
        List<PdoEntry> entries = [];
        int bit = 0;
        foreach (byte subIndex in mapping.SubObjects.Keys.Where(s => s is not (0 or 0xFF)).Order())
        {
            string raw = values.Raw(mapping, subIndex) ?? string.Empty;
            PdoEntry entry = new(subIndex, raw, PdoMappingEntry.Parse(raw, values.NodeId), subIndex <= count ? bit : null);
            entries.Add(entry);
            bit += entry.IsActive ? entry.BitLength : 0;
        }

        return entries;
    }
}

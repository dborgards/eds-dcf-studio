using System.Globalization;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Folders;

/// <summary>A CAN-ID a device sends with, and the parameter that says so.</summary>
/// <param name="Identifier">The CAN-ID, without the flags of the COB-ID.</param>
/// <param name="IsExtended">Whether it has 29 bits.</param>
/// <param name="Index">The index of the parameter.</param>
/// <param name="SubIndex">Its sub-index; <see langword="null"/> for an object without sub-objects.</param>
public sealed record SentIdentifier(uint Identifier, bool IsExtended, ushort Index, byte? SubIndex)
{
    /// <summary>The parameter as <c>0x1800:01</c>, or <c>0x1014</c>.</summary>
    public string Location => SubIndex is { } sub
        ? string.Create(CultureInfo.InvariantCulture, $"0x{Index:X4}:{sub:X2}")
        : string.Create(CultureInfo.InvariantCulture, $"0x{Index:X4}");
}

/// <summary>A configured device as a node of a network.</summary>
/// <param name="File">The DCF or XDC.</param>
/// <param name="NodeId">Its node-ID, 1 to 127.</param>
/// <param name="NetNumber">The number of its network; 0 when the file has none.</param>
/// <param name="Sent">The CAN-IDs it sends with, by object. One that is switched off, or does not fit its frame, is not among them.</param>
public sealed record NetworkDevice(FolderFile File, byte NodeId, uint NetNumber, IReadOnlyList<SentIdentifier> Sent)
{
    /// <summary>The node <paramref name="document"/> configures; <see langword="null"/> when it states no valid node-ID.</summary>
    /// <param name="file">The file it was read from.</param>
    /// <param name="document">The document.</param>
    public static NetworkDevice? Of(FolderFile file, DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(document);
        return document.Commissioning is { NodeId: > 0 and <= CommissioningInput.MaxNodeId } commissioning
            ? new NetworkDevice(file, commissioning.NodeId, commissioning.NetNumber, [.. SentBy(document, commissioning.NodeId)])
            : null;
    }

    private static IEnumerable<SentIdentifier> SentBy(DeviceDocument document, byte nodeId)
    {
        foreach (CanOpenObject entry in document.ObjectDictionary.Objects.Values.OrderBy(o => o.Index))
        {
            IEnumerable<(byte? SubIndex, string? Configured, string? Default)> values = entry.SubObjects.Count == 0
                ? [(null, entry.ParameterValue, entry.DefaultValue)]
                : entry.SubObjects.Values.OrderBy(s => s.SubIndex).Select(s => ((byte?)s.SubIndex, s.ParameterValue, s.DefaultValue));
            foreach (var (subIndex, configured, defaultValue) in values.Where(v => CobId.IsAt(entry.Index, v.SubIndex)))
            {
                string? raw = string.IsNullOrWhiteSpace(configured) ? defaultValue : configured;
                uint? number = string.IsNullOrWhiteSpace(raw) ? null : ParameterValues.Resolve(raw.Trim(), nodeId);
                if (CobId.Read(entry.Index, subIndex ?? 0, number, nodeId) is { IsSent: true, IsTooLong: false } cobId)
                {
                    yield return new SentIdentifier(cobId.Identifier, cobId.IsExtended, entry.Index, subIndex);
                }
            }
        }

        // An SRDO has a CAN-ID for each of its two frames, always one of 11 bits. Its direction is a parameter of its own.
        foreach (Srdo srdo in SrdoReader.Read(document).Where(s => s.Direction == SrdoDirection.Transmit))
        {
            foreach (PdoParameter parameter in new[] { srdo.PlainCobId, srdo.InvertedCobId }.OfType<PdoParameter>())
            {
                if (parameter.Number is { } identifier and <= CobId.BaseIdentifier)
                {
                    yield return new SentIdentifier(identifier, false, srdo.CommunicationIndex, parameter.SubIndex);
                }
            }
        }
    }
}

/// <summary>What two devices of a network must not share.</summary>
public enum NetworkConflictKind
{
    /// <summary>The node-ID.</summary>
    NodeId,

    /// <summary>A CAN-ID that they send with.</summary>
    Identifier,
}

/// <summary>A device that takes part in a conflict.</summary>
/// <param name="Node">The device.</param>
/// <param name="Sent">The CAN-ID and its parameter; <see langword="null"/> for a node-ID.</param>
public sealed record NetworkPlace(NetworkDevice Node, SentIdentifier? Sent);

/// <summary>A node-ID or CAN-ID that several devices of a network use.</summary>
/// <param name="Kind">Which of the two.</param>
/// <param name="Places">The devices, two or more, in the order of the scan.</param>
public sealed record NetworkConflict(NetworkConflictKind Kind, IReadOnlyList<NetworkPlace> Places)
{
    /// <summary>The number as the user knows it: the node-ID in decimal, the CAN-ID in hexadecimal digits.</summary>
    public string Number => Places[0].Sent is { } sent
        ? string.Create(CultureInfo.InvariantCulture, $"0x{sent.Identifier.ToString(sent.IsExtended ? "X8" : "X3", CultureInfo.InvariantCulture)}")
        : Places[0].Node.NodeId.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// The configured devices that are taken for one network: the DCF and XDC files of one folder,
/// without its subfolders, that have the same network number.
/// </summary>
/// <param name="Folder">The path relative to the scanned folder, with <c>/</c>; empty for the folder itself.</param>
/// <param name="NetNumber">The network number the files state; 0 when they state none.</param>
/// <param name="Nodes">The devices, two or more, in the order of the scan.</param>
/// <param name="Conflicts">What they must not share: node-IDs first, then CAN-IDs, both ascending.</param>
public sealed record FolderNetwork(string Folder, uint NetNumber, IReadOnlyList<NetworkDevice> Nodes, IReadOnlyList<NetworkConflict> Conflicts)
{
    /// <summary>The networks of two devices or more among <paramref name="results"/>, by folder and network number.</summary>
    /// <param name="results">The results of a folder run.</param>
    /// <remarks>Files that differ in their extension only are one device: a DCF and the XDC it was converted to.</remarks>
    public static IReadOnlyList<FolderNetwork> Of(IEnumerable<FolderFileResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        return [.. results
            .Select(r => r.Node)
            .OfType<NetworkDevice>()
            .DistinctBy(n => (Path.ChangeExtension(n.File.RelativePath, null), n.NodeId, n.NetNumber))
            .GroupBy(n => (Folder: FolderOf(n.File.RelativePath), n.NetNumber))
            .Where(g => g.Skip(1).Any())
            .OrderBy(g => g.Key.Folder, StringComparer.Ordinal)
            .ThenBy(g => g.Key.NetNumber)
            .Select(g => new FolderNetwork(g.Key.Folder, g.Key.NetNumber, [.. g], [.. ConflictsOf([.. g])]))];
    }

    private static string FolderOf(string relativePath) => relativePath[..Math.Max(0, relativePath.LastIndexOf('/'))];

    private static IEnumerable<NetworkConflict> ConflictsOf(NetworkDevice[] nodes)
        => nodes
            .GroupBy(n => n.NodeId)
            .Where(g => g.Skip(1).Any())
            .OrderBy(g => g.Key)
            .Select(g => new NetworkConflict(NetworkConflictKind.NodeId, [.. g.Select(n => new NetworkPlace(n, null))]))
            .Concat(nodes
                .SelectMany(n => n.Sent.DistinctBy(s => (s.Identifier, s.IsExtended)).Select(s => new NetworkPlace(n, s)))
                .GroupBy(p => (p.Sent!.IsExtended, p.Sent.Identifier))

                // Devices with the same node-ID share most of their CAN-IDs; the node-ID is what is wrong there.
                .Where(g => g.DistinctBy(p => p.Node.NodeId).Skip(1).Any())
                .OrderBy(g => g.Key)
                .Select(g => new NetworkConflict(NetworkConflictKind.Identifier, [.. g])));
}

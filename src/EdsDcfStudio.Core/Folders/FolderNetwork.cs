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
/// <param name="Format">Which of the two.</param>
/// <param name="NodeId">Its node-ID, 1 to 127.</param>
/// <param name="NodeName">Its node name; empty when the file has none.</param>
/// <param name="NetNumber">The number of its network; 0 when the file has none.</param>
/// <param name="Sent">The CAN-IDs it sends with, by object. One that is switched off, or does not fit its frame, is not among them.</param>
public sealed record NetworkDevice(FolderFile File, DeviceDescriptionFormat Format, byte NodeId, string NodeName, ulong NetNumber, IReadOnlyList<SentIdentifier> Sent)
{
    /// <summary>Configured rate in kbit/s, if explicitly stated.</summary>
    public ushort? BitRate { get; init; }

    private static ulong NetworkNumber(DeviceDocument document, uint number)
    {
        if (document.Format == DeviceDescriptionFormat.Xdc && number == 0 && document.SourceText is { } source)
        {
            // XDC allows unsignedLong. EdsDcfNet 1.23 retains a larger lexical value only for writing.
            using var input = new StringReader(source);
            using var reader = System.Xml.XmlReader.Create(input, new System.Xml.XmlReaderSettings
            {
                DtdProcessing = System.Xml.DtdProcessing.Prohibit,
                XmlResolver = null,
            });
            while (reader.Read())
            {
                if (reader.LocalName == "deviceCommissioning" &&
                    ulong.TryParse(reader.GetAttribute("networkNumber"), NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong value))
                {
                    return value;
                }
            }
        }

        return number;
    }

    private static ushort? Rate(DeviceDocument document, ushort rate)
    {
        if (rate == 0)
        {
            return null;
        }

        // The DCF reader can assume 250 for an absent or invalid key.
        if (document.Format != DeviceDescriptionFormat.Dcf || document.SourceText is not { } text)
        {
            return rate;
        }

        string[] lines = SourceMap.SplitLines(text);
        var sections = SourceMap.Parse(lines).Sections;
        string name = sections.Any(s => s.Name.Equals("DeviceComissioning", StringComparison.OrdinalIgnoreCase))
            ? "DeviceComissioning" : "DeviceCommissioning";
        // The reader merges repeated sections. The last occurrence of a key wins.
        foreach (SourceSection section in sections.Reverse().Where(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            for (int i = section.LastLine - 1; i >= section.FirstLine; i--)
            {
                string[] fields = lines[i].Split('=', 2);
                if (fields.Length == 2 && fields[0].Trim().Equals("Baudrate", StringComparison.OrdinalIgnoreCase))
                {
                    return ParameterValues.Resolve(fields[1].Split(';')[0].Trim(), null) == rate ? rate : null;
                }
            }
        }

        return null;
    }

    /// <summary>The node <paramref name="document"/> configures; <see langword="null"/> when it states no valid node-ID.</summary>
    /// <param name="file">The file it was read from.</param>
    /// <param name="document">The document.</param>
    public static NetworkDevice? Of(FolderFile file, DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(document);
        return document.Commissioning is { NodeId: > 0 and <= CommissioningInput.MaxNodeId } commissioning
            ? new NetworkDevice(file, document.Format, commissioning.NodeId, commissioning.NodeName, NetworkNumber(document, commissioning.NetNumber), [.. SentBy(document, commissioning.NodeId)]) { BitRate = Rate(document, commissioning.Baudrate) }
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
            foreach (PdoParameter parameter in new[] { srdo.PlainCobId, srdo.InvertedCobId }.OfType<PdoParameter>().Where(p => p.Number <= CobId.BaseIdentifier))
            {
                yield return new SentIdentifier(parameter.Number!.Value, false, srdo.CommunicationIndex, parameter.SubIndex);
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

    /// <summary>The configured bit rates differ.</summary>
    BitRate,
}

/// <summary>A device that takes part in a conflict.</summary>
/// <param name="Node">The device.</param>
/// <param name="Sent">The CAN-ID and its parameter; <see langword="null"/> for a node-ID.</param>
public sealed record NetworkPlace(NetworkDevice Node, SentIdentifier? Sent)
{
    /// <summary>The evidence against this file.</summary>
    public string? Detail(NetworkConflictKind kind) => kind == NetworkConflictKind.BitRate
        ? FormattableString.Invariant($"{Node.BitRate} kbit/s") : Sent?.Location;
}

/// <summary>A node-ID or CAN-ID that several devices of a network use.</summary>
/// <param name="Kind">Which of the two.</param>
/// <param name="Places">The devices, two or more, in the order of the scan.</param>
public sealed record NetworkConflict(NetworkConflictKind Kind, IReadOnlyList<NetworkPlace> Places)
{
    /// <summary>The number as the user knows it: the node-ID in decimal, the CAN-ID in hexadecimal digits.</summary>
    public string Number => Kind == NetworkConflictKind.BitRate
        ? string.Join(", ", Places.Select(p => p.Node.BitRate!.Value).Distinct().Order().Select(r => r.ToString(CultureInfo.InvariantCulture)))
        : Places[0].Sent is { } sent
        ? string.Create(CultureInfo.InvariantCulture, $"0x{sent.Identifier.ToString(sent.IsExtended ? "X8" : "X3", CultureInfo.InvariantCulture)}")
        : Places[0].Node.NodeId.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// The configured devices that are taken for one network: the DCF and XDC files of a folder and all
/// its subfolders that have the same network number.
/// </summary>
/// <param name="NetNumber">The network number the files state; 0 when they state none.</param>
/// <param name="Nodes">The devices, two or more, in the order of the scan.</param>
/// <param name="Conflicts">What they must not share: node-IDs first, then CAN-IDs, both ascending.</param>
public sealed record FolderNetwork(ulong NetNumber, IReadOnlyList<NetworkDevice> Nodes, IReadOnlyList<NetworkConflict> Conflicts)
{
    /// <summary>The networks of two devices or more among <paramref name="results"/>, by network number.</summary>
    /// <param name="results">The results of a folder run.</param>
    public static IReadOnlyList<FolderNetwork> Of(IEnumerable<FolderFileResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        return [.. results
            .Select(r => r.Node)
            .OfType<NetworkDevice>()
            .GroupBy(n => n.NetNumber)
            .OrderBy(g => g.Key)
            .Select(g => (NetNumber: g.Key, Nodes: WithoutConversions([.. g])))
            .Where(n => n.Nodes.Length > 1)
            .Select(n => new FolderNetwork(n.NetNumber, n.Nodes, [.. ConflictsOf(n.Nodes)]))];
    }

    // A DCF and the XDC it was converted to are one device, wherever the two lie: they have the same file
    // name, node-ID and node name. Two files of one format never are, so the format with more files stays.
    private static NetworkDevice[] WithoutConversions(NetworkDevice[] nodes)
    {
        HashSet<NetworkDevice> kept = [.. nodes
            .GroupBy(n => (Path.GetFileNameWithoutExtension(n.File.FullPath), n.NodeId, n.NodeName))
            .SelectMany(same => same.GroupBy(n => n.Format).MaxBy(g => g.Count())!)];
        return [.. nodes.Where(kept.Contains)];
    }

    private static IEnumerable<NetworkConflict> Rates(NetworkDevice[] nodes)
    {
        NetworkDevice[] known = [.. nodes.Where(n => n.BitRate.HasValue)];
        if (known.DistinctBy(n => n.BitRate).Skip(1).Any())
        {
            yield return new NetworkConflict(NetworkConflictKind.BitRate, [.. known.Select(n => new NetworkPlace(n, null))]);
        }
    }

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
                .Select(g => new NetworkConflict(NetworkConflictKind.Identifier, [.. g])))
            .Concat(Rates(nodes));
}

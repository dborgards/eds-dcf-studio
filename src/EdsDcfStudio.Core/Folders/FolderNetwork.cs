using System.Globalization;
using EdsDcfNet.PdoTesting;
using EdsDcfNet.Validation;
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

/// <summary>
/// What a PDO in use receives with, carries or is timed by: the CAN-ID of an RPDO, an entry of a mapping with how its
/// bits are read, the cycle of a TPDO.
/// </summary>
/// <param name="Location">The parameter, as <c>0x1400:01</c>.</param>
/// <param name="Value">What it says, resolved.</param>
public sealed record PdoStatement(string Location, string Value);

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

    /// <summary>
    /// What its PDOs receive with and carry. No conflict between devices, which may well receive the same frame;
    /// but two files of one device have to agree on it.
    /// </summary>
    public IReadOnlyList<PdoStatement> Pdos { get; init; } = [];

    /// <summary>Whether the file still says all that a network is compared by.</summary>
    /// <param name="now">What the same file says now; <see langword="null"/> when it is no node any more.</param>
    public bool IsUnchangedIn(NetworkDevice? now)
        => now is not null && (now.NodeId, now.NodeName, now.NetNumber, now.BitRate) == (NodeId, NodeName, NetNumber, BitRate)
            && now.Sent.SequenceEqual(Sent) && now.Pdos.SequenceEqual(Pdos);

    /// <summary>The node <paramref name="document"/> configures; <see langword="null"/> when it states no valid node-ID.</summary>
    /// <param name="file">The file it was read from.</param>
    /// <param name="document">The document.</param>
    public static NetworkDevice? Of(FolderFile file, DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(document);
        if (document.Configuration is not { } configuration || ConfiguredNetworkNode.From(configuration) is not { } node)
        {
            return null;
        }

        // EdsDcfNet uses sub-index zero for a scalar. Studio navigates to the object itself.
        var sent = node.Producers.Select(p => new SentIdentifier(p.Identifier, p.Extended, p.Index, p.SubIndex == 0 ? null : p.SubIndex));
        ParameterValues values = ParameterValues.Of(document);
        return new NetworkDevice(file, document.Format, node.NodeId, node.NodeName, node.NetNumber, [.. sent])
        {
            BitRate = node.BitRate,
            Pdos = [.. PdoReader.Read(document, node.NodeId).Where(p => p.CobId is { Identifier: > 0, IsSwitchedOff: false })
                .SelectMany(p => StatementsOf(document, p, values.Raw(document.ObjectDictionary.Objects.GetValueOrDefault(p.MappingIndex), 0) is { } count ? ParameterValues.Resolve(count, node.NodeId) : null))],
        };
    }

    private static IEnumerable<PdoStatement> StatementsOf(DeviceDocument document, Pdo pdo, uint? mapped)
    {
        // That of a TPDO is among the CAN-IDs the device sends with.
        if (pdo is { Direction: PdoDirection.Receive, CobId: { Identifier: { } identifier } cobId })
        {
            var received = new SentIdentifier(identifier, cobId.IsExtended, pdo.CommunicationIndex, 1);
            yield return new PdoStatement(received.Location, NetworkConflict.Text(received));
        }

        if (DbcFile.CycleOf(pdo) is { } cycle)
        {
            yield return new PdoStatement(string.Create(CultureInfo.InvariantCulture, $"0x{pdo.CommunicationIndex:X4}:05"), string.Create(CultureInfo.InvariantCulture, $"{cycle} ms"));
        }

        // It says more than the entries that are there: some can be missing, and 0 or 254 are no number of them.
        if (mapped is { } number)
        {
            yield return new PdoStatement(string.Create(CultureInfo.InvariantCulture, $"0x{pdo.MappingIndex:X4}:00"), number.ToString(CultureInfo.InvariantCulture));
        }

        Dictionary<byte, PdoSignal> signals = PdoLayout.Of(document, pdo)?.Signals.ToDictionary(s => s.EntrySubIndex) ?? [];
        foreach (PdoEntry entry in pdo.Entries.Where(e => e.IsActive))
        {
            string reading = signals.TryGetValue(entry.SubIndex, out PdoSignal? signal) ? ReadingOf(document, signal, entry.Target!.Value) : string.Empty;
            yield return new PdoStatement(
                string.Create(CultureInfo.InvariantCulture, $"0x{pdo.MappingIndex:X4}:{entry.SubIndex:X2}"),
                entry.Target is { } target ? string.Create(CultureInfo.InvariantCulture, $"0x{target.Index:X4}{target.SubIndex:X2}{target.BitLength:X2}{reading}") : entry.Raw);
        }
    }

    // How the bits become a value, not the data type itself: BOOLEAN and UNSIGNED8 are read alike in one bit. What the
    // parameter of an XDC says about scaling is left out, since no DCF can say it.
    private static string ReadingOf(DeviceDocument document, PdoSignal signal, PdoMappingEntry target)
    {
        string? type = signal.Kind switch
        {
            PdoValueKind.Unsigned => "UNSIGNED",
            PdoValueKind.Signed => "INTEGER",
            PdoValueKind.Real => "REAL",
            _ => null,
        };
        if (type is null)
        {
            return string.Empty;
        }

        PdoScaling? scaling = signal.IsGap ? null : ProfileScaling.Of(document, target);
        string factor = scaling is { IsReadable: true }
            ? $" × {PdoScaling.Write(scaling.Multiplier)} {scaling.UnitIn("en")}".TrimEnd()
            : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $" {type}{signal.BitLength}{factor}");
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

    /// <summary>A DCF and an XDC that name the same device say different things about it.</summary>
    Variants,
}

/// <summary>A device that takes part in a conflict.</summary>
/// <param name="Node">The device.</param>
/// <param name="Sent">The CAN-ID and its parameter; <see langword="null"/> for a node-ID.</param>
public sealed record NetworkPlace(NetworkDevice Node, SentIdentifier? Sent)
{
    /// <summary>What this file says and at least one other variant of the device does not; <see langword="null"/> when there is nothing.</summary>
    public string? Difference { get; init; }

    /// <summary>The evidence against this file.</summary>
    public string? Detail(NetworkConflictKind kind) => kind switch
    {
        NetworkConflictKind.BitRate => Rate(Node),
        NetworkConflictKind.Variants => Difference,
        _ => Sent?.Location,
    };

    internal static string Rate(NetworkDevice node) => FormattableString.Invariant($"{node.BitRate} kbit/s");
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
        ? Text(sent)
        : Places[0].Node.NodeId.ToString(CultureInfo.InvariantCulture);

    internal static string Text(SentIdentifier sent) => "0x" + sent.Identifier.ToString(sent.IsExtended ? "X8" : "X3", CultureInfo.InvariantCulture);
}

/// <summary>
/// The configured devices that are taken for one network: the DCF and XDC files of a folder and all
/// its subfolders that have the same network number.
/// </summary>
/// <param name="NetNumber">The network number the files state; 0 when they state none.</param>
/// <param name="Nodes">The devices in the order of the scan: two or more, or one whose files contradict each other.</param>
/// <param name="Conflicts">What they must not share: node-IDs first, then CAN-IDs, both ascending; then the bit rates and the files that contradict each other.</param>
public sealed record FolderNetwork(ulong NetNumber, IReadOnlyList<NetworkDevice> Nodes, IReadOnlyList<NetworkConflict> Conflicts)
{
    /// <summary>All files of the network in the order of the scan, with those that count for no device of their own.</summary>
    public IReadOnlyList<NetworkDevice> Files { get; private init; } = Nodes;

    /// <summary>
    /// The first device whose files contradict each other; <see langword="null"/> when there is none. As long as
    /// nobody has said which of them counts, <see cref="Nodes"/> has one of them only by chance.
    /// </summary>
    public NetworkConflict? Unresolved => Conflicts.FirstOrDefault(c => c.Kind == NetworkConflictKind.Variants);

    /// <summary>The networks of two devices or more among <paramref name="results"/>, and those with a contradiction, by network number.</summary>
    /// <param name="results">The results of a folder run.</param>
    public static IReadOnlyList<FolderNetwork> Of(IEnumerable<FolderFileResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        return [.. results
            .Select(r => r.Node)
            .OfType<NetworkDevice>()
            .GroupBy(n => n.NetNumber)
            .OrderBy(g => g.Key)
            .Select(g => (NetNumber: g.Key, Files: g.ToArray(), Nodes: WithoutConversions([.. g]), Variants: VariantsAmong([.. g]).ToArray()))
            .Where(n => n.Nodes.Length > 1 || n.Variants.Length > 0)
            .Select(n => new FolderNetwork(n.NetNumber, n.Nodes, [.. ConflictsOf(n.Nodes), .. Rates(n.Files), .. n.Variants]) { Files = n.Files })];
    }

    // A DCF and the XDC it was converted to are one device, wherever the two lie: they have the same file
    // name, node-ID and node name. Two files of one format never are, so the format with more files stays.
    internal static NetworkDevice[] WithoutConversions(NetworkDevice[] nodes)
    {
        HashSet<NetworkDevice> kept = [.. SameDevice(nodes).SelectMany(files => files[0])];
        return [.. nodes.Where(kept.Contains)];
    }

    // The files that name one device, by format; first the format that stays.
    internal static IEnumerable<NetworkDevice[][]> SameDevice(NetworkDevice[] nodes)
        => nodes
            .GroupBy(n => (Path.GetFileNameWithoutExtension(n.File.FullPath), n.NodeId, n.NodeName))
            .Select(same => same.GroupBy(n => n.Format).OrderByDescending(g => g.Count()).Select(g => g.ToArray()).ToArray());

    // A file that was converted says the same as the other one. One that does not is still no second
    // device, but nobody can tell which of the two the machine has.
    private static IEnumerable<NetworkConflict> VariantsAmong(NetworkDevice[] nodes)
    {
        foreach (NetworkDevice[][] files in SameDevice(nodes).Where(f => f.Length > 1))
        {
            NetworkDevice[] others = [.. files[1].Where(other => !files[0].Any(n => SaysTheSame(n, other)))];
            if (others.Length > 0)
            {
                NetworkDevice[] all = [.. nodes.Where(n => files[0].Contains(n) || others.Contains(n))];
                yield return new NetworkConflict(NetworkConflictKind.Variants, [.. all.Select(n => new NetworkPlace(n, null) { Difference = DifferenceOf(n, all) })]);
            }
        }
    }

    // A file without a bit rate says nothing about it. With its parameter, as two PDOs that swap their CAN-IDs
    // are no longer the same.
    private static bool SaysTheSame(NetworkDevice first, NetworkDevice second)
        => (first.BitRate is null || second.BitRate is null || first.BitRate == second.BitRate)
            && first.Sent.ToHashSet().SetEquals(second.Sent)
            && first.Pdos.ToHashSet().SetEquals(second.Pdos);

    private static string? DifferenceOf(NetworkDevice node, NetworkDevice[] all)
    {
        const int Named = 5;
        NetworkDevice[] others = [.. all.Where(n => !ReferenceEquals(n, node))];
        string[] own =
        [
            .. node.Sent.Where(s => others.Any(o => !o.Sent.Contains(s))).Select(s => $"{NetworkConflict.Text(s)} ({s.Location})"),
            .. node.Pdos.Where(p => others.Any(o => !o.Pdos.Contains(p))).Select(p => $"{p.Value} ({p.Location})"),
        ];
        List<string> parts = [.. own.Take(Named)];
        if (own.Length > Named)
        {
            parts.Add("…");
        }

        if (node.BitRate is { } rate && others.Any(o => o.BitRate is { } other && other != rate))
        {
            parts.Insert(0, NetworkPlace.Rate(node));
        }

        return parts.Count > 0 ? string.Join(", ", parts) : null;
    }

    // Of a device only the files that count are asked, but one that states no rate must not hide what the
    // same device says in the other format.
    private static IEnumerable<NetworkConflict> Rates(NetworkDevice[] files)
    {
        HashSet<NetworkDevice> asked = [.. SameDevice(files).SelectMany(formats => formats[0].All(n => n.BitRate.HasValue)
            ? formats[0]
            : [.. formats[0], .. formats.Skip(1).SelectMany(f => f).Where(other => !formats[0].Any(n => n.BitRate == other.BitRate))])];
        NetworkDevice[] known = [.. files.Where(n => n.BitRate.HasValue && asked.Contains(n))];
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
                .Select(g => new NetworkConflict(NetworkConflictKind.Identifier, [.. g])));
}

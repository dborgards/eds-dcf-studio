using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Reports;

public sealed record NetworkAssignment(ulong Network, byte NodeId, FolderFile File, Assignment Entry)
{
    internal bool Sends => Entry is { Status: Assessment.Active, Identifier: not null }
        && Entry.Direction.Contains("TX", StringComparison.Ordinal);

    internal (ulong, bool, uint?) Key => (Network, Entry.Extended, Entry.Identifier);
}

public sealed class NetworkAllocation
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public IReadOnlyList<NetworkAssignment> Rows { get; }
    /// <summary>Whether devices may be missing: the scan was stopped, or a file could not be read.</summary>
    public bool IsPartialScan { get; }

    /// <summary>The files that describe one device in two formats and assign its identifiers differently, by path.</summary>
    public IReadOnlyList<FolderFile> ContradictoryFiles { get; }

    /// <summary>Whether the table cannot be relied on as a whole, for either reason.</summary>
    public bool Incomplete => IsPartialScan || ContradictoryFiles.Count > 0;

    public NetworkAllocation(IEnumerable<FolderFileResult> results, bool incomplete)
    {
        IsPartialScan = incomplete;
        var devices = results.Where(r => r.Node is not null).ToDictionary(r => r.Node!, r => r.Assignments);
        List<FolderFile> contradictory = [];
        Candidate[] rows = [.. devices.Keys.GroupBy(n => n.NetNumber)
            .SelectMany(group => FolderNetwork.SameDevice([.. group]))
            .SelectMany(files => RowsOf(files, devices, contradictory))
            .OrderBy(c => c.Row.Network).ThenBy(c => c.Row.Entry.Extended).ThenBy(c => c.Row.Entry.Identifier ?? uint.MaxValue)
            .ThenBy(c => c.Row.NodeId).ThenBy(c => c.Row.File.RelativePath, StringComparer.Ordinal).ThenBy(c => c.Row.Entry.Index)];
        ILookup<(ulong, bool, uint?), Candidate> senders = rows.Where(c => c.Row.Sends).ToLookup(c => c.Row.Key);
        Rows = [.. rows.Where(c => c.IsShown).Select(c => Judged(c, [.. senders[c.Row.Key]]))];
        ContradictoryFiles = [.. contradictory.OrderBy(f => f.RelativePath, StringComparer.Ordinal)];
    }

    // A row stands for what the other files of its device say as well, so a conflict within one of them is
    // one of the row, too.
    private static NetworkAssignment Judged(Candidate candidate, Candidate[] senders)
    {
        if (candidate.Row.Sends && senders.Where(candidate.SaysTheSameAs).Any(c => senders.Any(c.CompetesWith)))
        {
            return candidate.As(Assessment.Conflict);
        }

        return candidate.IsDisputed && candidate.Row.Entry.Status == Assessment.Active ? candidate.As(Assessment.Unresolved) : candidate.Row;
    }

    // The files of one device, by format. Where all say the same, one format is enough. Where they do not,
    // nobody can tell which of them the machine has, so what only some of them say comes from each.
    private static IEnumerable<Candidate> RowsOf(
        NetworkDevice[][] files, Dictionary<NetworkDevice, IReadOnlyList<Assignment>> assignments, List<FolderFile> contradictory)
    {
        NetworkDevice[] kept = files[0];
        NetworkDevice[] others = [.. files.Skip(1).SelectMany(f => f).Where(o => !kept.Any(k => Said(k).SetEquals(Said(o))))];
        if (others.Length > 0)
        {
            contradictory.AddRange(kept.Concat(others).Select(n => n.File));
        }

        HashSet<Assignment>[] saidByKept = [.. kept.Select(Said)], saidByOthers = [.. others.Select(Said)];
        return [.. kept.SelectMany(n => RowsIn(n, saidByOthers)), .. others.SelectMany(n => RowsIn(n, saidByKept)).Select(c => c with { IsShown = c.IsDisputed })];

        HashSet<Assignment> Said(NetworkDevice node) => [.. assignments[node].Select(Statement)];

        IEnumerable<Candidate> RowsIn(NetworkDevice node, HashSet<Assignment>[] versions)
            => assignments[node].Select(entry => CandidateOf(files, node, entry, versions));
    }

    private static Candidate CandidateOf(NetworkDevice[][] device, NetworkDevice node, Assignment entry, HashSet<Assignment>[] versions)
    {
        Assignment statement = Statement(entry);
        return new Candidate(new NetworkAssignment(node.NetNumber, node.NodeId, node.File, entry), device, node.Format, versions.Any(v => !v.Contains(statement)));
    }

    // The spelling does not count: a conversion may write the same number in another way.
    private static Assignment Statement(Assignment entry) => entry with { Raw = null };

    // A row with the device it belongs to.
    private sealed record Candidate(NetworkAssignment Row, NetworkDevice[][] Device, DeviceDescriptionFormat Format, bool IsDisputed)
    {
        // Not where another file of the device says the same and has the row.
        public bool IsShown { get; init; } = true;

        public bool SaysTheSameAs(Candidate other) => Device == other.Device && Statement(Row.Entry) == Statement(other.Row.Entry);

        // What one device says in another format is an alternative and no second sender.
        public bool CompetesWith(Candidate other) => !ReferenceEquals(this, other) && (Device != other.Device || Format == other.Format);

        public NetworkAssignment As(Assessment status) => Row with { Entry = Row.Entry with { Status = status } };
    }

    private static ReportTable Table(IEnumerable<NetworkAssignment> rows) => new("CAN-ID allocation",
        ["Network", "Node", "File", "CAN-ID", "Bits", "Type", "I/O", "Object", "COB-ID", "State"],
        rows.Select(r => new[] { r.Network.ToString(CultureInfo.InvariantCulture), r.NodeId.ToString(CultureInfo.InvariantCulture),
            r.File.RelativePath, r.Entry.CanId, r.Entry.Extended ? "29" : "11", r.Entry.Service, r.Entry.Direction,
            r.Entry.Address, r.Entry.Raw ?? "—", r.Entry.Status.ToString() }));

    public ReportDocument Document() => ReportDocument.OfTables("Network CAN-ID allocation",
        [
            ("Scope", IsPartialScan ? "Incomplete scan" : "Configured devices in the scanned folder"),
            .. ContradictoryFiles.Count == 0 ? Array.Empty<(string, string)>()
                : [("Contradictory descriptions of one device", string.Join(", ", ContradictoryFiles.Select(f => f.RelativePath)))],
        ], [Table(Rows)], "No assignments");

    public string Render(ReportFormat format)
    {
        if (format == ReportFormat.Json)
        {
            return JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                incomplete = Incomplete,
                contradictoryFiles = ContradictoryFiles.Select(f => f.RelativePath),
                assignments = Rows.Select(r => new
                {
                    network = r.Network.ToString(CultureInfo.InvariantCulture),
                    r.NodeId,
                    file = r.File.RelativePath,
                    r.Entry,
                }),
            }, Options);
        }

        if (format != ReportFormat.Csv)
        {
            throw new ArgumentOutOfRangeException(nameof(format));
        }

        var table = Table(Rows);
        return "\uFEFF" + string.Concat(table.Rows.Prepend([.. table.Heads])
            .Select(row => ObjectRowFormat.Csv(row.Select(SpreadsheetText.Of)) + "\r\n"));
    }
}

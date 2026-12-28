using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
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
    public bool Incomplete { get; }

    public NetworkAllocation(IEnumerable<FolderFileResult> results, bool incomplete)
    {
        Incomplete = incomplete;
        var devices = results.Where(r => r.Node is not null).ToDictionary(r => r.Node!, r => r.Assignments);
        var rows = devices.Keys.GroupBy(n => n.NetNumber)
            .SelectMany(group => FolderNetwork.WithoutConversions([.. group]))
            .SelectMany(node => devices[node].Select(entry => new NetworkAssignment(node.NetNumber, node.NodeId, node.File, entry)))
            .OrderBy(row => row.Network).ThenBy(row => row.Entry.Extended).ThenBy(row => row.Entry.Identifier ?? uint.MaxValue)
            .ThenBy(row => row.NodeId).ThenBy(row => row.File.RelativePath, StringComparer.Ordinal).ThenBy(row => row.Entry.Index)
            .ToArray();
        var conflicts = rows.Where(r => r.Sends).GroupBy(r => r.Key).Where(g => g.Skip(1).Any()).Select(g => g.Key).ToHashSet();
        Rows = [.. rows.Select(r => r.Sends && conflicts.Contains(r.Key)
            ? r with { Entry = r.Entry with { Status = Assessment.Conflict } } : r)];
    }

    private static ReportTable Table(IEnumerable<NetworkAssignment> rows) => new("CAN-ID allocation",
        ["Network", "Node", "File", "CAN-ID", "Bits", "Type", "I/O", "Object", "COB-ID", "State"],
        rows.Select(r => new[] { r.Network.ToString(CultureInfo.InvariantCulture), r.NodeId.ToString(CultureInfo.InvariantCulture),
            r.File.RelativePath, r.Entry.CanId, r.Entry.Extended ? "29" : "11", r.Entry.Service, r.Entry.Direction,
            r.Entry.Address, r.Entry.Raw ?? "—", r.Entry.Status.ToString() }));

    public ReportDocument Document() => ReportDocument.OfTables("Network CAN-ID allocation",
        [("Scope", Incomplete ? "Incomplete scan" : "Configured devices in the scanned folder")], [Table(Rows)], "No assignments");

    public string Render(ReportFormat format)
    {
        if (format == ReportFormat.Json)
        {
            return JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                incomplete = Incomplete,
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

        static string Safe(string value) => value.TrimStart() is ['=' or '+' or '-' or '@', ..] ? "'" + value : value;
        var table = Table(Rows);
        return "\uFEFF" + string.Concat(table.Rows.Prepend([.. table.Heads])
            .Select(row => ObjectRowFormat.Csv(row.Select(Safe)) + "\r\n"));
    }
}

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

public sealed partial class FolderSummaryViewModel
{
    [ObservableProperty]
    public partial bool HasAssignments { get; private set; }

    public NetworkAllocationViewModel InspectNetwork()
        => new(new NetworkAllocation(_all.Select(r => r.Result),
            State == FolderRunState.Cancelled || _skippedFolders != 0 || Totals.UnreadableFiles != 0 ||
            _all.Any(r => !r.Result.IsExcluded && r.Result.Format.IsConfiguration() && r.Result.Node is null)), _localizer);
}

public sealed partial class MainWindowViewModel
{
    public async Task LocateAssignmentAsync(NetworkAssignment row)
    {
        if (!await OpenFileAsync(row.File.FullPath) || ActiveDocument is not { } tab || !IsAt(tab, row.File.FullPath))
        {
            return;
        }

        if (!tab.GoTo(row.Entry.Index, row.Entry.SubIndex) && row.Entry.SubIndex is not null)
        {
            tab.GoTo(row.Entry.Index, null);
        }
    }

    public async Task ExportAllocationAsync(NetworkAllocation allocation)
    {
        ReportFormat[] formats = [ReportFormat.Csv, ReportFormat.Json, ReportFormat.Pdf];
        if (FolderSummary is { } summary &&
            await _filePicker.PickReportLocationAsync(summary.FolderName + "-can-ids", formats) is { } path)
        {
            await WriteReportAsync(path, formats, "Status_ReportFormatUnknown", () => allocation,
                (r, format) => r.Render(format), r => r.Document(), r => r.Rows.Count, summary.IsScannedFile);
        }
    }
}

public sealed record NetworkLine(NetworkAssignment Row, string State)
{
    public bool Conflict => Row.Entry.Status == Assessment.Conflict;
    public string Format => Row.Entry.Extended ? "29" : "11";
    public string Node => FormattableString.Invariant($"{Row.Network} / {Row.NodeId}");
    public override string ToString() => SpokenText.Join(Node, Row.File.RelativePath, Row.Entry.CanId, Format,
        Row.Entry.Direction, Row.Entry.Service, Row.Entry.Address, Row.Entry.Raw, State);
}

public sealed partial class NetworkAllocationViewModel : ObservableObject
{
    private readonly NetworkLine[] _all;
    public NetworkAllocation Allocation { get; }

    /// <summary>Which files describe one device differently; empty when none do.</summary>
    public string ContradictionText { get; }

    public string[] Formats { get; }
    public string[] Networks { get; }

    [ObservableProperty]
    public partial string? Filter { get; set; }
    [ObservableProperty]
    public partial int FormatIndex { get; set; }
    [ObservableProperty]
    public partial int NetworkIndex { get; set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Empty))]
    public partial NetworkLine[] Rows { get; private set; } = [];
    [ObservableProperty]
    public partial IdBand[] Bands { get; private set; } = [];

    public bool Empty => Rows.Length == 0;

    public NetworkAllocationViewModel(NetworkAllocation allocation, ILocalizer localizer)
    {
        Allocation = allocation;
        ContradictionText = allocation.ContradictoryFiles.Count == 0 ? string.Empty
            : localizer.Format("Network_Contradictory", string.Join(", ", allocation.ContradictoryFiles.Select(f => f.RelativePath)));
        Formats = [localizer["Inspect_All"], "11 bit", "29 bit"];
        Networks = [localizer["Inspect_All"], .. allocation.Rows.Select(r => r.Network).Distinct()
            .Select(n => n.ToString(CultureInfo.InvariantCulture))];
        _all = [.. allocation.Rows.Select(r => new NetworkLine(r, localizer["Inspect_" + r.Entry.Status]))];
        Refresh();
    }

    partial void OnFilterChanged(string? value) => Refresh();
    partial void OnFormatIndexChanged(int value) => Refresh();
    partial void OnNetworkIndexChanged(int value) => Refresh();

    private void Refresh()
    {
        var query = Filter?.Trim();
        IEnumerable<NetworkLine> matches = _all;
        if (NetworkIndex > 0)
        {
            string network = Networks[NetworkIndex];
            matches = matches.Where(r => r.Row.Network.ToString(CultureInfo.InvariantCulture) == network);
        }

        if (FormatIndex > 0)
        {
            matches = matches.Where(r => r.Row.Entry.Extended == (FormatIndex == 2));
        }

        if (!string.IsNullOrEmpty(query))
        {
            matches = matches.Where(r => r.ToString().Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        Rows = [.. matches];
        var active = Rows.Where(r => r.Row.Entry.Status is Assessment.Active or Assessment.Conflict).ToArray();
        Bands = [.. active.GroupBy(r => (r.Row.Entry.Extended, Start: r.Row.Entry.Extended
                ? r.Row.Entry.Identifier!.Value : r.Row.Entry.Identifier!.Value & ~127u))
            .OrderBy(g => g.Key).Select(g => new IdBand(g.Key.Extended ? $"0x{g.Key.Start:X8}" : $"0x{g.Key.Start:X3} – 0x{g.Key.Start + 127:X3}",
                g.Select(r => r.Row.Entry.Identifier).Distinct().Count(), g.Key.Extended ? 1 : 128,
                g.Any(r => r.Conflict), g.Key.Start, g.Key.Extended))];
    }
}

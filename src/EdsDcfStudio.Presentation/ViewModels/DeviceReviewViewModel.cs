using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

public sealed partial class MainWindowViewModel
{
    public DeviceReviewViewModel? InspectDevice()
    {
        if (!CanWorkOnDocument || ActiveDocument is not { } tab || !tab.CommitEditing())
        {
            return null;
        }

        var when = _time.GetUtcNow();
        var validation = tab.CreateReport(_about.Version, when);
        var english = new Localizer(CultureInfo.GetCultureInfo("en"));
        TargetMatrix? targets = tab.CanCheckTargets
            ? TargetMatrix.Create(tab.Document, tab.HasUnsavedChanges, _about.Version, when,
                f => english.Format("Target_" + f.Code, f.Detail)) : null;
        var review = new DeviceReview(tab.Document, validation, tab.HasUnsavedChanges, targets,
            finding => english.FindRuleText(finding.Code)?.Action);
        return new DeviceReviewViewModel(review, tab, _localizer);
    }

    public async Task ExportReviewAsync(DeviceReviewViewModel view, ReviewExport kind)
    {
        ArgumentNullException.ThrowIfNull(view);
        IReadOnlyList<ReportFormat> formats = kind switch
        {
            ReviewExport.Identifiers => [ReportFormat.Csv, ReportFormat.Json, ReportFormat.Pdf],
            ReviewExport.Archive => [ReportFormat.Json],
            _ => [ReportFormat.Pdf, ReportFormat.Html, ReportFormat.Markdown],
        };
        string name = Path.GetFileNameWithoutExtension(view.Title) + "-" + kind.ToString().ToLowerInvariant();
        if (await _filePicker.PickReportLocationAsync(name, formats) is { } path)
        {
            await WriteReportAsync(path, formats, "Status_ReportFormatUnknown", () => view.Review,
                (r, format) => r.Render(kind, format), r => r.Document(kind), r => r.Analysis.Assignments.Count);
        }
    }
}

public sealed record ReviewLine(ushort Index, byte? SubIndex, string First, string Second, string Third, string Fourth, string State, bool Alert)
{
    public override string ToString() => SpokenText.Join(First, Second, Third, Fourth, State);
}

public sealed record IdBand(string Label, int Used, int Capacity, bool Conflict, uint Start, bool Extended)
{
    public bool Contains(uint? identifier) => identifier >= Start && identifier < Start + Capacity;
    public string Occupancy => FormattableString.Invariant($"{Used} / {Capacity}");
    public override string ToString() => Label + " · " + Occupancy + (Conflict ? " !" : "");
}

public sealed partial class DeviceReviewViewModel : ObservableObject
{
    private readonly DocumentViewModel _tab;
    private readonly ILocalizer _localizer;
    private IdBand? _band;

    public DeviceReview Review { get; }
    public string Title => _tab.Title;
    public ReviewLine[] Identity { get; }
    public ReviewLine[] Pdos { get; }
    public IdBand[] Bands { get; }
    public string[] Formats { get; }

    [ObservableProperty]
    public partial string? Filter { get; set; }

    [ObservableProperty]
    public partial int FormatIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Empty))]
    public partial ReviewLine[] Assignments { get; private set; } = [];

    public bool Empty => Assignments.Length == 0;

    public DeviceReviewViewModel(DeviceReview review, DocumentViewModel tab, ILocalizer localizer)
    {
        Review = review;
        _tab = tab;
        _source = tab.Document;
        _point = tab.History.Snapshot();
        Choices = tab.IsReview || !tab.History.IsEditable ? [] : [.. Preview(_source, review.Analysis, localizer)];
        foreach (var choice in Choices)
        {
            choice.PropertyChanged += (_, _) => OnPropertyChanged(nameof(HasSelection));
        }

        _localizer = localizer;
        Formats = [localizer["Inspect_All"], "11 bit", "29 bit"];
        Identity = [.. review.Analysis.Identity.Select(i => new ReviewLine(0x1018, i.SubIndex, i.Key,
            i.Header is { } n ? $"0x{n:X8}" : "—", i.Address, i.Raw ?? "—", State(i.Status), i.Status == Assessment.Mismatch))];
        Pdos = [.. review.Analysis.Pdos.Select(p => new ReviewLine(p.Index, null, p.Name, $"0x{p.Index:X4}",
            $"{p.Pdo.MappedCount} · {p.Pdo.UsedBits} · {p.Remaining} · {p.Percent:0.##}% · {p.Findings}", p.Pdo.CobId?.Raw ?? "—",
            State(p.Status), p.Status == Assessment.Invalid || p.Findings > 0))];
        var active = review.Analysis.Assignments.Where(a => a.Status is Assessment.Active or Assessment.Conflict).ToArray();
        Bands = [.. Enumerable.Range(0, 16).Select(i =>
        {
            uint start = (uint)i * 128;
            var rows = active.Where(a => !a.Extended && a.Identifier >= start && a.Identifier < start + 128).ToArray();
            return new IdBand($"0x{start:X3} – 0x{start + 127:X3}", rows.Select(r => r.Identifier).Distinct().Count(), 128,
                rows.Any(a => a.Status == Assessment.Conflict), start, false);
        }), .. active.Where(a => a.Extended).GroupBy(a => a.Identifier!.Value)
            .Select(g => new IdBand($"0x{g.Key:X8}", 1, 1, g.Any(a => a.Status == Assessment.Conflict), g.Key, true))];
        Refresh();
    }

    private string State(Assessment state) => _localizer["Inspect_" + state];

    partial void OnFilterChanged(string? value) => Refresh();

    partial void OnFormatIndexChanged(int value)
    {
        _band = null;
        OnPropertyChanged(nameof(SelectedBand));
        Refresh();
    }

    public void SelectBand(IdBand? band)
    {
        FormatIndex = band is null ? 0 : band.Extended ? 2 : 1;
        Filter = null;
        _band = band;
        Refresh();
        OnPropertyChanged(nameof(SelectedBand));
    }

    public string SelectedBand => _band?.Label ?? string.Empty;

    private void Refresh()
    {
        var query = Review.Analysis.Assignments.AsEnumerable();
        if (FormatIndex != 0)
        {
            query = query.Where(a => a.Extended == (FormatIndex == 2));
        }

        if (_band is { } band)
        {
            query = query.Where(a => band.Contains(a.Identifier));
        }

        Assignments = [.. query.Select(a => new ReviewLine(a.Index, a.SubIndex, a.CanId, a.Service + " · " + a.Direction,
                a.Address, a.Raw ?? "—", State(a.Status), a.Status is Assessment.Invalid or Assessment.Conflict))
            .Where(r => string.IsNullOrWhiteSpace(Filter) || r.ToString().Contains(Filter.Trim(), StringComparison.OrdinalIgnoreCase))];
    }

    public void Locate(ReviewLine row)
    {
        if (!_tab.GoTo(row.Index, row.SubIndex))
        {
            _tab.GoTo(row.Index, null);
        }
    }
}

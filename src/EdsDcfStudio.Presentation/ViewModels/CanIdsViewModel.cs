using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>A range of 128 standard identifiers, or a single extended one, and how much of it is used.</summary>
public sealed record IdBand(string Label, int Used, int Capacity, bool Conflict, uint Start, bool Extended)
{
    /// <summary>Whether an identifier lies in the range.</summary>
    public bool Contains(uint? identifier) => identifier >= Start && identifier < Start + Capacity;

    /// <summary>The first identifier of the range, for where there is no room for both ends.</summary>
    public string ShortLabel => Extended ? Label : FormattableString.Invariant($"0x{Start:X3}");

    /// <summary>The used and the possible identifiers: <c>3 / 128</c>.</summary>
    public string Occupancy => FormattableString.Invariant($"{Used} / {Capacity}");

    /// <summary>What a screen reader says for the range.</summary>
    public override string ToString() => Label + " · " + Occupancy + (Conflict ? " !" : "");
}

/// <summary>An identifier the device uses and the object that sets it.</summary>
public sealed class CanIdRow
{
    internal CanIdRow(Assignment assignment, string name, string state)
    {
        (Assignment, Name, State) = (assignment, name, state);
    }

    internal Assignment Assignment { get; }

    /// <summary>The identifier, e.g. <c>0x181</c>; a dash when it has none.</summary>
    public string CanId => Assignment.CanId;

    /// <summary>The service and its direction, e.g. <c>TPDO · TX</c>.</summary>
    public string Service => Assignment.Service + " · " + Assignment.Direction;

    /// <summary>Where the identifier is set.</summary>
    public string Address => Assignment.Address;

    /// <summary>The name of the object.</summary>
    public string Name { get; }

    /// <summary>The value as the file writes it.</summary>
    public string Raw => Assignment.Raw ?? "—";

    /// <summary>What is known about the use, in words.</summary>
    public string State { get; }

    /// <summary>Whether something is wrong with it.</summary>
    public bool Alert => Assignment.Status is Assessment.Invalid or Assessment.Conflict;

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join(CanId, Service, Address, Name, Raw, State);
}

/// <summary>
/// The CAN identifiers the device uses, by identifier, with a map of the ranges that also narrows the
/// list. Built when the view is first shown and read again after every change.
/// </summary>
public sealed partial class CanIdsViewModel : ObservableObject
{
    private const uint BandSize = 128;

    private readonly DocumentViewModel _tab;
    private readonly ILocalizer _localizer;
    private IReadOnlyList<Assignment> _all = [];
    private (ushort Index, byte? SubIndex)? _selected;
    private IdBand? _band;

    // The selection of the document is being shown; that is not a choice of the user's.
    private bool _marking;

    internal CanIdsViewModel(DocumentViewModel tab, ILocalizer localizer) => (_tab, _localizer) = (tab, localizer);

    /// <summary>All identifiers, the standard or the extended ones.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Formats { get; private set; } = [];

    /// <summary>Which of <see cref="Formats"/> shows.</summary>
    [ObservableProperty]
    public partial int FormatIndex { get; set; }

    /// <summary>Narrows the list to rows that contain the text.</summary>
    [ObservableProperty]
    public partial string? Filter { get; set; }

    /// <summary>The ranges: all of the standard identifiers, and each extended identifier in use.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<IdBand> Bands { get; private set; } = [];

    /// <summary>The identifiers that pass the filter.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial IReadOnlyList<CanIdRow> Rows { get; private set; } = [];

    /// <summary>The chosen row; choosing one selects its object in the document.</summary>
    [ObservableProperty]
    public partial CanIdRow? SelectedRow { get; set; }

    /// <summary>Whether no identifier passes the filter.</summary>
    public bool IsEmpty => Rows.Count == 0;

    /// <summary>The range the list is narrowed to; empty when it is not.</summary>
    public string SelectedBand => _band?.Label ?? string.Empty;

    /// <summary>Whether the list is narrowed.</summary>
    public bool IsNarrowed => _band is not null || FormatIndex != 0 || !string.IsNullOrWhiteSpace(Filter);

    /// <summary>Reads the document again.</summary>
    internal void Reload()
    {
        _all = DeviceAnalysis.AssignmentsOf(_tab.Document);
        Assignment[] active = [.. _all.Where(a => a.Status is Assessment.Active or Assessment.Conflict)];
        Bands =
        [
            .. Enumerable.Range(0, 16).Select(i => StandardBand((uint)i * BandSize, active)),
            .. active.Where(a => a.Extended).GroupBy(a => a.Identifier!.Value)
                .Select(g => new IdBand($"0x{g.Key:X8}", 1, 1, g.Any(a => a.Status == Assessment.Conflict), g.Key, true)),
        ];
        Relocalize();
    }

    /// <summary>Writes the rows again, for instance in another language.</summary>
    internal void Relocalize()
    {
        int format = FormatIndex;
        Formats = [_localizer["Inspect_All"], "11 bit", "29 bit"];
        FormatIndex = format;
        Refresh();
    }

    /// <summary>Marks the object or sub-object that is selected in the document.</summary>
    internal void Select(ushort? index, byte? subIndex)
    {
        _selected = index is { } i ? (i, subIndex) : null;
        MarkSelected();
    }

    /// <summary>Narrows the list to a range.</summary>
    /// <param name="band">The range.</param>
    [RelayCommand]
    private void SelectBand(IdBand band)
    {
        FormatIndex = band.Extended ? 2 : 1;
        Filter = null;
        _band = band;
        Refresh();
    }

    /// <summary>Shows all identifiers again.</summary>
    [RelayCommand(CanExecute = nameof(IsNarrowed))]
    private void Clear()
    {
        _band = null;
        FormatIndex = 0;
        Filter = null;
        Refresh();
    }

    partial void OnFilterChanged(string? value) => Refresh();

    partial void OnFormatIndexChanged(int value)
    {
        _band = null;
        Refresh();
    }

    partial void OnSelectedRowChanged(CanIdRow? value)
    {
        if (!_marking && value is not null)
        {
            _ = _tab.GoTo(value.Assignment.Index, value.Assignment.SubIndex) || _tab.GoTo(value.Assignment.Index, null);
        }
    }

    private static IdBand StandardBand(uint start, IEnumerable<Assignment> active)
    {
        Assignment[] rows = [.. active.Where(a => !a.Extended && a.Identifier >= start && a.Identifier < start + BandSize)];
        return new IdBand(
            $"0x{start:X3} – 0x{start + BandSize - 1:X3}",
            rows.Select(r => r.Identifier).Distinct().Count(),
            (int)BandSize,
            rows.Any(a => a.Status == Assessment.Conflict),
            start,
            false);
    }

    private void Refresh()
    {
        string text = Filter?.Trim() ?? string.Empty;
        _marking = true;
        Rows = [.. _all
            .Where(a => FormatIndex <= 0 || a.Extended == (FormatIndex == 2))
            .Where(a => _band?.Contains(a.Identifier) != false)
            .Select(a => new CanIdRow(a, ((INodeIdHost)_tab).NameOf(a.Index, a.SubIndex) ?? string.Empty, _localizer["Inspect_" + a.Status]))
            .Where(r => r.ToString().Contains(text, StringComparison.OrdinalIgnoreCase))];
        _marking = false;
        MarkSelected();
        OnPropertyChanged(nameof(SelectedBand));
        OnPropertyChanged(nameof(IsNarrowed));
        ClearCommand.NotifyCanExecuteChanged();
    }

    private void MarkSelected()
    {
        _marking = true;
        SelectedRow = Rows.FirstOrDefault(r => (r.Assignment.Index, r.Assignment.SubIndex) == _selected);
        _marking = false;
    }
}

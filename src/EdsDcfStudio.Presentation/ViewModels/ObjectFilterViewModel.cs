using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>One value a filter can be narrowed to, e.g. the access type <c>rww</c>.</summary>
public sealed partial class FilterOptionViewModel : ObservableObject
{
    public FilterOptionViewModel(string key, string label)
    {
        Key = key;
        Label = label;
    }

    /// <summary>What the option stands for: a protocol term, or the name of an area.</summary>
    public string Key { get; }

    /// <summary>The text on the option. Protocol terms are shown as they are.</summary>
    [ObservableProperty]
    public partial string Label { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>
/// Narrows the object dictionary by attribute. Options of one group widen each other (<c>ro</c> or
/// <c>const</c>); the groups narrow each other (that access type and that area). Only values that
/// occur in the document are offered.
/// </summary>
public sealed partial class ObjectFilterViewModel : ObservableObject
{
    private static readonly string[] AccessOrder = ["ro", "wo", "rw", "rwr", "rww", "const"];

    // Set while Clear takes back several choices, so that it reports one change.
    private bool _suspended;

    private readonly IReadOnlyCollection<ObjectEntryViewModel> _entries;

    /// <summary>Creates the filter for the given entries — objects and sub-objects alike.</summary>
    public ObjectFilterViewModel(IReadOnlyCollection<ObjectEntryViewModel> entries, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(localizer);

        _entries = entries;
        AccessTypes = Options(entries
            .Select(e => e.Access)
            .Where(a => a.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(a => Array.IndexOf(AccessOrder, a) is var i and >= 0 ? i : int.MaxValue)
            .ThenBy(a => a, StringComparer.Ordinal));
        ObjectTypes = Options(entries
            .Select(e => e.ObjectType)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(t => t, StringComparer.Ordinal));
        Areas = Options(entries
            .Select(e => e.Area)
            .Distinct()
            .Order()
            .Select(a => a.ToString()));
        OffersPdoMapping = entries.Any(e => e.PdoMapping);
        OffersConfiguredValue = entries.Any(e => e.HasConfiguredValue);

        Relocalize(localizer);
    }

    /// <summary>Raised when the filter matches other entries than before.</summary>
    public event EventHandler? Changed;

    /// <summary><c>ro</c>, <c>rw</c>, … as far as the document uses them.</summary>
    public IReadOnlyList<FilterOptionViewModel> AccessTypes { get; }

    /// <summary><c>VAR</c>, <c>ARRAY</c>, … as far as the document uses them.</summary>
    public IReadOnlyList<FilterOptionViewModel> ObjectTypes { get; }

    /// <summary>The areas of the object dictionary that hold objects.</summary>
    public IReadOnlyList<FilterOptionViewModel> Areas { get; }

    /// <summary>Whether any entry can be mapped into a PDO; without one the choice is not offered.</summary>
    public bool OffersPdoMapping { get; }

    /// <summary>Whether any entry has a configured value; only DCF and XDC files do.</summary>
    public bool OffersConfiguredValue { get; }

    /// <summary>Keeps only the entries that can be mapped into a PDO.</summary>
    [ObservableProperty]
    public partial bool PdoMappableOnly { get; set; }

    /// <summary>Keeps only the entries a DCF or XDC file configures a value for.</summary>
    [ObservableProperty]
    public partial bool ConfiguredOnly { get; set; }

    /// <summary>
    /// Whether the choice "only entries with findings" is offered: there are findings on entries,
    /// or the choice is made and must stay in reach to be taken back.
    /// </summary>
    [ObservableProperty]
    public partial bool OffersFindings { get; private set; }

    /// <summary>Keeps only the entries with findings; for an object, those whose sub-objects have findings too.</summary>
    [ObservableProperty]
    public partial bool FindingsOnly { get; set; }

    /// <summary>How many choices are made; shown on the button that opens the filter.</summary>
    public int ActiveCount
        => AccessTypes.Count(o => o.IsSelected)
            + ObjectTypes.Count(o => o.IsSelected)
            + Areas.Count(o => o.IsSelected)
            + (PdoMappableOnly ? 1 : 0)
            + (ConfiguredOnly ? 1 : 0)
            + (FindingsOnly ? 1 : 0);

    public bool IsActive => ActiveCount > 0;

    /// <summary>Whether the entry passes every group of the filter.</summary>
    public bool Matches(ObjectEntryViewModel entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return PassesGroups(entry) && PassesSwitches(entry);
    }

    // The groups: within one, any selected option is enough; none selected lets everything pass.
    private bool PassesGroups(ObjectEntryViewModel entry)
        => Passes(AccessTypes, entry.Access)
            && Passes(ObjectTypes, entry.ObjectType)
            && Passes(Areas, entry.AreaName);

    // The switches: each one that is on must hold for the entry.
    private bool PassesSwitches(ObjectEntryViewModel entry)
    {
        bool pdoMappable = !PdoMappableOnly || entry.PdoMapping;
        bool configured = !ConfiguredOnly || entry.HasConfiguredValue;
        bool findings = !FindingsOnly || entry.HasFindings;
        return pdoMappable && configured && findings;
    }

    /// <summary>Takes every choice back.</summary>
    [RelayCommand(CanExecute = nameof(IsActive))]
    private void Clear()
    {
        _suspended = true;
        foreach (FilterOptionViewModel option in AccessTypes.Concat(ObjectTypes).Concat(Areas))
        {
            option.IsSelected = false;
        }

        PdoMappableOnly = false;
        ConfiguredOnly = false;
        FindingsOnly = false;
        _suspended = false;
        OnChanged();
    }

    /// <summary>Renders the area names again after the language changed.</summary>
    internal void Relocalize(ILocalizer localizer)
    {
        foreach (FilterOptionViewModel area in Areas)
        {
            area.Label = localizer[$"Area_{area.Key}"];
        }
    }

    partial void OnPdoMappableOnlyChanged(bool value) => OnChanged();

    partial void OnConfiguredOnlyChanged(bool value) => OnChanged();

    partial void OnFindingsOnlyChanged(bool value)
    {
        UpdateFindings();
        OnChanged();
    }

    /// <summary>Takes note of whether the last validation left findings on any entry.</summary>
    internal void UpdateFindings()
        => OffersFindings = FindingsOnly || _entries.Any(e => e.HasFindings);

    private static bool Passes(IReadOnlyList<FilterOptionViewModel> group, string value)
    {
        bool any = false;
        foreach (FilterOptionViewModel option in group)
        {
            if (!option.IsSelected)
            {
                continue;
            }

            if (string.Equals(option.Key, value, StringComparison.Ordinal))
            {
                return true;
            }

            any = true;
        }

        return !any;
    }

    private IReadOnlyList<FilterOptionViewModel> Options(IEnumerable<string> keys)
    {
        FilterOptionViewModel[] options = [.. keys.Select(k => new FilterOptionViewModel(k, k))];
        foreach (FilterOptionViewModel option in options)
        {
            option.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(FilterOptionViewModel.IsSelected))
                {
                    OnChanged();
                }
            };
        }

        return options;
    }

    private void OnChanged()
    {
        if (_suspended)
        {
            return;
        }

        OnPropertyChanged(nameof(ActiveCount));
        OnPropertyChanged(nameof(IsActive));
        ClearCommand.NotifyCanExecuteChanged();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

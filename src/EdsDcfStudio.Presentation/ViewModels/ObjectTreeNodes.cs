using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>A node of the object dictionary tree: an area, an object or a sub-object.</summary>
public abstract partial class ObjectTreeNodeViewModel : ObservableObject
{
    /// <summary>The nodes below this one.</summary>
    public ObservableCollection<ObjectTreeNodeViewModel> Children { get; } = [];

    /// <summary>Whether the node shows its children.</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>
    /// The findings of severity error at this node: for an object its own and those of its
    /// sub-objects, for an area those of every object below it.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasErrors))]
    [NotifyPropertyChangedFor(nameof(HasFindings))]
    [NotifyPropertyChangedFor(nameof(HasOnlyWarnings))]
    public partial int ErrorCount { get; private set; }

    /// <summary>The findings that are not errors; counted like <see cref="ErrorCount"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWarnings))]
    [NotifyPropertyChangedFor(nameof(HasFindings))]
    [NotifyPropertyChangedFor(nameof(HasOnlyWarnings))]
    public partial int WarningCount { get; private set; }

    /// <summary>The counts as text ("1 errors, 2 warnings"), for a tooltip; empty without findings.</summary>
    [ObservableProperty]
    public partial string FindingsText { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> when at least one finding is an error.</summary>
    public bool HasErrors => ErrorCount > 0;

    /// <summary><see langword="true"/> when at least one finding is not an error.</summary>
    public bool HasWarnings => WarningCount > 0;

    /// <summary><see langword="true"/> when there is any finding.</summary>
    public bool HasFindings => ErrorCount + WarningCount > 0;

    /// <summary><see langword="true"/> when there are findings and none is an error; the mark is the warning's then.</summary>
    public bool HasOnlyWarnings => WarningCount > 0 && ErrorCount == 0;

    /// <summary>Takes the counts of the last validation and renders their text.</summary>
    internal void SetFindingCounts(int errors, int warnings, ILocalizer localizer)
    {
        ErrorCount = errors;
        WarningCount = warnings;
        RelocalizeFindings(localizer);
    }

    /// <summary>Renders <see cref="FindingsText"/> again, after the counts or the language changed.</summary>
    internal void RelocalizeFindings(ILocalizer localizer)
        => FindingsText = HasFindings ? localizer.Format("Issues_Summary", ErrorCount, WarningCount) : string.Empty;
}

/// <summary>Groups the objects of one <see cref="ObjectArea"/>.</summary>
public sealed partial class ObjectAreaViewModel : ObjectTreeNodeViewModel
{
    public ObjectAreaViewModel(ObjectArea area, string title)
    {
        Area = area;
        Title = title;
        IsExpanded = true;
    }

    /// <summary>The index range this node stands for.</summary>
    public ObjectArea Area { get; }

    /// <summary>The area's name in the current UI language.</summary>
    [ObservableProperty]
    public partial string Title { get; set; }

    /// <summary>The resource key of the area's name.</summary>
    public string TitleKey => $"Area_{Area}";

    /// <summary>The area's name as an identifier (<c>Communication</c>), for styling by area.</summary>
    public string AreaName => Area.ToString();
}

/// <summary>
/// What an entry needs from its document and the application to show values in context and to
/// copy itself.
/// </summary>
/// <param name="Localizer">Renders the translated parts of an entry.</param>
/// <param name="Clipboard">Receives what the copy commands produce.</param>
/// <param name="NodeId">
/// The node-ID of a DCF's <c>[DeviceComissioning]</c> section, to resolve <c>$NODEID</c>
/// expressions; <see langword="null"/> for an EDS or XDD, which has none.
/// </param>
public sealed record ObjectEntryContext(ILocalizer Localizer, IClipboardService Clipboard, byte? NodeId);

/// <summary>One object or sub-object, with its attributes rendered for display.</summary>
public sealed partial class ObjectEntryViewModel : ObjectTreeNodeViewModel
{
    private readonly ObjectEntryContext _context;
    private readonly DataTypeLimits? _limits;

    /// <summary>Creates the entry for an object and, below it, one for each of its sub-objects.</summary>
    public ObjectEntryViewModel(CanOpenObject source, ObjectEntryContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
        _limits = DataTypeLimits.Of(source.DataType);
        Index = source.Index;
        Name = source.ParameterName;
        ObjectType = ObjectDescriptions.ObjectType(source.ObjectType);
        DataType = ObjectDescriptions.DataType(source.DataType);
        Access = source.SubObjects.Count == 0 ? ObjectDescriptions.Access(source.AccessType) : string.Empty;
        DefaultValue = source.DefaultValue;
        LowLimit = source.LowLimit;
        HighLimit = source.HighLimit;
        PdoMapping = source.PdoMapping;
        Value = source.ParameterValue;
        DefaultValueOther = OtherNotation(DefaultValue, source.DataType);
        LowLimitOther = OtherNotation(LowLimit, source.DataType);
        HighLimitOther = OtherNotation(HighLimit, source.DataType);
        ValueOther = OtherNotation(Value, source.DataType);
        Relocalize();

        foreach (CanOpenSubObject sub in source.SubObjects.Values.OrderBy(s => s.SubIndex))
        {
            Children.Add(new ObjectEntryViewModel(this, sub));
        }
    }

    private ObjectEntryViewModel(ObjectEntryViewModel parent, CanOpenSubObject source)
    {
        Parent = parent;
        _context = parent._context;
        _limits = DataTypeLimits.Of(source.DataType);
        Index = parent.Index;
        SubIndex = source.SubIndex;
        Name = source.ParameterName;
        ObjectType = ObjectDescriptions.ObjectType(source.ObjectType);
        DataType = ObjectDescriptions.DataType(source.DataType);
        Access = ObjectDescriptions.Access(source.AccessType);
        DefaultValue = source.DefaultValue;
        LowLimit = source.LowLimit;
        HighLimit = source.HighLimit;
        PdoMapping = source.PdoMapping;
        Value = source.ParameterValue;
        DefaultValueOther = OtherNotation(DefaultValue, source.DataType);
        LowLimitOther = OtherNotation(LowLimit, source.DataType);
        HighLimitOther = OtherNotation(HighLimit, source.DataType);
        ValueOther = OtherNotation(Value, source.DataType);
        Relocalize();
    }

    public ushort Index { get; }

    /// <summary><see langword="null"/> for an object, the sub-index for a sub-object.</summary>
    public byte? SubIndex { get; }

    public bool IsSubObject => SubIndex.HasValue;

    /// <summary>The object a sub-object belongs to; <see langword="null"/> for an object.</summary>
    public ObjectEntryViewModel? Parent { get; }

    /// <summary>The index range the entry lies in.</summary>
    public ObjectArea Area => ObjectAreas.Of(Index);

    /// <summary>The area's name as an identifier (<c>Communication</c>), for styling by area.</summary>
    public string AreaName => Area.ToString();

    /// <summary><c>0x1018</c> for an object, <c>0x01</c> for a sub-object (shown below its object).</summary>
    public string Address => SubIndex is { } sub ? ObjectDescriptions.SubIndex(sub) : ObjectDescriptions.Index(Index);

    public string IndexText => ObjectDescriptions.Index(Index);

    public string? SubIndexText => SubIndex is { } sub ? ObjectDescriptions.SubIndex(sub) : null;

    public string Name { get; }

    public string ObjectType { get; }

    public string DataType { get; }

    public string Access { get; }

    public string? DefaultValue { get; }

    public string? LowLimit { get; }

    public string? HighLimit { get; }

    public bool PdoMapping { get; }

    /// <summary>The configured value (<c>ParameterValue</c>); only DCF and XDC files carry one.</summary>
    public string? Value { get; }

    /// <summary>Whether a DCF or XDC file configures a value for this entry.</summary>
    public bool HasConfiguredValue => !string.IsNullOrEmpty(Value);

    /// <summary>Whether the entry states a default, a limit or a configured value at all.</summary>
    public bool HasValues
        => !string.IsNullOrEmpty(DefaultValue)
            || !string.IsNullOrEmpty(LowLimit)
            || !string.IsNullOrEmpty(HighLimit)
            || !string.IsNullOrEmpty(Value);

    /// <summary>
    /// The default value in the other notation (<c>31</c> for <c>0x1F</c>), or what a
    /// <c>$NODEID</c> expression evaluates to; <see langword="null"/> when there is nothing to add.
    /// </summary>
    public string? DefaultValueOther { get; }

    /// <summary>The low limit in the other notation; see <see cref="DefaultValueOther"/>.</summary>
    public string? LowLimitOther { get; }

    /// <summary>The high limit in the other notation; see <see cref="DefaultValueOther"/>.</summary>
    public string? HighLimitOther { get; }

    /// <summary>The configured value in the other notation; see <see cref="DefaultValueOther"/>.</summary>
    public string? ValueOther { get; }

    /// <summary>"16 bit" for a data type of a fixed width; empty otherwise.</summary>
    [ObservableProperty]
    public partial string BitLengthText { get; private set; } = string.Empty;

    /// <summary><c>0 … 65535</c> for UNSIGNED16; empty when the data type has no integer range.</summary>
    public string ValueRangeText => _limits?.Range ?? string.Empty;

    /// <summary>Whether the data type has a fixed bit length to show.</summary>
    public bool HasBitLength => _limits is not null;

    /// <summary>Whether the data type has an integer value range to show.</summary>
    public bool HasValueRange => _limits?.Range is not null;

    /// <summary>
    /// The findings that belong to this entry: for an object its own and those of its
    /// sub-objects, for a sub-object its own — in the order of the validation's result. Empty
    /// without findings.
    /// </summary>
    public IReadOnlyList<ValidationIssueViewModel> Findings { get; private set; } = [];

    /// <summary>Takes the findings of the last validation that belong to this entry.</summary>
    internal void SetFindings(IReadOnlyList<ValidationIssueViewModel> findings)
    {
        Findings = findings;
        SetFindingCounts(findings.Count(f => f.IsError), findings.Count(f => f.IsWarning), _context.Localizer);
    }

    /// <summary>Renders the translated parts again after the language changed.</summary>
    internal void Relocalize()
    {
        RelocalizeFindings(_context.Localizer);
        BitLengthText = _limits is { } limits ? _context.Localizer.Format("Detail_BitLengthValue", limits.BitLength) : string.Empty;
        foreach (ObjectEntryViewModel child in Children.OfType<ObjectEntryViewModel>())
        {
            child.Relocalize();
        }
    }

    /// <summary>The address as text: <c>0x1018</c> for an object, <c>0x1018:01</c> for a sub-object.</summary>
    public string FullAddress => SubIndex is { } sub ? $"{IndexText}:{sub:X2}" : IndexText;

    /// <summary>
    /// The columns of the object table, in the order of <see cref="ObjectTableColumn"/>, as the
    /// copy commands write them.
    /// </summary>
    public IReadOnlyList<string> RowFields =>
    [
        IndexText,
        SubIndexText ?? string.Empty,
        Name,
        ObjectType,
        DataType,
        Access,
        PdoMapping ? "1" : "0",
        DefaultValue ?? string.Empty,
        Value ?? string.Empty,
    ];

    /// <summary>Copies the index (<c>0x1018</c>).</summary>
    [RelayCommand]
    private Task CopyIndexAsync() => _context.Clipboard.SetTextAsync(IndexText);

    /// <summary>Copies <c>index:sub-index</c>; for an object without a sub-index, the index.</summary>
    [RelayCommand]
    private Task CopyAddressAsync() => _context.Clipboard.SetTextAsync(FullAddress);

    /// <summary>Copies the table row as one CSV record.</summary>
    [RelayCommand]
    private Task CopyCsvRowAsync() => _context.Clipboard.SetTextAsync(ObjectRowFormat.Csv(RowFields));

    /// <summary>Copies the table row as one Markdown table row.</summary>
    [RelayCommand]
    private Task CopyMarkdownRowAsync() => _context.Clipboard.SetTextAsync(ObjectRowFormat.Markdown(RowFields));

    private string? OtherNotation(string? raw, ushort? dataType) => ValueNotation.Describe(raw, dataType, _context.NodeId)?.Other;

    /// <summary>
    /// Whether this entry, or for an object any of its sub-objects, matches the search text:
    /// a case-insensitive substring of the name or of the hexadecimal index.
    /// </summary>
    public bool Matches(string searchText)
    {
        if (string.IsNullOrWhiteSpace(searchText))
        {
            return true;
        }

        string needle = searchText.Trim();
        return Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || IndexText.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || IndexText[2..].Contains(needle, StringComparison.OrdinalIgnoreCase)
            || Children.OfType<ObjectEntryViewModel>().Any(c => c.Name.Contains(needle, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Whether this entry on its own matches the search text — the name or the hexadecimal index.
    /// The table shows one row per entry, so a sub-object's name does not make its object match.
    /// </summary>
    public bool MatchesAlone(string searchText)
    {
        if (string.IsNullOrWhiteSpace(searchText))
        {
            return true;
        }

        string needle = searchText.Trim();
        return Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || IndexText.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || IndexText[2..].Contains(needle, StringComparison.OrdinalIgnoreCase);
    }
}

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>A node of the object dictionary tree: an area, an object or a sub-object.</summary>
public abstract partial class ObjectTreeNodeViewModel : ObservableObject
{
    /// <summary>The nodes below this one.</summary>
    public ObservableCollection<ObjectTreeNodeViewModel> Children { get; } = [];

    /// <summary>Whether the node shows its children.</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; }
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

/// <summary>One object or sub-object, with its attributes rendered for display.</summary>
public sealed class ObjectEntryViewModel : ObjectTreeNodeViewModel
{
    public ObjectEntryViewModel(CanOpenObject source)
    {
        ArgumentNullException.ThrowIfNull(source);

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

        foreach (CanOpenSubObject sub in source.SubObjects.Values.OrderBy(s => s.SubIndex))
        {
            Children.Add(new ObjectEntryViewModel(this, sub));
        }
    }

    private ObjectEntryViewModel(ObjectEntryViewModel parent, CanOpenSubObject source)
    {
        Parent = parent;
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

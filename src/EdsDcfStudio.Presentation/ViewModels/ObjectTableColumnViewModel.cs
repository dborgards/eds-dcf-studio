using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>The columns of the object table, in the order they are shown.</summary>
public enum ObjectTableColumn
{
    Index,
    SubIndex,
    Name,
    ObjectType,
    DataType,
    Access,
    PdoMapping,
    DefaultValue,
    Value,
}

/// <summary>A column header of the object table: its title and whether the table is sorted by it.</summary>
public sealed partial class ObjectTableColumnViewModel : ObservableObject
{
    /// <summary>Creates the header; <paramref name="sort"/> is called when it is chosen.</summary>
    public ObjectTableColumnViewModel(ObjectTableColumn column, Action<ObjectTableColumn> sort)
    {
        ArgumentNullException.ThrowIfNull(sort);

        Column = column;
        Title = string.Empty;
        SortCommand = new RelayCommand(() => sort(column));
    }

    private string _ascending = string.Empty;
    private string _descending = string.Empty;

    public ObjectTableColumn Column { get; }

    /// <summary>The resource key of the title; the same words the inspector uses.</summary>
    public string TitleKey => $"Detail_{Column}";

    /// <summary>The title in the current UI language.</summary>
    [ObservableProperty]
    public partial string Title { get; set; }

    /// <summary>The table is sorted by this column, smallest first.</summary>
    [ObservableProperty]
    public partial bool IsAscending { get; set; }

    /// <summary>The table is sorted by this column, largest first.</summary>
    [ObservableProperty]
    public partial bool IsDescending { get; set; }

    /// <summary>What a screen reader says for the header: the title, and the direction when the table is sorted by it.</summary>
    public override string ToString() => SpokenText.Join(Title, IsAscending ? _ascending : IsDescending ? _descending : null);

    internal void Relocalize(ILocalizer localizer)
    {
        Title = localizer[TitleKey];
        _ascending = localizer["Sort_Ascending"];
        _descending = localizer["Sort_Descending"];
    }

    /// <summary>Sorts by this column, or turns the order round when it is sorted by it already.</summary>
    public ICommand SortCommand { get; }
}

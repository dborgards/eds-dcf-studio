using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The inspector's card for several selected rows: their access type and PDO mapping, as far as
/// they have one in common, and setting both for all of them.
/// </summary>
public sealed partial class MultiSelectionViewModel : ObservableObject
{
    private readonly DocumentViewModel _document;
    private readonly ILocalizer _localizer;
    private string? _access;

    internal MultiSelectionViewModel(DocumentViewModel document, ILocalizer localizer)
    {
        _document = document;
        _localizer = localizer;
    }

    /// <summary>"3 objects selected"; sub-objects count as objects here.</summary>
    public string Heading { get; private set; } = string.Empty;

    /// <summary>Whether the document can be changed; a read-only one shows the count and a note only.</summary>
    public bool IsEditable { get; private set; }

    /// <summary>The opposite of <see cref="IsEditable"/>.</summary>
    public bool IsReadOnly => !IsEditable;

    /// <summary>Whether any selected row has an access type and a PDO mapping of its own.</summary>
    public bool CanChange { get; private set; }

    /// <summary>
    /// The access type all rows that have one share; <see langword="null"/> when they differ or none
    /// has one. Setting one changes those rows; <see langword="null"/> (a box without a choice) does
    /// nothing.
    /// </summary>
    public string? SelectedAccess
    {
        get => _access;
        set
        {
            if (value is not null && !string.Equals(value, _access, StringComparison.Ordinal))
            {
                _document.SetAccessOfSelectedRows(value);

                // Where the change was refused, the box goes back to what the rows have.
                OnPropertyChanged();
            }
        }
    }

    /// <summary>The PDO mapping all rows that have one share; <see langword="null"/> when they differ or none has one.</summary>
    public bool? PdoMapping { get; private set; }

    /// <summary>"Applies to 2 of 3 selected rows …"; empty while every selected row can take the change.</summary>
    public string AppliesText { get; private set; } = string.Empty;

    /// <summary>Whether <see cref="AppliesText"/> has something to say.</summary>
    public bool HasAppliesText => AppliesText.Length > 0;

    // Mixed or off becomes on, for all rows; on becomes off.
    [RelayCommand]
    private void TogglePdoMapping()
    {
        _document.SetPdoMappingOfSelectedRows(PdoMapping != true);

        // The check box has flipped itself; it shows what the rows have again.
        OnPropertyChanged(nameof(PdoMapping));
    }

    // The selection, the rows' values or the language changed.
    internal void Reload()
    {
        IReadOnlyList<ObjectEntryViewModel> rows = _document.SelectedRows;
        ObjectEntryViewModel[] able = [.. rows.Where(r => r.CanEditFlags)];
        IsEditable = _document.History.IsEditable;
        CanChange = able.Length > 0;
        Heading = _localizer.Format("Selection_Heading", rows.Count);
        _access = able.Select(r => r.Access).Distinct(StringComparer.Ordinal).ToArray() is [{ Length: > 0 } access] ? access : null;
        PdoMapping = able.Select(r => r.PdoMapping).Distinct().ToArray() is [var mapped] ? mapped : null;
        AppliesText = IsEditable && able.Length < rows.Count ? _localizer.Format("Selection_AppliesTo", able.Length, rows.Count) : string.Empty;
        OnPropertyChanged(string.Empty);
    }
}

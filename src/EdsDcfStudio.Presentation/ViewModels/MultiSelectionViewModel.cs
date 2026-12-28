using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The inspector's card for several selected rows: their access type, PDO mapping, the two bits of
/// <c>ObjFlags</c>, default value, limits and, in a DCF or XDC, the configured value, as far as they
/// have one in common, and setting them for all of them.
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
        Value = new SelectionValueFieldViewModel(document, ObjectField.Value, localizer);
        DefaultValue = new SelectionValueFieldViewModel(document, ObjectField.DefaultValue, localizer);
        LowLimit = new SelectionValueFieldViewModel(document, ObjectField.LowLimit, localizer);
        HighLimit = new SelectionValueFieldViewModel(document, ObjectField.HighLimit, localizer);
        Scaling = new SelectionScalingViewModel(document, localizer);
        Reload();
    }

    /// <summary>"3 objects selected"; sub-objects count as objects here.</summary>
    public string Heading { get; private set; } = string.Empty;

    /// <summary>Whether the document can be changed; while it cannot, only the count shows.</summary>
    public bool IsEditable { get; private set; }

    /// <summary>Whether any selected row can take a change of the access type; without one none can take the PDO mapping either.</summary>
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

    /// <summary>The access types to choose from: those a save of the document can write.</summary>
    public IReadOnlyList<string> AccessChoices { get; private set; } = ObjectEntryViewModel.AccessChoices;

    /// <summary>
    /// "The access type applies to 1 of 2 selected rows …"; empty unless rows without sub-objects
    /// cannot take the access type.
    /// </summary>
    public string AccessAppliesText { get; private set; } = string.Empty;

    /// <summary>Whether <see cref="AccessAppliesText"/> has something to say.</summary>
    public bool HasAccessAppliesText => AccessAppliesText.Length > 0;

    /// <summary>The PDO mapping all rows that have one share; <see langword="null"/> when they differ or none has one.</summary>
    public bool? PdoMapping { get; private set; }

    /// <summary>Whether any selected row can take a change of the PDO mapping.</summary>
    public bool CanChangePdoMapping { get; private set; }

    /// <summary>
    /// "PDO mapping applies to 1 of 2 selected rows …"; empty unless rows without sub-objects
    /// cannot take the PDO mapping.
    /// </summary>
    public string PdoAppliesText { get; private set; } = string.Empty;

    /// <summary>Whether <see cref="PdoAppliesText"/> has something to say.</summary>
    public bool HasPdoAppliesText => PdoAppliesText.Length > 0;

    /// <summary>"Applies to 2 of 3 selected rows …"; empty while every selected row can take the change.</summary>
    public string AppliesText { get; private set; } = string.Empty;

    /// <summary>Whether <see cref="AppliesText"/> has something to say.</summary>
    public bool HasAppliesText => AppliesText.Length > 0;

    /// <summary>Whether any selected row can take a change of <c>ObjFlags</c>.</summary>
    public bool CanChangeObjFlags { get; private set; }

    /// <summary><c>ObjFlags</c> bit 0 as the rows share it; <see langword="null"/> when they differ or none can take it.</summary>
    public bool? RefusesWriteOnDownload { get; private set; }

    /// <summary><c>ObjFlags</c> bit 1 as the rows share it; <see langword="null"/> when they differ or none can take it.</summary>
    public bool? RefusesReadOnScan { get; private set; }

    /// <summary>"ObjFlags apply to 2 of 3 selected rows …"; empty while every selected row can take the change.</summary>
    public string ObjFlagsAppliesText { get; private set; } = string.Empty;

    /// <summary>Whether <see cref="ObjFlagsAppliesText"/> has something to say.</summary>
    public bool HasObjFlagsAppliesText => ObjFlagsAppliesText.Length > 0;

    /// <summary>The configured value the rows share, and the text box that sets it for all of them.</summary>
    public SelectionValueFieldViewModel Value { get; }

    /// <summary>The default value the rows share, and the text box that sets it for all of them.</summary>
    public SelectionValueFieldViewModel DefaultValue { get; }

    /// <summary>The low limit the rows share, and the text box that sets it for all of them.</summary>
    public SelectionValueFieldViewModel LowLimit { get; }

    /// <summary>The high limit the rows share, and the text box that sets it for all of them.</summary>
    public SelectionValueFieldViewModel HighLimit { get; }

    private SelectionValueFieldViewModel[] Fields => [DefaultValue, LowLimit, HighLimit, Value];

    /// <summary>Whether any selected row can take a default value or a limit.</summary>
    public bool CanChangeDefaults => DefaultValue.CanEdit || LowLimit.CanEdit || HighLimit.CanEdit;

    /// <summary>
    /// "Default value: can be changed for 1 of 2 selected rows."; empty unless rows without
    /// sub-objects cannot take one.
    /// </summary>
    public string DefaultAppliesText { get; private set; } = string.Empty;

    /// <summary>Whether <see cref="DefaultAppliesText"/> has something to say.</summary>
    public bool HasDefaultAppliesText => DefaultAppliesText.Length > 0;

    /// <summary>The same as <see cref="DefaultAppliesText"/> for the limits.</summary>
    public string LimitsAppliesText { get; private set; } = string.Empty;

    /// <summary>Whether <see cref="LimitsAppliesText"/> has something to say.</summary>
    public bool HasLimitsAppliesText => LimitsAppliesText.Length > 0;

    /// <summary>
    /// "2 selected rows have a value outside their limits: …"; empty when none has. A warning only,
    /// as for a single entry.
    /// </summary>
    public string OutsideLimitsText { get; private set; } = string.Empty;

    /// <summary>Whether <see cref="OutsideLimitsText"/> has something to say.</summary>
    public bool HasOutsideLimitsText => OutsideLimitsText.Length > 0;

    /// <summary>
    /// "2 selected rows have a configured value although their access type is ro or const: …"; empty
    /// when none has. A hint only, as for a single entry.
    /// </summary>
    public string UnexpectedValuesText { get; private set; } = string.Empty;

    /// <summary>Whether <see cref="UnexpectedValuesText"/> has something to say.</summary>
    public bool HasUnexpectedValuesText => UnexpectedValuesText.Length > 0;

    /// <summary>Changing the configured values by a factor and an offset.</summary>
    public SelectionScalingViewModel Scaling { get; }

    /// <summary>
    /// "Remove applies to 2 of 3 selected rows …"; empty while every selected row can be removed,
    /// or goes along with its object.
    /// </summary>
    public string RemoveAppliesText { get; private set; } = string.Empty;

    /// <summary>Whether <see cref="RemoveAppliesText"/> has something to say.</summary>
    public bool HasRemoveAppliesText => RemoveAppliesText.Length > 0;

    /// <summary>
    /// "Duplicate applies to 2 of 3 selected rows …"; empty while all of them are copied, or none can be.
    /// </summary>
    public string DuplicateAppliesText { get; private set; } = string.Empty;

    /// <summary>Whether <see cref="DuplicateAppliesText"/> has something to say.</summary>
    public bool HasDuplicateAppliesText => DuplicateAppliesText.Length > 0;

    // Any row that has a default value and is configured with something else, or with nothing.
    private bool CanUseDefaults { get; set; }

    // Any row with a configured value.
    private bool CanRemoveValues { get; set; }

    [RelayCommand(CanExecute = nameof(CanUseDefaults))]
    private void UseDefaults() => _document.SetValueOfSelectedRowsToDefault();

    [RelayCommand(CanExecute = nameof(CanRemoveValues))]
    private void RemoveValues() => _document.SetValueOfSelectedRows(null);

    [RelayCommand(CanExecute = nameof(CanRemoveDefaults))]
    private void RemoveDefaults() => _document.SetTextOfSelectedRows(ObjectField.DefaultValue, null);

    private bool CanRemoveDefaults() => DefaultValue.HasAny;

    [RelayCommand(CanExecute = nameof(CanRemoveLimits))]
    private void RemoveLimits() => _document.RemoveLimitsOfSelectedRows();

    private bool CanRemoveLimits() => LowLimit.HasAny || HighLimit.HasAny;

    // The rows are about to be left: what was typed for them is applied, and dropped if it is invalid.
    internal void LeaveValue()
    {
        foreach (SelectionValueFieldViewModel field in Fields.Where(f => !f.Commit()))
        {
            field.Cancel();
        }
    }

    internal bool IsEditing => Fields.Any(f => f.IsEditing);

    internal bool HasTypedText => Fields.Any(f => f.HasTypedText);

    // At most one text box is open at a time.
    internal bool Commit() => Fields.All(f => f.Commit());

    internal void Cancel() => Array.ForEach(Fields, f => f.Cancel());

    internal void RelocalizeFields() => Array.ForEach(Fields, f => f.Relocalize());

    [RelayCommand]
    private void ToggleRefuseWrite()
    {
        _document.SetObjFlagOfSelectedRows(ObjectAttributes.RefuseWriteOnDownload, RefusesWriteOnDownload != true);
        OnPropertyChanged(nameof(RefusesWriteOnDownload));
    }

    [RelayCommand]
    private void ToggleRefuseRead()
    {
        _document.SetObjFlagOfSelectedRows(ObjectAttributes.RefuseReadOnScan, RefusesReadOnScan != true);
        OnPropertyChanged(nameof(RefusesReadOnScan));
    }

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
        int withFlags = rows.Count(r => r.CanEditFlags);
        IsEditable = _document.History.IsEditable;
        Heading = _localizer.Format("Selection_Heading", rows.Count);
        AppliesText = IsEditable && withFlags < rows.Count ? _localizer.Format("Selection_AppliesTo", withFlags, rows.Count) : string.Empty;
        ReloadAccess(rows, withFlags);
        ReloadPdoMapping(rows, withFlags);
        ReloadObjFlags(rows);
        ReloadValues(rows);
        ReloadDefaults(rows, withFlags);
        ReloadStructure(rows);
        OnPropertyChanged(string.Empty);
        RemoveCommand.NotifyCanExecuteChanged();
        DuplicateCommand.NotifyCanExecuteChanged();
        MoveCommand.NotifyCanExecuteChanged();
    }

    private void ReloadStructure(IReadOnlyList<ObjectEntryViewModel> rows)
    {
        if (!IsEditable || rows.Count < 2)
        {
            RemoveAppliesText = string.Empty;
            DuplicateAppliesText = string.Empty;
            return;
        }

        SelectedStructure structure = _document.SelectedStructure;
        int gone = Covered(rows, structure.Removable);
        RemoveAppliesText = gone < rows.Count ? _localizer.Format("Selection_RemoveAppliesTo", gone, rows.Count) : string.Empty;
        int copied = Covered(rows, structure.Duplicable);
        DuplicateAppliesText = copied > 0 && copied < rows.Count ? _localizer.Format("Selection_DuplicateAppliesTo", copied, rows.Count) : string.Empty;
    }

    // How many of the rows are among the entries, or go along with their object.
    private static int Covered(IReadOnlyList<ObjectEntryViewModel> rows, IReadOnlyList<EntryAddress> entries)
    {
        HashSet<EntryAddress> able = [.. entries];
        return rows.Count(r => able.Contains(new EntryAddress(r.Index, r.SubIndex)) || able.Contains(new EntryAddress(r.Index, null)));
    }

    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove() => _document.Run(StructureAction.Remove);

    [RelayCommand(CanExecute = nameof(CanDuplicate))]
    private void Duplicate() => _document.Run(StructureAction.Duplicate);

    [RelayCommand(CanExecute = nameof(CanMove))]
    private void Move() => _document.Run(StructureAction.Move);

    [RelayCommand]
    private void Rename() => _document.Run(StructureAction.Rename);

    private bool CanRemove() => _document.Allows(_document.SelectedEntry, StructureAction.Remove);

    private bool CanDuplicate() => _document.Allows(_document.SelectedEntry, StructureAction.Duplicate);

    private bool CanMove() => _document.Allows(_document.SelectedEntry, StructureAction.Move);

    private void ReloadAccess(IReadOnlyList<ObjectEntryViewModel> rows, int withFlags)
    {
        ObjectEntryViewModel[] able = [.. rows.Where(r => r.CanEditAccess)];
        AccessChoices = rows.Count > 0 ? rows[0].OfferedAccessChoices : ObjectEntryViewModel.AccessChoices;
        OnPropertyChanged(nameof(AccessChoices));
        CanChange = able.Length > 0;
        _access = able.Select(r => r.Access).Distinct(StringComparer.Ordinal).ToArray() is [{ Length: > 0 } access] ? access : null;
        AccessAppliesText = IsEditable && able.Length < withFlags ? _localizer.Format("Selection_AccessAppliesTo", able.Length, rows.Count) : string.Empty;
    }

    private void ReloadPdoMapping(IReadOnlyList<ObjectEntryViewModel> rows, int withFlags)
    {
        ObjectEntryViewModel[] able = [.. rows.Where(r => r.CanEditPdoMapping)];
        CanChangePdoMapping = able.Length > 0;
        PdoMapping = Common(able.Select(r => r.PdoMapping));
        PdoAppliesText = IsEditable && able.Length < withFlags ? _localizer.Format("Selection_PdoAppliesTo", able.Length, rows.Count) : string.Empty;
    }

    private void ReloadObjFlags(IReadOnlyList<ObjectEntryViewModel> rows)
    {
        ObjectEntryViewModel[] able = [.. rows.Where(r => r.CanEditObjFlags)];
        CanChangeObjFlags = able.Length > 0;
        RefusesWriteOnDownload = Common(able.Select(r => r.RefusesWriteOnDownload));
        RefusesReadOnScan = Common(able.Select(r => r.RefusesReadOnScan));
        ObjFlagsAppliesText = IsEditable && able.Length < rows.Count ? _localizer.Format("Selection_ObjFlagsAppliesTo", able.Length, rows.Count) : string.Empty;
    }

    private void ReloadValues(IReadOnlyList<ObjectEntryViewModel> rows)
    {
        Value.Reload(_localizer["Selection_Mixed"]);
        ObjectEntryViewModel[] able = [.. rows.Where(r => r.CanEditValue)];
        CanUseDefaults = able.Any(r => r.ValueFromDefault is not null);
        CanRemoveValues = able.Any(r => r.HasConfiguredValue);
        OutsideLimitsText = Tell("Selection_ValuesOutsideLimits", able.Where(r => r.HasValueOutsideLimits));
        UnexpectedValuesText = Tell("Selection_ValuesNotExpected", able.Where(r => r.HasUnexpectedValue));
        Scaling.Reload();
        UseDefaultsCommand.NotifyCanExecuteChanged();
        RemoveValuesCommand.NotifyCanExecuteChanged();
    }

    private void ReloadDefaults(IReadOnlyList<ObjectEntryViewModel> rows, int withFlags)
    {
        string mixed = _localizer["Selection_Mixed"];
        DefaultValue.Reload(mixed);
        LowLimit.Reload(mixed);
        HighLimit.Reload(mixed);
        DefaultAppliesText = AppliesTo("Selection_DefaultAppliesTo", DefaultValue.RowCount);
        LimitsAppliesText = AppliesTo("Selection_LimitsApplyTo", LowLimit.RowCount);
        RemoveDefaultsCommand.NotifyCanExecuteChanged();
        RemoveLimitsCommand.NotifyCanExecuteChanged();

        // Where no row can take the change the card does not offer it.
        string AppliesTo(string key, int able) => IsEditable && able > 0 && able < withFlags ? _localizer.Format(key, able, rows.Count) : string.Empty;
    }

    private string Tell(string key, IEnumerable<ObjectEntryViewModel> rows)
    {
        string[] addresses = [.. rows.Select(r => r.FullAddress)];
        return addresses.Length > 0 ? _localizer.Format(key, addresses.Length, NodeIdText.Addresses(addresses)) : string.Empty;
    }

    private static bool? Common(IEnumerable<bool> values) => values.Distinct().ToArray() is [var value] ? value : null;
}

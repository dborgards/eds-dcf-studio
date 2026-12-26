using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// Changes the configured values of several selected rows by a factor and an offset. What comes out
/// is shown while the two are typed; if one row cannot hold its result, none is changed.
/// </summary>
public sealed partial class SelectionScalingViewModel : ObservableObject
{
    private const int PreviewedRows = 3;

    private readonly DocumentViewModel _document;
    private readonly ILocalizer _localizer;

    internal SelectionScalingViewModel(DocumentViewModel document, ILocalizer localizer)
    {
        _document = document;
        _localizer = localizer;
    }

    /// <summary>What the values are multiplied by, as typed; empty for 1.</summary>
    [ObservableProperty]
    public partial string Factor { get; set; } = string.Empty;

    /// <summary>What is added after that, as typed; empty for 0.</summary>
    [ObservableProperty]
    public partial string Offset { get; set; } = string.Empty;

    /// <summary>Whether any selected row has a number as its configured value.</summary>
    public bool IsVisible { get; private set; }

    /// <summary>"0x2000: 10 → 15" for the first rows that change; empty while nothing would.</summary>
    public string PreviewText { get; private set; } = string.Empty;

    /// <summary>Whether <see cref="PreviewText"/> has something to show.</summary>
    public bool HasPreview => PreviewText.Length > 0;

    /// <summary>How many rows the change is for and which results are rounded or outside the limits; empty when there is nothing to say.</summary>
    public string NoteText { get; private set; } = string.Empty;

    /// <summary>Whether <see cref="NoteText"/> has something to say.</summary>
    public bool HasNote => NoteText.Length > 0;

    /// <summary>Why the values cannot be changed so; empty otherwise.</summary>
    public string ErrorText { get; private set; } = string.Empty;

    /// <summary>Whether <see cref="ErrorText"/> has something to say.</summary>
    public bool HasError => ErrorText.Length > 0;

    partial void OnFactorChanged(string value) => Reload();

    partial void OnOffsetChanged(string value) => Reload();

    [RelayCommand(CanExecute = nameof(HasPreview))]
    private void Apply()
    {
        // A value typed into the text box above comes first; the results are worked out from it.
        if (!_document.CommitBeforeOpeningAField() || !HasPreview)
        {
            return;
        }

        (decimal factor, decimal offset) = Read()!.Value;

        // Emptied first: pressed twice, the button would change the values twice.
        Factor = string.Empty;
        Offset = string.Empty;
        _document.ScaleValueOfSelectedRows(factor, offset);
    }

    // The rows, their values, the language, or what was typed changed.
    internal void Reload()
    {
        ObjectEntryViewModel[] rows = [.. _document.SelectedRows.Where(r => r.CanEditValue && r.ScaledValue(1, 0) is not null)];
        IsVisible = rows.Length > 0;
        PreviewText = string.Empty;
        NoteText = string.Empty;
        ErrorText = string.Empty;
        if (Read() is not { } typed)
        {
            ErrorText = _localizer["Migrate_RuleBadNumber"];
        }
        else if (typed != (1, 0))
        {
            Show(rows, [.. rows.Select(r => r.ScaledValue(typed.Factor, typed.Offset)!)]);
        }

        OnPropertyChanged(string.Empty);
        ApplyCommand.NotifyCanExecuteChanged();
    }

    private void Show(ObjectEntryViewModel[] rows, ScaledValue[] results)
    {
        (ObjectEntryViewModel Row, ScaledValue New)[] pairs = [.. rows.Zip(results)];
        (ObjectEntryViewModel Row, ScaledValue New)[] refused = [.. pairs.Where(p => !p.New.Result.IsValid)];
        if (refused.Length > 0)
        {
            ErrorText = SelectionValueFieldViewModel.Refusal([.. refused.Select(r => (r.Row, r.New.Result))], rows.Length)(_localizer);
            return;
        }

        string[] changes = [.. pairs.Where(p => p.New.Result.Value != p.Row.Value).Select(p => $"{p.Row.FullAddress}: {p.Row.Value} → {p.New.Result.Value}")];
        PreviewText = DocumentViewModel.PreviewOf([.. changes.Take(PreviewedRows)], changes.Length);

        List<string> notes = [];
        if (rows.Length < _document.SelectedRows.Count)
        {
            notes.Add(_localizer.Format("Selection_ScaleAppliesTo", rows.Length, _document.SelectedRows.Count));
        }

        string[] rounded = [.. pairs.Where(p => p.New.IsRounded).Select(p => p.Row.FullAddress)];
        if (rounded.Length > 0)
        {
            notes.Add(_localizer.Format("Selection_ScaleRounded", rounded.Length, NodeIdText.Addresses(rounded)));
        }

        // A warning only, as for a typed value: the limits do not keep a value from being configured.
        string[] outside = [.. pairs.Where(p => p.Row.IsOutsideLimits(p.New.Result.Value)).Select(p => p.Row.FullAddress)];
        if (outside.Length > 0)
        {
            notes.Add(_localizer.Format("Selection_ScaleOutsideLimits", outside.Length, NodeIdText.Addresses(outside)));
        }

        NoteText = string.Join(Environment.NewLine, notes);
    }

    // The two numbers; null when one is none, or the factor is 0, which would make all values the same.
    private (decimal Factor, decimal Offset)? Read()
        => MigrationRuleFormViewModel.TryNumber(Factor, out decimal? factor) && factor != 0
            && MigrationRuleFormViewModel.TryNumber(Offset, out decimal? offset)
                ? (factor ?? 1, offset ?? 0)
                : null;
}

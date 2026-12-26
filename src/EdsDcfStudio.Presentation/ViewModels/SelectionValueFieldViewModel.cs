using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The configured value of several selected rows: the one they share, and a text box that gives all
/// of them another. The text is checked against the data type of each row; if one of them cannot
/// hold it, none is changed.
/// </summary>
public sealed class SelectionValueFieldViewModel : EditableFieldViewModel
{
    private readonly DocumentViewModel _document;

    internal SelectionValueFieldViewModel(DocumentViewModel document, ILocalizer localizer)
        : base(localizer)
        => _document = document;

    private ObjectEntryViewModel[] Rows => [.. _document.SelectedRows.Where(r => r.CanEditValue)];

    // The rows, their values or the language changed.
    internal void Reload(string mixed)
    {
        ObjectEntryViewModel[] rows = Rows;
        string[] values = [.. rows.Select(r => r.Value ?? string.Empty).Distinct(StringComparer.Ordinal)];
        Text = values is [var common] ? common : null;

        // The other notation depends on the data type (0xFF is 255 or -1); it shows where all rows agree on it.
        Other = values.Length > 1 ? mixed
            : rows.Select(r => r.OtherNotation(r.Value)).Distinct(StringComparer.Ordinal).ToArray() is [var other] ? other
            : null;
        CanEdit = rows.Length > 0;
        if (!CanEdit)
        {
            Cancel();
        }
    }

    private protected override bool CommitOtherEditors() => _document.CommitBeforeOpeningAField();

    private protected override Func<ILocalizer, string>? Check(string input, out string? value)
    {
        ObjectEntryViewModel[] rows = Rows;
        (ObjectEntryViewModel Row, ValueInputResult Result)[] refused =
            [.. rows.Select(r => (Row: r, Result: ValueInput.Check(input, r.DataTypeIndex))).Where(r => !r.Result.IsValid)];
        value = ValueInput.Check(input, null).Value;
        return refused.Length == 0 ? null : Refusal(refused, rows.Length);
    }

    // Why no row is changed. Each row may have a reason of its own; that of the first is enough to go on.
    internal static Func<ILocalizer, string> Refusal(IReadOnlyList<(ObjectEntryViewModel Row, ValueInputResult Result)> refused, int rows)
    {
        string addresses = NodeIdText.Addresses(refused.Select(r => r.Row.FullAddress));
        string first = refused[0].Row.FullAddress;
        Func<ILocalizer, string> reason = ObjectFieldViewModel.Refusal(refused[0].Result);
        return refused.Count == 1
            ? l => l.Format("Selection_ValueRefusedByOne", first, reason(l))
            : l => l.Format("Selection_ValueRefused", refused.Count, rows, addresses, first, reason(l));
    }

    private protected override void Apply(string? value) => _document.SetValueOfSelectedRows(value);

    private protected override void OnEditingChanged() => _document.RaiseIsEditingValue();
}

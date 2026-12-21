using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>The text attributes of an object or sub-object that can be edited in place.</summary>
public enum ObjectField
{
    /// <summary><c>ParameterName</c>.</summary>
    Name,

    /// <summary><c>DefaultValue</c>.</summary>
    DefaultValue,

    /// <summary><c>LowLimit</c>.</summary>
    LowLimit,

    /// <summary><c>HighLimit</c>.</summary>
    HighLimit,

    /// <summary><c>ParameterValue</c>: the configured value of a DCF.</summary>
    Value,
}

/// <summary>
/// One text attribute of an entry as the details panel shows it: its value, the other notation of
/// it, and — where the document can be edited — the in-place editor: <see cref="BeginEdit"/>
/// opens it, <see cref="Commit"/> checks the text against the entry's data type and makes the
/// change, <see cref="Cancel"/> drops the text.
/// </summary>
public sealed partial class ObjectFieldViewModel : ObservableObject
{
    private readonly ObjectEntryViewModel _entry;
    private readonly ILocalizer _localizer;

    // How the message under the text box is written; kept so that it follows a language change.
    private Func<ILocalizer, string>? _error;

    internal ObjectFieldViewModel(ObjectEntryViewModel entry, ObjectField field, ILocalizer localizer)
    {
        _entry = entry;
        _localizer = localizer;
        Field = field;
        Reload();
    }

    /// <summary>Which attribute this is.</summary>
    public ObjectField Field { get; }

    /// <summary>
    /// The attribute's name in the file (<c>DefaultValue</c>), a protocol term that is never
    /// translated; the descriptions of changes use it.
    /// </summary>
    public string Keyword => Field switch
    {
        ObjectField.Name => "ParameterName",
        ObjectField.DefaultValue => "DefaultValue",
        ObjectField.LowLimit => "LowLimit",
        ObjectField.HighLimit => "HighLimit",
        _ => "ParameterValue",
    };

    /// <summary>The resource key of the label in front of the value.</summary>
    public string LabelKey => Field switch
    {
        ObjectField.Name => "Detail_Name",
        ObjectField.DefaultValue => "Detail_DefaultValue",
        ObjectField.LowLimit => "Detail_LowLimit",
        ObjectField.HighLimit => "Detail_HighLimit",
        _ => "Detail_Value",
    };

    /// <summary>The value as the file writes it; <see langword="null"/> or empty when the entry has none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasText))]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    public partial string? Text { get; private set; }

    /// <summary>The value in the other notation, or what a <c>$NODEID</c> expression evaluates to; <see langword="null"/> when there is none.</summary>
    [ObservableProperty]
    public partial string? Other { get; private set; }

    /// <summary><see langword="true"/> when the entry has a value for this attribute.</summary>
    public bool HasText => !string.IsNullOrEmpty(Text);

    /// <summary>Whether the document and the entry allow this attribute to be edited.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    public partial bool CanEdit { get; private set; }

    /// <summary>
    /// Whether the details panel shows the attribute: the name always; the others when there is a
    /// value, or when one can be entered.
    /// </summary>
    public bool IsVisible => Field == ObjectField.Name || HasText || CanEdit;

    /// <summary><see langword="true"/> while the text box is open.</summary>
    [ObservableProperty]
    public partial bool IsEditing { get; private set; }

    partial void OnIsEditingChanged(bool value) => _entry.RaiseEditingChanged();

    /// <summary>What the text box holds.</summary>
    [ObservableProperty]
    public partial string EditText { get; set; } = string.Empty;

    /// <summary>The message under the text box when the text was refused; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorText { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> while the text box shows a message.</summary>
    public bool HasError => ErrorText.Length > 0;

    /// <summary>Opens the text box with the current value. Does nothing when the attribute cannot be edited.</summary>
    [RelayCommand]
    public void BeginEdit()
    {
        // One text box at a time: another one of this entry is applied first, and one whose text is invalid keeps the turn.
        if (!CanEdit || IsEditing || !_entry.CommitEditing())
        {
            return;
        }

        EditText = Text ?? string.Empty;
        SetError(null);
        IsEditing = true;
    }

    /// <summary>
    /// Checks the text and makes the change. A text that is invalid keeps the text box open with a
    /// message; one that is the value already closes it without a history entry.
    /// </summary>
    /// <returns><see langword="true"/> when the text box was closed.</returns>
    public bool Commit()
    {
        if (!IsEditing)
        {
            return true;
        }

        ValueInputResult result = ValueInput.Check(EditText, Field == ObjectField.Name ? null : _entry.DataTypeIndex);
        if (!result.IsValid)
        {
            SetError(result.Problem switch
            {
                ValueInputProblem.NotAnInteger => l => l["Edit_Error_NotInteger"],
                ValueInputProblem.NotAReal => l => l["Edit_Error_NotReal"],
                ValueInputProblem.NotSingleLine => l => l["Edit_Error_SingleLine"],
                _ => l => l.Format("Edit_Error_OutOfRange", result.Range ?? string.Empty),
            });
            return false;
        }

        if (Field == ObjectField.Name && result.Value is null)
        {
            SetError(l => l["Edit_Error_NameRequired"]);
            return false;
        }

        IsEditing = false;
        SetError(null);
        if (!string.Equals(result.Value ?? string.Empty, Text ?? string.Empty, StringComparison.Ordinal))
        {
            _entry.ApplyText(Field, result.Value);
        }

        return true;
    }

    [RelayCommand]
    private void CommitText() => Commit();

    /// <summary>Closes the text box and drops what was typed.</summary>
    [RelayCommand]
    public void Cancel()
    {
        IsEditing = false;
        SetError(null);
    }

    /// <summary>Reads the value again from the model, after a change or an undo.</summary>
    internal void Reload()
    {
        Text = _entry.GetText(Field);
        Other = Field == ObjectField.Name ? null : _entry.OtherNotation(Text);
        CanEdit = _entry.CanEdit(Field);
        if (!CanEdit)
        {
            Cancel();
        }
    }

    internal void Relocalize() => SetError(_error);

    private void SetError(Func<ILocalizer, string>? error)
    {
        _error = error;
        ErrorText = error?.Invoke(_localizer) ?? string.Empty;
    }
}

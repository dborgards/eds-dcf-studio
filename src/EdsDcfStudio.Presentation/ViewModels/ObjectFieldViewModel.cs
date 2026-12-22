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

    /// <summary><c>Denotation</c>: the application-specific name in a DCF.</summary>
    Denotation,

    /// <summary><c>UploadFile</c> of a DOMAIN object of a DCF.</summary>
    UploadFile,

    /// <summary><c>DownloadFile</c> of a DOMAIN object of a DCF.</summary>
    DownloadFile,
}

/// <summary>
/// One text attribute of an entry as the details panel shows and edits it: its value, the other
/// notation of it, and a check of typed text against the entry's data type.
/// </summary>
public sealed class ObjectFieldViewModel : EditableFieldViewModel
{
    private readonly ObjectEntryViewModel _entry;

    internal ObjectFieldViewModel(ObjectEntryViewModel entry, ObjectField field, ILocalizer localizer)
        : base(localizer)
    {
        _entry = entry;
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
        ObjectField.Denotation => ObjectDescriptions.DenotationKeyword,
        ObjectField.UploadFile => ObjectDescriptions.UploadFileKeyword,
        ObjectField.DownloadFile => ObjectDescriptions.DownloadFileKeyword,
        _ => "ParameterValue",
    };

    // The attributes that hold a number of the entry's data type, not a text.
    private bool IsNumber => Field is ObjectField.DefaultValue or ObjectField.LowLimit or ObjectField.HighLimit or ObjectField.Value;

    /// <summary>
    /// Whether the details panel shows the attribute: the name always; the others when there is a
    /// value, or when one can be entered.
    /// </summary>
    public override bool IsVisible => Field == ObjectField.Name || base.IsVisible;

    /// <summary>Reads the value again from the model, after a change or an undo.</summary>
    internal void Reload()
    {
        Text = _entry.GetText(Field);
        Other = IsNumber ? _entry.OtherNotation(Text) : null;
        CanEdit = _entry.CanEdit(Field);
        if (!CanEdit)
        {
            Cancel();
        }
    }

    private protected override bool CommitOtherEditors() => _entry.CommitEditing() && _entry.CommitOtherEditing();

    private protected override Func<ILocalizer, string>? Check(string input, out string? value)
    {
        ValueInputResult result = Field switch
        {
            ObjectField.Name => ValueInput.Check(input, null),
            _ when IsNumber => ValueInput.Check(input, _entry.DataTypeIndex),
            _ => ValueInput.CheckText(input),
        };
        value = result.Value;
        if (!result.IsValid)
        {
            return result.Problem switch
            {
                ValueInputProblem.NotAnInteger => l => l["Edit_Error_NotInteger"],
                ValueInputProblem.NotAReal => l => l["Edit_Error_NotReal"],
                ValueInputProblem.NotSingleLine => l => l["Edit_Error_SingleLine"],
                ValueInputProblem.ControlCharacter => l => l["Edit_Error_ControlCharacter"],
                _ => l => l.Format("Edit_Error_OutOfRange", result.Range ?? string.Empty),
            };
        }

        // A configured value keeps to the limits of the description. Only new text is held to them:
        // a value the file already has outside them can be opened, looked at and left as it is.
        if (Field == ObjectField.Value && IsChange(value)
            && _entry.ConfiguredLimits is { } limits && !limits.Allows(value))
        {
            return l => l.Format("Edit_Error_OutsideLimits", limits.Range);
        }

        return Field == ObjectField.Name && value is null ? l => l["Edit_Error_NameRequired"] : null;
    }

    private protected override void Apply(string? value) => _entry.ApplyText(Field, value);

    private protected override void OnEditingChanged() => _entry.RaiseEditingChanged();
}

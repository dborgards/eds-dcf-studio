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

    /// <summary><c>ParamRefd</c>: the parameter reference designator in a DCF.</summary>
    ParamRefd,

    /// <summary><c>InvertedSRAD</c>: the object with the inverted data of a safety-relevant one.</summary>
    InvertedSrad,

    /// <summary><c>ObjectLinks</c>: the objects an object is linked to.</summary>
    ObjectLinks,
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
    public string Keyword => KeywordOf(Field);

    /// <summary>The name of an attribute in the file.</summary>
    internal static string KeywordOf(ObjectField field) => field switch
    {
        ObjectField.Name => "ParameterName",
        ObjectField.DefaultValue => "DefaultValue",
        ObjectField.LowLimit => "LowLimit",
        ObjectField.HighLimit => "HighLimit",
        ObjectField.Denotation => ObjectDescriptions.DenotationKeyword,
        ObjectField.UploadFile => ObjectDescriptions.UploadFileKeyword,
        ObjectField.DownloadFile => ObjectDescriptions.DownloadFileKeyword,
        ObjectField.ParamRefd => ObjectDescriptions.ParamRefdKeyword,
        ObjectField.InvertedSrad => ObjectDescriptions.InvertedSradKeyword,
        ObjectField.ObjectLinks => ObjectDescriptions.ObjectLinksKeyword,
        _ => "ParameterValue",
    };

    // The attributes that hold a number of the entry's data type, not a text.
    private bool IsNumber => HoldsNumber(Field);

    private static bool HoldsNumber(ObjectField field) => field is ObjectField.DefaultValue or ObjectField.LowLimit or ObjectField.HighLimit or ObjectField.Value;

    /// <summary>
    /// Whether the details panel shows the attribute: the name always; the others when there is a
    /// value, or when one can be entered.
    /// </summary>
    public override bool IsVisible => Field == ObjectField.Name || base.IsVisible;

    /// <summary>Reads the value again from the model, after a change or an undo.</summary>
    internal void Reload()
    {
        Text = _entry.GetText(Field);
        Other = IsNumber ? _entry.OtherNotation(Text)
            : Field == ObjectField.InvertedSrad && InvertedSrad.Parse(Text) is { } inverted ? PdoEntryViewModel.AddressOf(inverted.Index, inverted.SubIndex)
            : null;
        CanEdit = _entry.CanEdit(Field);
        if (!CanEdit)
        {
            Cancel();
        }
    }

    private protected override bool CommitOtherEditors() => _entry.CommitEditing() && _entry.CommitOtherEditing();

    private protected override Func<ILocalizer, string>? Check(string input, out string? value)
        => Check(Field, input, _entry.DataTypeIndex, out value);

    /// <summary>Checks a text for an attribute.</summary>
    /// <param name="field">The attribute.</param>
    /// <param name="input">The text.</param>
    /// <param name="dataType">The data type of the entry.</param>
    /// <param name="value">What to store when the text is accepted.</param>
    /// <returns>Why the text is refused; <see langword="null"/> when it is accepted.</returns>
    internal static Func<ILocalizer, string>? Check(ObjectField field, string input, ushort? dataType, out string? value)
    {
        ValueInputResult result = field switch
        {
            ObjectField.Name => ValueInput.Check(input, null),
            ObjectField.ParamRefd => ValueInput.CheckReferenceDesignator(input),
            ObjectField.InvertedSrad => InvertedSrad.Check(input),
            ObjectField.ObjectLinks => ObjectLinkList.Check(input),
            _ when HoldsNumber(field) => ValueInput.Check(input, dataType),
            _ => ValueInput.CheckText(input),
        };
        value = result.Value;
        if (!result.IsValid)
        {
            return Refusal(result);
        }

        return field == ObjectField.Name && value is null ? l => l["Edit_Error_NameRequired"] : null;
    }

    /// <summary>Why typed text was refused.</summary>
    /// <param name="result">The result of the check, which is not valid.</param>
    internal static Func<ILocalizer, string> Refusal(ValueInputResult result) => result.Problem switch
    {
        ValueInputProblem.NotAnInteger => l => l["Edit_Error_NotInteger"],
        ValueInputProblem.NotAReal => l => l["Edit_Error_NotReal"],
        ValueInputProblem.NotSingleLine => l => l["Edit_Error_SingleLine"],
        ValueInputProblem.ControlCharacter => l => l["Edit_Error_ControlCharacter"],
        ValueInputProblem.TooLong => l => l.Format("Edit_Error_TooLong", result.Range!),
        ValueInputProblem.NotAnAddress => l => l["Edit_Error_NotAnAddress"],
        ValueInputProblem.NotAnIndexList => l => l["Edit_Error_NotAnIndexList"],
        _ => l => l.Format("Edit_Error_OutOfRange", result.Range ?? string.Empty),
    };

    private protected override void Apply(string? value) => _entry.ApplyText(Field, value);

    private protected override void OnEditingChanged() => _entry.RaiseEditingChanged();
}

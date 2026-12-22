using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>What a <see cref="StructureFormViewModel"/> asks for.</summary>
public enum StructureFormKind
{
    /// <summary>
    /// A new object: index, name, object type and, for a VAR, data type. Or, where the index is typed
    /// as <c>index:sub-index</c>, a new sub-object of that object: name and data type.
    /// </summary>
    AddObject,

    /// <summary>A new sub-object: name and data type.</summary>
    AddSubObject,

    /// <summary>A copy of an object: the index it goes to.</summary>
    Duplicate,

    /// <summary>An object moved: the index it goes to.</summary>
    Move,

    /// <summary>A sub-object moved: the sub-index it goes to.</summary>
    MoveSubObject,
}

/// <summary>
/// The form in the object dictionary that asks for what a new object, sub-object, duplicate or move
/// needs. The document that opens it makes the change.
/// </summary>
public sealed partial class StructureFormViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly Func<ILocalizer, string> _title;
    private readonly Action<StructureFormViewModel> _submit;
    private readonly Action _cancel;

    // For the form of a new object: the data type the elements of the ARRAY at the typed index have.
    private readonly Func<string, ushort?>? _elementTypeOf;

    // The data type that is not the user's to choose; null while it is.
    private ushort? _fixedDataType;

    // What the user chose, kept while another type is fixed.
    private string _chosenDataType = ObjectDescriptions.DataType(CanOpenDataType.Unsigned32);

    // How the message is written; kept so that it follows a language change.
    private Func<ILocalizer, string>? _error;

    internal StructureFormViewModel(
        StructureFormKind kind,
        ILocalizer localizer,
        Func<ILocalizer, string> title,
        Action<StructureFormViewModel> submit,
        Action cancel,
        ushort? fixedDataType = null,
        Func<string, ushort?>? elementTypeOf = null)
    {
        Kind = kind;
        _localizer = localizer;
        _title = title;
        _submit = submit;
        _cancel = cancel;
        _fixedDataType = fixedDataType;
        _elementTypeOf = elementTypeOf;
        Title = title(localizer);
    }

    /// <summary>What the form asks for.</summary>
    public StructureFormKind Kind { get; }

    /// <summary>"Add object", "Add sub-object to 0x1018", …</summary>
    [ObservableProperty]
    public partial string Title { get; private set; }

    /// <summary>The label of the index box: an index, a new index or a new sub-index.</summary>
    public string IndexLabel => _localizer[Kind switch
    {
        StructureFormKind.AddObject => "Detail_Index",
        StructureFormKind.MoveSubObject => "Form_SubIndex",
        _ => "Form_NewIndex",
    }];

    /// <summary>What the empty index box says can be typed.</summary>
    public string IndexPlaceholder => _localizer[Kind switch
    {
        StructureFormKind.AddObject => "Form_AddIndexPlaceholder",
        StructureFormKind.MoveSubObject => "Form_SubIndexPlaceholder",
        _ => "Form_IndexPlaceholder",
    }];

    /// <summary>The text of the button that confirms.</summary>
    public string SubmitText => _localizer[Kind switch
    {
        StructureFormKind.Duplicate => "Form_DuplicateButton",
        StructureFormKind.Move or StructureFormKind.MoveSubObject => "Form_MoveButton",
        _ => "Form_Add",
    }];

    /// <summary>Whether the form asks for an index or a sub-index.</summary>
    public bool ShowIndex => Kind != StructureFormKind.AddSubObject;

    /// <summary>Whether the form asks for a name.</summary>
    public bool ShowName => Kind is StructureFormKind.AddObject or StructureFormKind.AddSubObject;

    /// <summary>
    /// Whether the form asks for the object type: not for a sub-object. A type chosen before the
    /// colon was typed is not used.
    /// </summary>
    public bool ShowObjectType => Kind == StructureFormKind.AddObject && !NamesSubObject;

    /// <summary>Whether the form asks for a data type: for a VAR and for a sub-object.</summary>
    public bool ShowDataType => Kind == StructureFormKind.AddSubObject
        || (Kind == StructureFormKind.AddObject && (NamesSubObject || ObjectType == CanOpenObjectType.Var));

    /// <summary><see langword="false"/> for an element of an ARRAY, which has the data type of the others.</summary>
    public bool CanChooseDataType => _fixedDataType is null;

    /// <summary>The index, or for a moved sub-object the sub-index, as typed, hexadecimal.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowObjectType))]
    [NotifyPropertyChangedFor(nameof(ShowDataType))]
    public partial string IndexText { get; set; } = string.Empty;

    /// <summary>The name as typed.</summary>
    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    /// <summary><c>VAR</c>, <c>ARRAY</c>, <c>RECORD</c>: protocol terms.</summary>
    public IReadOnlyList<string> ObjectTypes { get; } = [.. ObjectStructure.NewObjectTypes.Select(ObjectDescriptions.ObjectType)];

    /// <summary>The object type chosen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDataType))]
    public partial string SelectedObjectType { get; set; } = ObjectDescriptions.ObjectType(CanOpenObjectType.Var);

    /// <summary>The CiA 301 names of the data types to choose from.</summary>
    public IReadOnlyList<string> DataTypes
        => _fixedDataType is { } only && !ObjectStructure.NewDataTypes.Contains(only)
            ? [ObjectDescriptions.DataType(only), .. BasicDataTypes]
            : BasicDataTypes;

    /// <summary>The data type chosen, or the one that is fixed.</summary>
    public string SelectedDataType
    {
        get => _fixedDataType is { } only ? ObjectDescriptions.DataType(only) : _chosenDataType;
        set
        {
            // A combo box sets null while its items are replaced.
            if (value is not null && _fixedDataType is null)
            {
                SetProperty(ref _chosenDataType, value);
            }
        }
    }

    /// <summary>The message that refuses the input; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorText { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> while the form shows a message.</summary>
    public bool HasError => ErrorText.Length > 0;

    // Whether something was typed that closing the form would drop.
    internal bool HasTypedText => IndexText.Length > 0 || Name.Length > 0;

    /// <summary>The code of <see cref="SelectedObjectType"/>.</summary>
    internal byte ObjectType => ObjectStructure.NewObjectTypes.FirstOrDefault(t => ObjectDescriptions.ObjectType(t) == SelectedObjectType);

    /// <summary>The index of <see cref="SelectedDataType"/>.</summary>
    internal ushort DataType
        => _fixedDataType ?? ObjectStructure.NewDataTypes.FirstOrDefault(t => ObjectDescriptions.DataType(t) == SelectedDataType);

    private static IReadOnlyList<string> BasicDataTypes { get; } = [.. ObjectStructure.NewDataTypes.Select(t => ObjectDescriptions.DataType(t))];

    // Whether the form of a new object is to add a sub-object: the index box holds index:sub-index.
    private bool NamesSubObject => Kind == StructureFormKind.AddObject && StructureInput.SplitAddress(IndexText) is not null;

    internal bool TryGetIndex(DeviceDocument document, out ushort index)
    {
        (IndexProblem problem, index) = StructureInput.CheckIndex(IndexText, document);
        SetError(problem switch
        {
            IndexProblem.None => null,
            IndexProblem.NotAnIndex => l => l["Form_Error_NotAnIndex"],
            IndexProblem.OutOfRange => l => l["Form_Error_IndexRange"],
            IndexProblem.Exists => l => l["Form_Error_IndexExists"],
            _ => l => l["Form_Error_IndexInFile"],
        });
        return problem == IndexProblem.None;
    }

    /// <summary>Checks a typed <c>index:sub-index</c> for a new sub-object; the parts are those of <see cref="StructureInput.SplitAddress"/>.</summary>
    internal bool TryGetNewSubObject(
        DeviceDocument document, string indexText, string subIndexText, [NotNullWhen(true)] out CanOpenObject? target, out byte subIndex)
    {
        (TargetProblem problem, ushort index, target) = StructureInput.CheckTarget(indexText, document);
        subIndex = 0;
        string address = ObjectDescriptions.Index(index);
        string type = target is null ? string.Empty : ObjectDescriptions.ObjectType(target.ObjectType);
        SetError(problem switch
        {
            TargetProblem.None => null,
            TargetProblem.NotAnIndex => l => l["Form_Error_NotAnIndex"],
            TargetProblem.OutOfRange => l => l["Form_Error_IndexRange"],
            TargetProblem.Missing => l => l.Format("Form_Error_NoObject", address),
            TargetProblem.NoSubObjects => l => l.Format("Form_Error_NoSubObjects", address, type),
            _ => l => l.Format("Form_Error_CompactObject", address),
        });
        return problem == TargetProblem.None && target is not null && TryGetSubIndex(subIndexText, document, target, out subIndex);
    }

    internal bool TryGetSubIndex(DeviceDocument document, CanOpenObject target, out byte subIndex)
        => TryGetSubIndex(IndexText, document, target, out subIndex);

    internal bool TryGetName(out string name)
    {
        ValueInputResult result = StructureInput.CheckName(Name);
        name = result.Value ?? string.Empty;
        SetError(result.Problem switch
        {
            ValueInputProblem.None => null,
            ValueInputProblem.NotSingleLine => l => l["Edit_Error_SingleLine"],
            _ => l => l["Edit_Error_NameRequired"],
        });
        return result.IsValid;
    }

    private bool TryGetSubIndex(string text, DeviceDocument document, CanOpenObject target, out byte subIndex)
    {
        (SubIndexProblem problem, subIndex) = StructureInput.CheckSubIndex(text, document, target);
        SetError(problem switch
        {
            SubIndexProblem.None => null,
            SubIndexProblem.NotASubIndex => l => l["Form_Error_NotASubIndex"],
            SubIndexProblem.OutOfRange => l => l["Form_Error_SubIndexRange"],
            SubIndexProblem.Exists => l => l["Form_Error_SubIndexExists"],
            _ => l => l["Form_Error_SubIndexInFile"],
        });
        return problem == SubIndexProblem.None;
    }

    // The elements of an ARRAY share their data type: it is shown and cannot be changed while the
    // index box names one.
    partial void OnIndexTextChanged(string value)
    {
        if (_elementTypeOf is null)
        {
            return;
        }

        ushort? elementType = StructureInput.SplitAddress(value) is { } address ? _elementTypeOf(address.Index) : null;
        if (elementType == _fixedDataType)
        {
            return;
        }

        _fixedDataType = elementType;
        OnPropertyChanged(nameof(DataTypes));
        OnPropertyChanged(nameof(SelectedDataType));
        OnPropertyChanged(nameof(CanChooseDataType));
    }

    internal void Relocalize()
    {
        Title = _title(_localizer);
        OnPropertyChanged(nameof(IndexLabel));
        OnPropertyChanged(nameof(IndexPlaceholder));
        OnPropertyChanged(nameof(SubmitText));
        SetError(_error);
    }

    /// <summary>Checks the input and makes the change; a refused input keeps the form open with a message.</summary>
    [RelayCommand]
    private void Submit() => _submit(this);

    /// <summary>Closes the form.</summary>
    [RelayCommand]
    private void Cancel() => _cancel();

    private void SetError(Func<ILocalizer, string>? error)
    {
        _error = error;
        ErrorText = error?.Invoke(_localizer) ?? string.Empty;
    }
}

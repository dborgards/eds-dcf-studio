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
    /// <summary>A new object: index, name, object type and, for a VAR, data type.</summary>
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

    // How the message is written; kept so that it follows a language change.
    private Func<ILocalizer, string>? _error;

    internal StructureFormViewModel(
        StructureFormKind kind,
        ILocalizer localizer,
        Func<ILocalizer, string> title,
        Action<StructureFormViewModel> submit,
        Action cancel,
        ushort? fixedDataType = null)
    {
        Kind = kind;
        _localizer = localizer;
        _title = title;
        _submit = submit;
        _cancel = cancel;
        CanChooseDataType = fixedDataType is null;

        ushort[] types = fixedDataType is { } only && !ObjectStructure.NewDataTypes.Contains(only)
            ? [only, .. ObjectStructure.NewDataTypes]
            : [.. ObjectStructure.NewDataTypes];
        DataTypes = [.. types.Select(t => ObjectDescriptions.DataType(t))];
        _dataTypeIndexes = types;
        SelectedDataType = ObjectDescriptions.DataType(fixedDataType ?? CanOpenDataType.Unsigned32);
        Title = title(localizer);
    }

    private readonly ushort[] _dataTypeIndexes;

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
    public string IndexPlaceholder
        => _localizer[Kind == StructureFormKind.MoveSubObject ? "Form_SubIndexPlaceholder" : "Form_IndexPlaceholder"];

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

    /// <summary>Whether the form asks for the object type.</summary>
    public bool ShowObjectType => Kind == StructureFormKind.AddObject;

    /// <summary>Whether the form asks for a data type: for a VAR and for a sub-object.</summary>
    public bool ShowDataType => Kind == StructureFormKind.AddSubObject
        || (Kind == StructureFormKind.AddObject && ObjectType == CanOpenObjectType.Var);

    /// <summary><see langword="false"/> for an element of an ARRAY, which has the data type of the others.</summary>
    public bool CanChooseDataType { get; }

    /// <summary>The index, or for a moved sub-object the sub-index, as typed, hexadecimal.</summary>
    [ObservableProperty]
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
    public IReadOnlyList<string> DataTypes { get; }

    /// <summary>The data type chosen.</summary>
    [ObservableProperty]
    public partial string SelectedDataType { get; set; }

    /// <summary>The message that refuses the input; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorText { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> while the form shows a message.</summary>
    public bool HasError => ErrorText.Length > 0;

    /// <summary>The code of <see cref="SelectedObjectType"/>.</summary>
    internal byte ObjectType => ObjectStructure.NewObjectTypes.FirstOrDefault(t => ObjectDescriptions.ObjectType(t) == SelectedObjectType);

    /// <summary>The index of <see cref="SelectedDataType"/>.</summary>
    internal ushort DataType => _dataTypeIndexes.FirstOrDefault(t => ObjectDescriptions.DataType(t) == SelectedDataType);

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

    internal bool TryGetSubIndex(DeviceDocument document, CanOpenObject target, out byte subIndex)
    {
        (SubIndexProblem problem, subIndex) = StructureInput.CheckSubIndex(IndexText, document, target);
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

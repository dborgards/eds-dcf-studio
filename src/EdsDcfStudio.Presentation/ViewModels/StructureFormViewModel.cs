using System.Diagnostics.CodeAnalysis;
using System.Globalization;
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
    /// A new object: index, name, object type and, for a VAR or DEFTYPE, data type. Or, where the index is typed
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

    /// <summary>Copies of several objects: the index the first goes to; the others keep their distance.</summary>
    DuplicateSeveral,

    /// <summary>Several objects moved: the index the first goes to; the others keep their distance.</summary>
    MoveSeveral,

    /// <summary>Several sub-objects of one object moved: the sub-index the first goes to; the others keep their distance.</summary>
    MoveSubObjects,

    /// <summary>New names for several objects and sub-objects: the pattern they are made from.</summary>
    Rename,

    /// <summary>Copied objects whose indexes are taken: the index the first of them goes to.</summary>
    Paste,
}

/// <summary>
/// The form in the object dictionary that asks for what a new object, sub-object, duplicate or move
/// needs, where copied objects go, or the new names of several rows. The document that opens it makes the change.
/// </summary>
public sealed partial class StructureFormViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly Func<ILocalizer, string> _title;
    private readonly Func<ILocalizer, string>? _warning;
    private readonly Func<ILocalizer, string>? _hint;
    private readonly string _suggestion;
    private readonly Action<StructureFormViewModel> _submit;
    private readonly Action _cancel;

    // Runs the checks of a submit again, without making the change.
    private readonly Action<StructureFormViewModel> _check;

    // For the form of a new object: the document, to look up what index:sub-index names.
    private readonly DeviceDocument? _addingTo;

    // The object type of what is duplicated or moved; null in the other forms.
    private readonly byte? _sourceType;

    // Whether input was refused; from then on the message follows what is typed.
    private bool _refused;

    // What index:sub-index would add, while it can be added.
    private (CanOpenObject Parent, byte SubIndex)? _target;

    // The data type that is not the user's to choose; null while it is.
    private ushort? _fixedDataType;

    // The data types of the file itself, which a member of a DEFSTRUCT can have besides the basic ones.
    private (string Name, ushort Code)[] _ownDataTypes = [];

    // One list for as long as the choice is the same: a combo box drops its selection when it gets another.
    private IReadOnlyList<string> _choosableDataTypes = BasicDataTypes;

    // The name the form opened with.
    private readonly string _givenName;

    // The object index:sub-index names, when it can take sub-objects.
    private ushort? _parentIndex;

    // What the user chose, kept while another type is fixed.
    private string _chosenDataType = ObjectDescriptions.DataType(CanOpenDataType.Unsigned32);

    // How the message is written; kept so that it follows a language change.
    private Func<ILocalizer, string>? _error;

    internal StructureFormViewModel(
        StructureFormKind kind,
        ILocalizer localizer,
        Func<ILocalizer, string> title,
        Action<StructureFormViewModel> submit,
        Action<StructureFormViewModel> check,
        Action cancel,
        ushort? fixedDataType = null,
        DeviceDocument? addingTo = null,
        Func<ILocalizer, string>? warning = null,
        string name = "",
        Func<ILocalizer, string>? hint = null,
        string suggestion = "",
        byte? sourceType = null)
    {
        Kind = kind;
        _localizer = localizer;
        _title = title;
        _submit = submit;
        _check = check;
        _cancel = cancel;
        _fixedDataType = fixedDataType;
        _addingTo = addingTo;
        _warning = warning;
        _hint = hint;
        _suggestion = suggestion;
        _givenName = name;
        Name = name;
        _sourceType = sourceType;
        Title = title(localizer);
        TargetText = hint?.Invoke(localizer) ?? string.Empty;
        IndexText = suggestion;
    }

    // The object a sub-object is added to, where the form is opened for one.
    internal (DeviceDocument Document, CanOpenObject Object) Parent
    {
        init => SetOwnDataTypes(OwnDataTypes(value.Document, value.Object));
    }

    private void SetOwnDataTypes((string Name, ushort Code)[] types)
    {
        _ownDataTypes = types;
        _choosableDataTypes = types.Length == 0 ? BasicDataTypes : [.. BasicDataTypes, .. types.Select(t => t.Name)];
    }

    private static (string Name, ushort Code)[] OwnDataTypes(DeviceDocument document, CanOpenObject? parent)
        => parent?.ObjectType == CanOpenObjectType.DefStruct
            ? [.. StructureDefinition.TypeChoices(document, parent).Except(ObjectStructure.NewDataTypes).Select(t => (StructureDefinition.TypeName(document, t), t))]
            : [];

    /// <summary>What the form asks for.</summary>
    public StructureFormKind Kind { get; }

    /// <summary>Whether the form is about several selected rows; it closes when others are selected.</summary>
    internal bool IsForSeveral => Kind is StructureFormKind.DuplicateSeveral or StructureFormKind.MoveSeveral
        or StructureFormKind.MoveSubObjects or StructureFormKind.Rename;

    // The address of the first of several entries, whose new place the index box asks for.
    internal string IndexOf { get; init; } = string.Empty;

    // What the change will do, as far as the input is accepted.
    internal Func<StructureFormViewModel, string>? Preview { get; init; }

    /// <summary>The first new addresses or names, one on each line; empty where the form shows none or the input is not accepted.</summary>
    public string PreviewText => Preview?.Invoke(this) ?? string.Empty;

    /// <summary><see langword="true"/> while <see cref="PreviewText"/> has something to show.</summary>
    public bool HasPreview => PreviewText.Length > 0;

    /// <summary>
    /// "Add object", "Add sub-object to 0x1018", … The form of a new object takes the latter while
    /// its index box holds <c>index:sub-index</c> of an ARRAY or RECORD.
    /// </summary>
    [ObservableProperty]
    public partial string Title { get; private set; }

    /// <summary>The label of the index box: an index, a new index or a new sub-index.</summary>
    public string IndexLabel => Kind switch
    {
        StructureFormKind.AddObject => _localizer["Detail_Index"],
        StructureFormKind.MoveSubObject => _localizer["Form_SubIndex"],
        StructureFormKind.MoveSubObjects => _localizer.Format("Form_FirstSubIndex", IndexOf),
        StructureFormKind.DuplicateSeveral or StructureFormKind.MoveSeveral => _localizer.Format("Form_FirstIndex", IndexOf),
        _ => _localizer["Form_NewIndex"],
    };

    /// <summary>What the empty index box says can be typed.</summary>
    public string IndexPlaceholder => _localizer[Kind switch
    {
        StructureFormKind.MoveSubObject or StructureFormKind.MoveSubObjects => "Form_SubIndexPlaceholder",
        _ when ObjectStructure.DefinesDataType(_sourceType ?? ObjectType) => "Form_DataTypeIndexPlaceholder",
        StructureFormKind.AddObject => "Form_AddIndexPlaceholder",
        _ => "Form_IndexPlaceholder",
    }];

    /// <summary>The text of the button that confirms.</summary>
    public string SubmitText => _localizer[Kind switch
    {
        StructureFormKind.Duplicate or StructureFormKind.DuplicateSeveral => "Form_DuplicateButton",
        StructureFormKind.Move or StructureFormKind.MoveSubObject or StructureFormKind.MoveSeveral or StructureFormKind.MoveSubObjects => "Form_MoveButton",
        StructureFormKind.Rename => "Form_RenameButton",
        StructureFormKind.Paste => "Form_PasteButton",
        _ => "Form_Add",
    }];

    /// <summary>Whether the form asks for an index or a sub-index.</summary>
    public bool ShowIndex => Kind is not (StructureFormKind.AddSubObject or StructureFormKind.Rename);

    /// <summary>Whether the form adds a new object, which could be taken from elsewhere instead.</summary>
    public bool IsForObject => Kind == StructureFormKind.AddObject;

    /// <summary>Whether the form asks for a name.</summary>
    public bool ShowName => Kind is StructureFormKind.AddObject or StructureFormKind.AddSubObject or StructureFormKind.Rename;

    /// <summary>What can stand in the name box for several names; empty in the other forms.</summary>
    public string NameHint
        => Kind == StructureFormKind.Rename ? _localizer.Format("Form_RenameHint", NamePattern.OldName, NamePattern.Number) : string.Empty;

    /// <summary><see langword="true"/> when <see cref="NameHint"/> has something to say.</summary>
    public bool HasNameHint => Kind == StructureFormKind.Rename;

    /// <summary>
    /// Whether the form asks for the object type: not for a sub-object. A type chosen before the
    /// colon was typed is not used.
    /// </summary>
    public bool ShowObjectType => Kind == StructureFormKind.AddObject && !NamesSubObject;

    /// <summary>Whether the form asks for a data type: for a VAR, a DEFTYPE and a sub-object.</summary>
    public bool ShowDataType => Kind == StructureFormKind.AddSubObject
        || (Kind == StructureFormKind.AddObject && (NamesSubObject || ObjectType is CanOpenObjectType.Var or CanOpenObjectType.DefType));

    /// <summary><see langword="false"/> for an element of an ARRAY, which has the data type of the others.</summary>
    public bool CanChooseDataType => _fixedDataType is null;

    /// <summary>The index, or for a moved sub-object the sub-index, as typed, hexadecimal.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowObjectType))]
    [NotifyPropertyChangedFor(nameof(ShowDataType))]
    [NotifyPropertyChangedFor(nameof(PreviewText))]
    [NotifyPropertyChangedFor(nameof(HasPreview))]
    public partial string IndexText { get; set; } = string.Empty;

    /// <summary>The name as typed, or the pattern for several names.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewText))]
    [NotifyPropertyChangedFor(nameof(HasPreview))]
    public partial string Name { get; set; } = string.Empty;

    /// <summary>
    /// What <c>index:sub-index</c> will add, in words: the address as it is written, the sub-index
    /// in decimal where that differs, and the object's name; for copied objects, why the form asks.
    /// Empty while there is nothing to say.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTargetText))]
    public partial string TargetText { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> while <see cref="TargetText"/> has something to show.</summary>
    public bool HasTargetText => TargetText.Length > 0;

    /// <summary><c>VAR</c>, <c>ARRAY</c>, <c>RECORD</c>, <c>DOMAIN</c>, <c>DEFTYPE</c>, <c>DEFSTRUCT</c>: protocol terms.</summary>
    public IReadOnlyList<string> ObjectTypes { get; } = [.. ObjectStructure.NewObjectTypes.Select(ObjectDescriptions.ObjectType)];

    /// <summary>The object type chosen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDataType))]
    [NotifyPropertyChangedFor(nameof(IndexPlaceholder))]
    public partial string SelectedObjectType { get; set; } = ObjectDescriptions.ObjectType(CanOpenObjectType.Var);

    /// <summary>The CiA 301 names of the data types to choose from.</summary>
    public IReadOnlyList<string> DataTypes
        => _fixedDataType is { } only && !ObjectStructure.NewDataTypes.Contains(only)
            ? [ObjectDescriptions.DataType(only), .. BasicDataTypes]
            : _choosableDataTypes;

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

    /// <summary>What the user should know before confirming: the references that will not follow a move. Empty for none.</summary>
    public string WarningText => _warning?.Invoke(_localizer) ?? string.Empty;

    /// <summary><see langword="true"/> when <see cref="WarningText"/> has something to show.</summary>
    public bool HasWarning => _warning is not null;

    // Whether something was typed that closing the form would drop.
    internal bool HasTypedText => !string.Equals(IndexText, _suggestion, StringComparison.Ordinal) || !string.Equals(Name, _givenName, StringComparison.Ordinal);

    /// <summary>The code of <see cref="SelectedObjectType"/>.</summary>
    internal byte ObjectType => ObjectStructure.NewObjectTypes.FirstOrDefault(t => ObjectDescriptions.ObjectType(t) == SelectedObjectType);

    /// <summary>The index of <see cref="SelectedDataType"/>.</summary>
    internal ushort DataType
        => _fixedDataType ?? (Array.Find(_ownDataTypes, t => t.Name == SelectedDataType) is { Name: not null } own
            ? own.Code
            : ObjectStructure.NewDataTypes.FirstOrDefault(t => ObjectDescriptions.DataType(t) == SelectedDataType));

    private static IReadOnlyList<string> BasicDataTypes { get; } = [.. ObjectStructure.NewDataTypes.Select(t => ObjectDescriptions.DataType(t))];

    // Whether the form of a new object is to add a sub-object: the index box holds index:sub-index.
    private bool NamesSubObject => Kind == StructureFormKind.AddObject && StructureInput.SplitAddress(IndexText) is not null;

    internal bool TryGetIndex(DeviceDocument document, byte objectType, out ushort index)
    {
        (IndexProblem problem, index) = StructureInput.CheckIndex(IndexText, document, objectType);
        SetError(Refusal(problem, objectType));
        return problem == IndexProblem.None;
    }

    /// <summary>Checks the typed index for the first of several copied objects, and those the others get with it.</summary>
    internal bool TryGetPasteIndex(DeviceDocument document, DeviceDocument objects, out ushort first)
    {
        (IndexProblem problem, first) = StructureInput.ParseIndex(IndexText);
        if (problem == IndexProblem.None)
        {
            (problem, int about) = ObjectClipboard.Check(document, objects, first);
            if (problem != IndexProblem.None && about != first)
            {
                string address = $"0x{about:X4}";
                SetError(l => l.Format("Form_Error_PasteOther", address));
                return false;
            }
        }

        SetError(Refusal(problem, objects.ObjectDictionary.Objects[ObjectClipboard.FirstIndex(objects)].ObjectType));
        return problem == IndexProblem.None;
    }

    // The index for the first of several objects; the message names the index that cannot be used.
    internal bool TryGetFirstIndex(DeviceDocument document, IReadOnlyList<EntryAddress> objects, bool moves, out int first)
    {
        (IndexProblem problem, first, byte objectType) = StructureBatch.CheckIndexes(IndexText, document, objects, moves);
        SetError(At(Refusal(problem, objectType), problem == IndexProblem.NotAnIndex ? null : $"0x{first:X4}"));
        return problem == IndexProblem.None;
    }

    // The sub-index for the first of several sub-objects.
    internal bool TryGetFirstSubIndex(DeviceDocument document, IReadOnlyList<EntryAddress> subObjects, out int first)
    {
        (SubIndexProblem problem, first) = StructureBatch.CheckSubIndexes(IndexText, document, subObjects);
        SetError(At(Refusal(problem), problem == SubIndexProblem.NotASubIndex ? null : $"0x{first:X2}"));
        return problem == SubIndexProblem.None;
    }

    // The names the pattern gives the rows, in their order.
    internal bool TryGetNames(IReadOnlyList<ObjectEntryViewModel> rows, out IReadOnlyList<string> names)
    {
        ValueInputResult[] results = [.. rows.Select((r, i) => StructureInput.CheckName(NamePattern.Name(Name, r.Name, i + 1)))];
        names = [.. results.Select(r => r.Value ?? string.Empty)];
        int refused = Array.FindIndex(results, r => !r.IsValid);
        SetError(refused < 0 ? null : At(Refusal(results[refused].Problem), rows[refused].FullAddress));
        return refused < 0;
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
            _ when ObjectStructure.CanExpandCompactObject(document, target!) => l => l.Format("Form_Error_CompactObjectExpand", address),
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
        SetError(Refusal(result.Problem));
        return result.IsValid;
    }

    private static Func<ILocalizer, string>? Refusal(IndexProblem problem, byte objectType) => problem switch
    {
        IndexProblem.None => null,
        IndexProblem.NotAnIndex => l => l["Form_Error_NotAnIndex"],
        IndexProblem.OutOfRange when ObjectStructure.DefinesDataType(objectType)
            => l => l.Format("Form_Error_DataTypeIndexRange", ObjectDescriptions.ObjectType(objectType)),
        IndexProblem.OutOfRange => l => l["Form_Error_IndexRange"],
        IndexProblem.Exists => l => l["Form_Error_IndexExists"],
        IndexProblem.KeepsValues => l => l["Form_Error_IndexKeepsValues"],
        _ => l => l["Form_Error_IndexInFile"],
    };

    private static Func<ILocalizer, string>? Refusal(SubIndexProblem problem) => problem switch
    {
        SubIndexProblem.None => null,
        SubIndexProblem.NotASubIndex => l => l["Form_Error_NotASubIndex"],
        SubIndexProblem.OutOfRange => l => l["Form_Error_SubIndexRange"],
        SubIndexProblem.Exists => l => l["Form_Error_SubIndexExists"],
        _ => l => l["Form_Error_SubIndexInFile"],
    };

    private static Func<ILocalizer, string>? Refusal(ValueInputProblem problem) => problem switch
    {
        ValueInputProblem.None => null,
        ValueInputProblem.NotSingleLine => l => l["Edit_Error_SingleLine"],
        _ => l => l["Edit_Error_NameRequired"],
    };

    // Among several, the message says which one it is about.
    private static Func<ILocalizer, string>? At(Func<ILocalizer, string>? refusal, string? address)
        => refusal is null || address is null ? refusal : l => $"{address}: {refusal(l)}";

    private bool TryGetSubIndex(string text, DeviceDocument document, CanOpenObject target, out byte subIndex)
    {
        (SubIndexProblem problem, subIndex) = StructureInput.CheckSubIndex(text, document, target);
        SetError(Refusal(problem));
        return problem == SubIndexProblem.None;
    }

    partial void OnIndexTextChanged(string value)
    {
        if (_addingTo is { } document)
        {
            FollowTarget(value, document);
        }

        CheckAgain();
    }

    partial void OnNameChanged(string value) => CheckAgain();

    // Whether an index can be used depends on the object type.
    partial void OnSelectedObjectTypeChanged(string value) => CheckAgain();

    private void CheckAgain()
    {
        if (_refused)
        {
            _check(this);
        }
    }

    // Looks up what index:sub-index names, for the title, the line below the box and the data type:
    // the elements of an ARRAY share theirs, so it is shown and cannot be changed while the index
    // box names one.
    private void FollowTarget(string value, DeviceDocument document)
    {
        CanOpenObject? parent = null;
        _target = null;
        if (StructureInput.SplitAddress(value) is { } address
            && StructureInput.CheckTarget(address.Index, document) is { Problem: TargetProblem.None, Target: { } found })
        {
            parent = found;
            if (StructureInput.CheckSubIndex(address.SubIndex, document, found) is { Problem: SubIndexProblem.None, SubIndex: var subIndex })
            {
                _target = (found, subIndex);
            }
        }

        _parentIndex = parent?.Index;
        DescribeTarget();

        ushort? elementType = parent is null ? null : ObjectStructure.ElementDataType(parent);
        (string Name, ushort Code)[] own = OwnDataTypes(document, parent);
        if (elementType == _fixedDataType && own.SequenceEqual(_ownDataTypes))
        {
            return;
        }

        if (_fixedDataType is null && Array.Exists(_ownDataTypes, t => t.Name == _chosenDataType) && !Array.Exists(own, t => t.Name == _chosenDataType))
        {
            // Said before the list goes: a combo box is left empty when its selection is not in the new one.
            SelectedDataType = ObjectDescriptions.DataType(CanOpenDataType.Unsigned32);
        }

        _fixedDataType = elementType;
        SetOwnDataTypes(own);
        OnPropertyChanged(nameof(DataTypes));
        OnPropertyChanged(nameof(SelectedDataType));
        OnPropertyChanged(nameof(CanChooseDataType));
    }

    private void DescribeTarget()
    {
        Title = _parentIndex is { } index
            ? _localizer.Format("Form_AddSubObject", ObjectDescriptions.Index(index))
            : _title(_localizer);

        if (_target is not { } target)
        {
            TargetText = _hint?.Invoke(_localizer) ?? string.Empty;
            return;
        }

        string address = string.Create(CultureInfo.InvariantCulture, $"{ObjectDescriptions.Index(target.Parent.Index)}:{target.SubIndex:X2}");

        // Up to 09 both notations read the same.
        TargetText = target.SubIndex > 9
            ? _localizer.Format("Form_SubObjectTargetDecimal", address, target.Parent.ParameterName, target.SubIndex)
            : _localizer.Format("Form_SubObjectTarget", address, target.Parent.ParameterName);
    }

    internal void Relocalize()
    {
        DescribeTarget();
        OnPropertyChanged(nameof(IndexLabel));
        OnPropertyChanged(nameof(IndexPlaceholder));
        OnPropertyChanged(nameof(SubmitText));
        OnPropertyChanged(nameof(WarningText));
        OnPropertyChanged(nameof(NameHint));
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
        _refused |= error is not null;
        _error = error;
        ErrorText = error?.Invoke(_localizer) ?? string.Empty;
    }
}

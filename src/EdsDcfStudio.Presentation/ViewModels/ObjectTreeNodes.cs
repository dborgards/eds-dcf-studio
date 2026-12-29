using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>A node of the object dictionary tree: an area, an object or a sub-object.</summary>
public abstract partial class ObjectTreeNodeViewModel : ObservableObject
{
    /// <summary>The nodes below this one.</summary>
    public ObservableCollection<ObjectTreeNodeViewModel> Children { get; } = [];

    /// <summary>Whether the node shows its children.</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>
    /// The findings of severity error at this node: for an object its own and those of its
    /// sub-objects, for an area those of every object below it.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasErrors))]
    [NotifyPropertyChangedFor(nameof(HasFindings))]
    [NotifyPropertyChangedFor(nameof(HasOnlyWarnings))]
    public partial int ErrorCount { get; private set; }

    /// <summary>The findings that are not errors; counted like <see cref="ErrorCount"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWarnings))]
    [NotifyPropertyChangedFor(nameof(HasFindings))]
    [NotifyPropertyChangedFor(nameof(HasOnlyWarnings))]
    public partial int WarningCount { get; private set; }

    /// <summary>The counts as text ("1 errors, 2 warnings"), for a tooltip; empty without findings.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    public partial string FindingsText { get; private set; } = string.Empty;

    /// <summary>What a screen reader says for the node in the tree.</summary>
    public abstract string AccessibleName { get; }

    /// <summary><see langword="true"/> when at least one finding is an error.</summary>
    public bool HasErrors => ErrorCount > 0;

    /// <summary><see langword="true"/> when at least one finding is not an error.</summary>
    public bool HasWarnings => WarningCount > 0;

    /// <summary><see langword="true"/> when there is any finding.</summary>
    public bool HasFindings => ErrorCount + WarningCount > 0;

    /// <summary><see langword="true"/> when there are findings and none is an error; the mark is the warning's then.</summary>
    public bool HasOnlyWarnings => WarningCount > 0 && ErrorCount == 0;

    /// <summary>Takes the counts of the last validation and renders their text.</summary>
    internal void SetFindingCounts(int errors, int warnings, ILocalizer localizer)
    {
        ErrorCount = errors;
        WarningCount = warnings;
        RelocalizeFindings(localizer);
    }

    /// <summary>Renders <see cref="FindingsText"/> again, after the counts or the language changed.</summary>
    internal void RelocalizeFindings(ILocalizer localizer)
        => FindingsText = HasFindings ? localizer.Format("Issues_Summary", ErrorCount, WarningCount) : string.Empty;
}

/// <summary>Groups the objects of one <see cref="ObjectArea"/>.</summary>
public sealed partial class ObjectAreaViewModel : ObjectTreeNodeViewModel
{
    public ObjectAreaViewModel(ObjectArea area, string title)
    {
        Area = area;
        Title = title;
        IsExpanded = true;
    }

    /// <summary>The index range this node stands for.</summary>
    public ObjectArea Area { get; }

    /// <summary>The area's name in the current UI language.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    public partial string Title { get; set; }

    /// <inheritdoc />
    public override string AccessibleName => SpokenText.Join(Title, FindingsText);

    /// <summary>The resource key of the area's name.</summary>
    public string TitleKey => $"Area_{Area}";

    /// <summary>The area's name as an identifier (<c>Communication</c>), for styling by area.</summary>
    public string AreaName => Area.ToString();
}

/// <summary>
/// What an entry needs from its document and the application to show values in context, to
/// copy itself and, in an editable document, to be changed.
/// </summary>
/// <param name="Localizer">Renders the translated parts of an entry.</param>
/// <param name="Clipboard">Receives what the copy commands produce.</param>
/// <param name="NodeId">
/// The node-ID of a DCF's <c>[DeviceComissioning]</c> section, to resolve <c>$NODEID</c>
/// expressions; <see langword="null"/> for an EDS or XDD, which has none. Asked each time it is
/// needed, because it can be changed.
/// </param>
/// <param name="History">
/// Where the entry's changes go. The entry cannot be changed while <see cref="EditHistory.IsEditable"/>
/// is <see langword="false"/> (another tab overwrites its file), and never when this is <see langword="null"/>.
/// </param>
/// <param name="IsConfiguration">Whether the document is a DCF or XDC, whose entries carry a configured value.</param>
public sealed record ObjectEntryContext(ILocalizer Localizer, IClipboardService Clipboard, Func<byte?> NodeId, EditHistory? History = null, bool IsConfiguration = false)
{
    /// <summary>
    /// What a save of the document writes, by its format; asked each time, as a new EDS can become
    /// an XDD. Those of an EDS unless set.
    /// </summary>
    public Func<EditRules> Rules { get; init; } = () => EditRules.For(DeviceDescriptionFormat.Eds);

    /// <summary>
    /// Whether the device has SRDOs. Only then an entry offers <c>SRDOMapping</c> and
    /// <c>InvertedSRAD</c> where the file does not have them; most devices never need them.
    /// </summary>
    public Func<bool> HasSrdos { get; init; } = () => false;

    /// <summary>Whether a save writes a change of an object's links.</summary>
    public Func<CanOpenObject, bool> CanEditLinks { get; init; } = _ => false;

    /// <summary>The change that gives an object other links.</summary>
    public Func<CanOpenObject, IReadOnlyList<ushort>, (Action Apply, Action Revert)>? ChangeLinks { get; init; }

    /// <summary>Called when a text box of an entry opens or closes.</summary>
    public Action? EditingChanged { get; init; }

    /// <summary>
    /// Applies the text box that is open elsewhere in the document, before one of an entry opens;
    /// <see langword="false"/> when it stays open because its text is invalid.
    /// </summary>
    public Func<bool>? CommitOtherEditing { get; init; }

    /// <summary>
    /// The name of an object of the document, for an entry that refers to it;
    /// <see langword="null"/> when the dictionary has no such object.
    /// </summary>
    public Func<ushort, byte, string?>? NameOf { get; init; }

    /// <summary>Whether an entry can be given a sub-object, duplicated, moved or removed.</summary>
    public Func<ObjectEntryViewModel, StructureAction, bool>? Allows { get; init; }

    /// <summary>Whether the entry is one of several that are selected in the table.</summary>
    public Func<ObjectEntryViewModel, bool>? IsOneOfSeveral { get; init; }

    /// <summary>
    /// The addresses to copy for an entry that is one of several selected, one on each line;
    /// <see langword="null"/> for any other entry, which copies its own.
    /// </summary>
    public Func<ObjectEntryViewModel, string?>? SelectedAddresses { get; init; }

    /// <summary>Gives an entry a sub-object, duplicates, moves or removes it.</summary>
    public Action<ObjectEntryViewModel, StructureAction>? Structure { get; init; }

    /// <summary>The object types an entry can be given; empty when its type cannot be changed.</summary>
    public Func<ObjectEntryViewModel, IReadOnlyList<byte>>? ObjectTypeChoices { get; init; }

    /// <summary>The data types an entry can be given; empty when its data type cannot be changed.</summary>
    public Func<ObjectEntryViewModel, IReadOnlyList<ushort>>? DataTypeChoices { get; init; }

    /// <summary>The data types a member of a DEFSTRUCT can be given, with the names they show; empty for every other entry.</summary>
    public Func<ObjectEntryViewModel, IReadOnlyList<(string Name, ushort Code)>>? MemberTypeChoices { get; init; }

    /// <summary>Copies the object of an entry, or all selected ones when it is one of several, for pasting.</summary>
    public required Func<ObjectEntryViewModel, Task> CopyObjects { get; init; }

    /// <summary>Adds the copied objects to the document.</summary>
    public required Func<Task> PasteObjects { get; init; }

    /// <summary>Gives an entry's object another object type.</summary>
    public Action<ObjectEntryViewModel, byte>? ChangeObjectType { get; init; }

    /// <summary>Gives an entry, or the elements of an ARRAY, another data type.</summary>
    public Action<ObjectEntryViewModel, ushort>? ChangeDataType { get; init; }

    /// <summary>Gives a member of a DEFSTRUCT another data type.</summary>
    public Action<ObjectEntryViewModel, ushort>? ChangeMemberType { get; init; }
}

/// <summary>What can be done with an entry of the object dictionary besides changing its values.</summary>
public enum StructureAction
{
    /// <summary>Add a sub-object to the entry's object.</summary>
    AddSubObject,

    /// <summary>Copy the object to another index, or the sub-object to the next free sub-index.</summary>
    Duplicate,

    /// <summary>Move the object to another index, or the sub-object to another sub-index.</summary>
    Move,

    /// <summary>Remove the object or the sub-object.</summary>
    Remove,

    /// <summary>Give up the compact form of the entry's object, so that its sub-objects can be changed.</summary>
    Expand,

    /// <summary>Give several selected entries new names; the name of a single one is edited in place.</summary>
    Rename,
}

/// <summary>One object or sub-object, with its attributes rendered for display and, where allowed, for editing.</summary>
public sealed partial class ObjectEntryViewModel : ObjectTreeNodeViewModel
{
    // The access types a user can choose, in the order CiA 306 lists them; the filter shows them in the same order.
    private static readonly (string Keyword, AccessType Type)[] AccessChoiceTable =
    [
        ("ro", AccessType.ReadOnly),
        ("wo", AccessType.WriteOnly),
        ("rw", AccessType.ReadWrite),
        ("rwr", AccessType.ReadWriteInput),
        ("rww", AccessType.ReadWriteOutput),
        ("const", AccessType.Constant),
    ];

    private readonly ObjectEntryContext _context;
    private readonly CanOpenObject? _object;
    private readonly CanOpenSubObject? _sub;
    private DataTypeLimits? _limits;

    // Kept by sub-object, so that one that is taken out and put back keeps its view model: the
    // history's changes hold on to it.
    private readonly Dictionary<CanOpenSubObject, ObjectEntryViewModel> _subEntries = new(ReferenceEqualityComparer.Instance);

    /// <summary>Creates the entry for an object and, below it, one for each of its sub-objects.</summary>
    public ObjectEntryViewModel(CanOpenObject source, ObjectEntryContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
        _object = source;
        Index = source.Index;
        ObjectType = ObjectDescriptions.ObjectType(source.ObjectType);
        Reload();
        Relocalize();

        SyncChildren();
    }

    private ObjectEntryViewModel(ObjectEntryViewModel parent, CanOpenSubObject source)
    {
        Parent = parent;
        _context = parent._context;
        _sub = source;
        Index = parent.Index;
        SubIndex = source.SubIndex;
        ObjectType = ObjectDescriptions.ObjectType(source.ObjectType);
        Reload();
        Relocalize();
    }

    public ushort Index { get; }

    /// <summary>The model object of the entry, or of the object a sub-object belongs to.</summary>
    internal CanOpenObject Model => _object ?? Parent!.Model;

    /// <summary><see langword="null"/> for an object, the sub-index for a sub-object.</summary>
    public byte? SubIndex { get; }

    public bool IsSubObject => SubIndex.HasValue;

    /// <summary>The object a sub-object belongs to; <see langword="null"/> for an object.</summary>
    public ObjectEntryViewModel? Parent { get; }

    /// <summary>The index range the entry lies in.</summary>
    public ObjectArea Area => ObjectAreas.Of(Index);

    /// <summary>The area's name as an identifier (<c>Communication</c>), for styling by area.</summary>
    public string AreaName => Area.ToString();

    /// <summary><c>0x1018</c> for an object, <c>0x01</c> for a sub-object (shown below its object).</summary>
    public string Address => SubIndex is { } sub ? ObjectDescriptions.SubIndex(sub) : ObjectDescriptions.Index(Index);

    public string IndexText => ObjectDescriptions.Index(Index);

    public string? SubIndexText => SubIndex is { } sub ? ObjectDescriptions.SubIndex(sub) : null;

    /// <summary>
    /// What follows the index in the heading of the details, so that both read as
    /// <see cref="FullAddress"/>: <c>:01</c> for a sub-object, nothing for an object.
    /// </summary>
    public string SubIndexSuffix => SubIndex is { } sub ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $":{sub:X2}") : string.Empty;

    /// <summary>The CiA 301 data type index, or <see langword="null"/> when the entry has none; values are checked against it.</summary>
    public ushort? DataTypeIndex { get; private set; }

    /// <summary><c>ParameterName</c>.</summary>
    public string Name { get; private set; } = string.Empty;

    public string ObjectType { get; }

    public string DataType { get; private set; } = string.Empty;

    /// <summary>The access type as CiA 306 writes it (<c>rww</c>); empty for an object that has sub-objects.</summary>
    public string Access { get; private set; } = string.Empty;

    public string? DefaultValue { get; private set; }

    public string? LowLimit { get; private set; }

    public string? HighLimit { get; private set; }

    public bool PdoMapping { get; private set; }

    /// <summary><c>SRDOMapping</c>: whether the entry can be mapped into an SRDO.</summary>
    public bool SrdoMapping { get; private set; }

    /// <summary><c>ObjFlags</c>; zero when the file has none.</summary>
    public uint ObjFlags { get; private set; }

    /// <summary>The configured value (<c>ParameterValue</c>); only DCF and XDC files carry one.</summary>
    public string? Value { get; private set; }

    /// <summary>Whether a DCF or XDC file configures a value for this entry.</summary>
    public bool HasConfiguredValue => !string.IsNullOrEmpty(Value);

    /// <summary>Whether the entry states a default, a limit or a configured value at all.</summary>
    public bool HasValues
        => !string.IsNullOrEmpty(DefaultValue)
            || !string.IsNullOrEmpty(LowLimit)
            || !string.IsNullOrEmpty(HighLimit)
            || !string.IsNullOrEmpty(Value);

    /// <summary>
    /// The default value in the other notation (<c>31</c> for <c>0x1F</c>), or what a
    /// <c>$NODEID</c> expression evaluates to; <see langword="null"/> when there is nothing to add.
    /// </summary>
    public string? DefaultValueOther => DefaultValueField.Other;

    /// <summary>The low limit in the other notation; see <see cref="DefaultValueOther"/>.</summary>
    public string? LowLimitOther => LowLimitField.Other;

    /// <summary>The high limit in the other notation; see <see cref="DefaultValueOther"/>.</summary>
    public string? HighLimitOther => HighLimitField.Other;

    /// <summary>The configured value in the other notation; see <see cref="DefaultValueOther"/>.</summary>
    public string? ValueOther => ValueField.Other;

    // Made when first asked for, which is when the entry's details are shown: a file has thousands of
    // entries, and all but a few are only ever listed.
    private EntryEditors? _editors;

    private EntryEditors Editable
    {
        get
        {
            if (_editors is null)
            {
                _editors = CreateEditors();
                ReloadChoices(_editors);
            }

            return _editors;
        }
    }

    private ObjectFieldViewModel[] Fields => Editable.Fields;

    /// <summary>The object type, as the details panel shows and changes it.</summary>
    public ChoiceFieldViewModel ObjectTypeField => Editable.ObjectType;

    /// <summary>The data type, as the details panel shows and changes it; for an ARRAY the one of its elements.</summary>
    public ChoiceFieldViewModel DataTypeField => Editable.DataType;

    /// <summary>The data type a member of a DEFSTRUCT has in the structure; not that of the sub-object, whose value it is.</summary>
    public ChoiceFieldViewModel MemberTypeField => Editable.MemberType;

    /// <summary>The object type shows as a chip: it cannot be changed here.</summary>
    public bool ShowObjectTypeChip => !ObjectTypeField.CanEdit;

    /// <summary>The data type shows as a chip: there is one and it cannot be changed here.</summary>
    public bool ShowDataTypeChip => !DataTypeField.CanEdit && DataType.Length > 0;

    /// <summary>Whether the object type, the data type or that of a member can be changed.</summary>
    public bool ShowTypeEditors => ObjectTypeField.CanEdit || DataTypeField.CanEdit || MemberTypeField.CanEdit;

    // Everything that can be open on this entry; nothing while its details were never shown.
    private IEnumerable<EditableFieldViewModel> Editors
        => _editors is { } made ? [.. made.Fields, made.ObjectType, made.DataType, made.MemberType] : [];

    /// <summary>The name, as the details panel shows and edits it.</summary>
    public ObjectFieldViewModel NameField => Fields[(int)ObjectField.Name];

    /// <summary>The default value, as the details panel shows and edits it.</summary>
    public ObjectFieldViewModel DefaultValueField => Fields[(int)ObjectField.DefaultValue];

    /// <summary>The low limit, as the details panel shows and edits it.</summary>
    public ObjectFieldViewModel LowLimitField => Fields[(int)ObjectField.LowLimit];

    /// <summary>The high limit, as the details panel shows and edits it.</summary>
    public ObjectFieldViewModel HighLimitField => Fields[(int)ObjectField.HighLimit];

    /// <summary>The configured value, as the details panel shows and edits it.</summary>
    public ObjectFieldViewModel ValueField => Fields[(int)ObjectField.Value];

    /// <summary>The denotation of a DCF, as the details panel shows and edits it.</summary>
    public ObjectFieldViewModel DenotationField => Fields[(int)ObjectField.Denotation];

    /// <summary>The upload file of a DOMAIN object of a DCF.</summary>
    public ObjectFieldViewModel UploadFileField => Fields[(int)ObjectField.UploadFile];

    /// <summary>The download file of a DOMAIN object of a DCF.</summary>
    public ObjectFieldViewModel DownloadFileField => Fields[(int)ObjectField.DownloadFile];

    /// <summary>The parameter reference designator of a DCF.</summary>
    public ObjectFieldViewModel ParamRefdField => Fields[(int)ObjectField.ParamRefd];

    /// <summary>The address of the object with the inverted data.</summary>
    public ObjectFieldViewModel InvertedSradField => Fields[(int)ObjectField.InvertedSrad];

    /// <summary>The links of an object to others.</summary>
    public ObjectFieldViewModel ObjectLinksField => Fields[(int)ObjectField.ObjectLinks];

    /// <summary>Whether a sub-object can be added to the entry's object (an ARRAY or RECORD).</summary>
    public bool CanAddSubObject => _context.Allows?.Invoke(this, StructureAction.AddSubObject) == true;

    /// <summary>Whether the entry can be copied; sub-index 0 cannot.</summary>
    public bool CanDuplicate => _context.Allows?.Invoke(this, StructureAction.Duplicate) == true;

    /// <summary>Whether the entry can be moved; the mandatory objects and sub-index 0 cannot.</summary>
    public bool CanMove => _context.Allows?.Invoke(this, StructureAction.Move) == true;

    /// <summary>Whether the entry can be removed; sub-index 0 cannot on its own.</summary>
    public bool CanRemove => _context.Allows?.Invoke(this, StructureAction.Remove) == true;

    /// <summary>
    /// Whether the entry's object, stored with <c>CompactSubObj</c>, can be written as single
    /// sub-objects. The details say then what the command does.
    /// </summary>
    public bool CanExpand => _context.Allows?.Invoke(this, StructureAction.Expand) == true;

    /// <summary>What the details say about the compact form; for a VAR also that expanding makes it an ARRAY.</summary>
    public string CompactNote => _context.Localizer[Model.ObjectType == CanOpenObjectType.Var ? "Detail_CompactVar" : "Detail_CompactStorage"];

    /// <summary>
    /// Whether the entry is one of several selected ones that can be given new names together.
    /// </summary>
    public bool CanRename => _context.Allows?.Invoke(this, StructureAction.Rename) == true;

    /// <summary>Whether the context menu offers changes of the structure at all: not while the document cannot be changed.</summary>
    public bool ShowStructureActions => IsEditable;

    // The selection changed: the context menu offers other commands.
    internal void RaiseStructureActions()
    {
        OnPropertyChanged(nameof(CanAddSubObject));
        OnPropertyChanged(nameof(CanDuplicate));
        OnPropertyChanged(nameof(CanMove));
        OnPropertyChanged(nameof(CanRemove));
        OnPropertyChanged(nameof(CanExpand));
        OnPropertyChanged(nameof(CanRename));
        OnPropertyChanged(nameof(ShowStructureActions));
    }

    [RelayCommand]
    private void AddSubObject() => _context.Structure?.Invoke(this, StructureAction.AddSubObject);

    [RelayCommand]
    private void Duplicate() => _context.Structure?.Invoke(this, StructureAction.Duplicate);

    [RelayCommand]
    private void Move() => _context.Structure?.Invoke(this, StructureAction.Move);

    [RelayCommand]
    private void Remove() => _context.Structure?.Invoke(this, StructureAction.Remove);

    [RelayCommand]
    private void Rename() => _context.Structure?.Invoke(this, StructureAction.Rename);

    [RelayCommand]
    private void Expand() => _context.Structure?.Invoke(this, StructureAction.Expand);

    // Brings the entries below an object in line with its sub-objects, moving as little as possible.
    internal void SyncChildren()
    {
        ObjectEntryViewModel[] wanted =
        [
            .. _object!.SubObjects.Values.OrderBy(s => s.SubIndex).Select(s =>
            {
                if (!_subEntries.TryGetValue(s, out ObjectEntryViewModel? entry))
                {
                    _subEntries.Add(s, entry = new ObjectEntryViewModel(this, s));
                }

                return entry;
            }),
        ];

        for (int i = Children.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(Children[i]))
            {
                Children.RemoveAt(i);
            }
        }

        for (int i = 0; i < wanted.Length; i++)
        {
            if (i >= Children.Count || !ReferenceEquals(Children[i], wanted[i]))
            {
                Children.Insert(i, wanted[i]);
            }
        }
    }

    private bool IsEditable => _context.History is { IsEditable: true };

    /// <summary>
    /// Whether the entry's value and flags can be changed at all: the document is editable and the
    /// entry has no sub-objects. Which of them a save writes depends on the object type.
    /// </summary>
    public bool CanEditFlags => IsEditable && !HasSubObjects;

    /// <summary>Whether a configured value can be set: as <see cref="CanEditFlags"/>, and in a DCF or XDC only.</summary>
    public bool CanEditValue => _context.IsConfiguration && CanEditFlags;

    /// <summary>Whether the access type can be changed: as <see cref="CanEditFlags"/>, and a save writes it for the object type.</summary>
    public bool CanEditAccess => CanEditAttribute(EntryAttribute.AccessType);

    /// <summary>Whether the PDO mapping can be changed: as <see cref="CanEditFlags"/>, and a save writes it for the object type.</summary>
    public bool CanEditPdoMapping => CanEditAttribute(EntryAttribute.PdoMapping);

    /// <summary>Whether one of the two is offered: an XML file leaves an access type of <c>rwr</c> or <c>rww</c> alone and still takes the PDO mapping.</summary>
    public bool ShowFlagEditors => CanEditAccess || CanEditPdoMapping;

    /// <summary>Whether <c>SRDOMapping</c> can be changed: a save writes it, and the device has SRDOs or the entry has it.</summary>
    public bool CanEditSrdoMapping => CanEditSafety && (SrdoMapping || _context.HasSrdos());

    private bool CanEditSafety => CanEditFlags && Rules.CanEditSrdoMapping(Model, SubIndex);

    private bool CanEditAttribute(EntryAttribute attribute) => CanEditFlags && Rules.CanEdit(Model, SubIndex, attribute);

    // The model's answer, not the tree's: the sub-objects are added after the first Reload.
    private bool HasSubObjects => _object is { SubObjects.Count: > 0 };

    /// <summary>The access type shows as a chip: it is known and cannot be changed here.</summary>
    public bool ShowAccessChip => Access.Length > 0 && !CanEditAccess;

    /// <summary>The PDO mapping shows as a chip: it is on and cannot be changed here.</summary>
    public bool ShowPdoChip => PdoMapping && !CanEditPdoMapping;

    /// <summary>The SRDO mapping shows as a chip: it is on and cannot be changed here.</summary>
    public bool ShowSrdoChip => SrdoMapping && !CanEditSrdoMapping;

    /// <summary>The access types to choose from (<c>ro</c>, <c>wo</c>, <c>rw</c>, <c>rwr</c>, <c>rww</c>, <c>const</c>), protocol terms that are never translated.</summary>
    public static IReadOnlyList<string> AccessChoices { get; } = [.. AccessChoiceTable.Select(c => c.Keyword)];

    /// <summary>The choices of <see cref="AccessChoices"/> a save of this document can write.</summary>
    public IReadOnlyList<string> OfferedAccessChoices => ChoicesFor(Rules);

    // The same list each time: a box whose items are replaced loses its selection.
    private static IReadOnlyList<string> ChoicesFor(EditRules rules)
        => rules.AccessTypes.Count == AccessChoiceTable.Length ? AccessChoices : XmlAccessChoices;

    private static IReadOnlyList<string> XmlAccessChoices { get; } =
        [.. AccessChoiceTable.Where(c => EditRules.For(DeviceDescriptionFormat.Xdd).AccessTypes.Contains(c.Type)).Select(c => c.Keyword)];

    private EditRules Rules => _context.Rules();

    /// <summary>
    /// The access type for the choice box; setting another one changes the entry, setting the one it
    /// has or <see langword="null"/> (a box that lost its item) does nothing.
    /// </summary>
    public string? SelectedAccess
    {
        get => Access.Length == 0 ? null : Access;
        set
        {
            if (value is not null && CanEditAccess && !string.Equals(value, Access, StringComparison.Ordinal)
                && AccessTypeOf(value) is { } type)
            {
                ApplyAccess(type);
            }
        }
    }

    /// <summary>The access type a keyword of <see cref="AccessChoices"/> stands for.</summary>
    internal static AccessType? AccessTypeOf(string keyword)
        => Array.Find(AccessChoiceTable, c => c.Keyword == keyword) is { Keyword: not null } choice ? choice.Type : null;

    /// <summary>The PDO mapping for the toggle; setting another value changes the entry.</summary>
    public bool IsPdoMapped
    {
        get => PdoMapping;
        set
        {
            if (value != PdoMapping && CanEditPdoMapping)
            {
                ApplyPdoMapping(value);
            }
        }
    }

    /// <summary>The SRDO mapping for the toggle; setting another value changes the entry.</summary>
    public bool IsSrdoMapped
    {
        get => SrdoMapping;
        set
        {
            if (value != SrdoMapping && CanEditSrdoMapping)
            {
                bool wasSpecified = _object?.SrdoMappingSpecified ?? _sub!.SrdoMappingSpecified;
                Execute(ObjectDescriptions.SrdoMappingKeyword, () => SetSrdoMapping(value, isSpecified: true), () => SetSrdoMapping(!value, wasSpecified));
            }
        }
    }

    /// <summary>
    /// Whether the two bits of <c>ObjFlags</c> can be changed: the document is editable and a save
    /// can write them in place. Unlike <see cref="CanEditFlags"/>, an object with sub-objects has them too.
    /// </summary>
    public bool CanEditObjFlags => IsEditable && Rules.CanEditObjFlags(Model, SubIndex);

    /// <summary><c>ObjFlags</c> bit 0 for the check box; setting another value changes the entry.</summary>
    public bool RefusesWriteOnDownload
    {
        get => ObjectAttributes.IsSet(ObjFlags, ObjectAttributes.RefuseWriteOnDownload);
        set
        {
            if (value != RefusesWriteOnDownload && CanEditObjFlags)
            {
                ApplyObjFlag(ObjectAttributes.RefuseWriteOnDownload, value);
            }
        }
    }

    /// <summary><c>ObjFlags</c> bit 1 for the check box; setting another value changes the entry.</summary>
    public bool RefusesReadOnScan
    {
        get => ObjectAttributes.IsSet(ObjFlags, ObjectAttributes.RefuseReadOnScan);
        set
        {
            if (value != RefusesReadOnScan && CanEditObjFlags)
            {
                ApplyObjFlag(ObjectAttributes.RefuseReadOnScan, value);
            }
        }
    }

    /// <summary>The whole value of <c>ObjFlags</c> where it has bits beyond the two boxes; empty otherwise.</summary>
    public string OtherObjFlagsText => ObjectAttributes.HasOtherBits(ObjFlags) ? ObjectDescriptions.ObjFlags(ObjFlags) : string.Empty;

    /// <summary><see langword="true"/> when <see cref="OtherObjFlagsText"/> has something to show.</summary>
    public bool HasOtherObjFlags => OtherObjFlagsText.Length > 0;

    /// <summary>"16 bit" for a data type of a fixed width; empty otherwise.</summary>
    public string BitLengthText => _limits is { } limits ? _context.Localizer.Format("Detail_BitLengthValue", limits.BitLength) : string.Empty;

    /// <summary><c>0 … 65535</c> for UNSIGNED16; empty when the data type has no integer range.</summary>
    public string ValueRangeText => _limits?.Range ?? string.Empty;

    /// <summary>Whether the data type has a fixed bit length to show.</summary>
    public bool HasBitLength => _limits is not null;

    /// <summary>Whether the data type has an integer value range to show.</summary>
    public bool HasValueRange => _limits?.Range is not null;

    /// <summary>
    /// The limits a configured value of the entry has to keep: those of <c>LowLimit</c> and
    /// <c>HighLimit</c> that can be evaluated. <see langword="null"/> without one, and in a file
    /// that holds no configured values.
    /// </summary>
    internal ValueLimits? ConfiguredLimits { get; private set; }

    /// <summary>
    /// "Allowed by the limits: 0 … 1000", under the configured value that can be edited; a warning
    /// ("Outside the limits: 0 … 1000") while the value is outside them. Empty without limits.
    /// </summary>
    public string ConfiguredRangeText
        => ConfiguredLimits is { } limits && ValueField.CanEdit
            ? _context.Localizer.Format(limits.Allows(Value) ? "Detail_AllowedRange" : "Detail_OutsideLimits", limits.Range)
            : string.Empty;

    /// <summary>
    /// Whether the configured value shown with <see cref="ConfiguredRangeText"/> is outside the
    /// limits. A warning only: the value is taken and saved as it is.
    /// </summary>
    public bool IsOutsideConfiguredRange => HasConfiguredRange && !ConfiguredLimits!.Allows(Value);

    /// <summary><see langword="true"/> when <see cref="ConfiguredRangeText"/> has something to show.</summary>
    public bool HasConfiguredRange => ConfiguredRangeText.Length > 0;

    // Both asked for every selected row, without making the editors of the entry.
    internal bool HasValueOutsideLimits => IsOutsideLimits(Value);

    internal bool IsOutsideLimits(string? value) => ConfiguredLimits?.Allows(value) == false;

    internal bool HasUnexpectedValue => HasConfiguredValue && Access is "ro" or "const";

    /// <summary>
    /// Says that a value is configured for an entry that cannot take one (<c>ro</c>, <c>const</c>);
    /// empty otherwise. A hint only: neither CiA 306 validation of EdsDcfNet nor saving refuses it.
    /// </summary>
    public string ConfiguredAccessHint
        => HasUnexpectedValue
            ? _context.Localizer.Format("Detail_ValueNotExpected", Access)
            : string.Empty;

    /// <summary><see langword="true"/> when <see cref="ConfiguredAccessHint"/> has something to show.</summary>
    public bool HasConfiguredAccessHint => ConfiguredAccessHint.Length > 0;

    /// <summary>Whether any of the value rows shows: there is a value to see, or one can be entered.</summary>
    public bool ShowValues => new[] { DefaultValueField, LowLimitField, HighLimitField, ValueField, UploadFileField, DownloadFileField }.Any(f => f.IsVisible);

    /// <summary>Closes the text boxes of this entry without applying what was typed.</summary>
    public void CancelEditing()
    {
        foreach (EditableFieldViewModel field in Editors)
        {
            field.Cancel();
        }
    }

    /// <summary><see langword="true"/> while one of this entry's text boxes is open.</summary>
    public bool IsEditing => Editors.Any(f => f.IsEditing);

    internal bool HasTypedText => Editors.Any(f => f.HasTypedText);

    /// <summary>
    /// Applies what the open text boxes hold, as Enter would. A text that is invalid keeps its
    /// text box open with the message.
    /// </summary>
    /// <returns><see langword="true"/> when no text box is open any more.</returns>
    public bool CommitEditing()
    {
        bool closed = true;
        foreach (EditableFieldViewModel field in Editors)
        {
            closed &= field.Commit();
        }

        return closed;
    }

    internal void RaiseEditingChanged() => _context.EditingChanged?.Invoke();

    internal bool CommitOtherEditing() => _context.CommitOtherEditing?.Invoke() != false;

    private EntryEditors CreateEditors()
        => new(
            [.. Enum.GetValues<ObjectField>().Select(f => new ObjectFieldViewModel(this, f, _context.Localizer))],
            new ChoiceFieldViewModel(this, (e, code) => _context.ChangeObjectType?.Invoke(e, (byte)code), _context.Localizer),
            new ChoiceFieldViewModel(this, (e, code) => _context.ChangeDataType?.Invoke(e, code), _context.Localizer),
            new ChoiceFieldViewModel(this, (e, code) => _context.ChangeMemberType?.Invoke(e, code), _context.Localizer));

    private void ReloadChoices(EntryEditors editors)
    {
        IReadOnlyList<byte> objectTypes = IsEditable ? _context.ObjectTypeChoices?.Invoke(this) ?? [] : [];
        editors.ObjectType.Reload(ObjectType, objectTypes.Select(t => (ObjectDescriptions.ObjectType(t), (ushort)t)));
        IReadOnlyList<ushort> dataTypes = IsEditable ? _context.DataTypeChoices?.Invoke(this) ?? [] : [];
        string shown = dataTypes.Count > 0 ? ObjectDescriptions.DataType(ObjectRetyping.CurrentDataType(Model, SubIndex)) : DataType;
        editors.DataType.Reload(shown, dataTypes.Select(t => (ObjectDescriptions.DataType(t), t)));
        ReloadMemberTypes(editors);
    }

    /// <summary>Reads again what a member of a DEFSTRUCT can be given, where its details were shown before.</summary>
    internal void ReloadMemberTypes()
    {
        if (_editors is { } editors && MemberTypeField.CanEdit)
        {
            ReloadMemberTypes(editors);
        }
    }

    private void ReloadMemberTypes(EntryEditors editors)
    {
        IReadOnlyList<(string Name, ushort Code)> memberTypes = IsEditable ? _context.MemberTypeChoices?.Invoke(this) ?? [] : [];
        ushort? member = memberTypes.Count > 0 ? StructureDefinition.MemberType(Model, SubIndex!.Value) : null;
        editors.MemberType.Reload(memberTypes.FirstOrDefault(t => t.Code == member).Name, memberTypes);
    }

    private sealed record EntryEditors(ObjectFieldViewModel[] Fields, ChoiceFieldViewModel ObjectType, ChoiceFieldViewModel DataType, ChoiceFieldViewModel MemberType);

    private ushort? ModelDataType => _object is not null ? _object.DataType : _sub!.DataType;

    /// <summary>Whether a change made elsewhere, such as the move of an object that is named here, wrote something the entry does not show yet.</summary>
    internal bool IsOutdated
        => DataTypeIndex != ModelDataType
            || DefaultValue != (_object is not null ? _object.DefaultValue : _sub!.DefaultValue)
            || Value != (_object is not null ? _object.ParameterValue : _sub!.ParameterValue);

    // Reads every attribute from the model again: after a change, an undo or a redo.
    internal void Reload()
    {
        DataTypeIndex = ModelDataType;
        DataType = ObjectDescriptions.DataType(DataTypeIndex);
        _limits = DataTypeLimits.Of(DataTypeIndex);
        Name = _object?.ParameterName ?? _sub!.ParameterName;
        Access = HasSubObjects ? string.Empty : ObjectDescriptions.Access(_object?.AccessType ?? _sub!.AccessType);
        DefaultValue = _object is not null ? _object.DefaultValue : _sub!.DefaultValue;
        LowLimit = _object is not null ? _object.LowLimit : _sub!.LowLimit;
        HighLimit = _object is not null ? _object.HighLimit : _sub!.HighLimit;
        PdoMapping = _object?.PdoMapping ?? _sub!.PdoMapping;
        SrdoMapping = _object?.SrdoMapping ?? _sub!.SrdoMapping;
        ObjFlags = _object?.ObjFlags ?? _sub!.ObjFlags;
        Value = _object is not null ? _object.ParameterValue : _sub!.ParameterValue;
        ConfiguredLimits = _context.IsConfiguration
            ? ValueLimits.Of(DataTypeIndex, LowLimit, HighLimit, _context.NodeId())
            : null;

        if (_editors is { } editors)
        {
            ReloadChoices(editors);
            foreach (ObjectFieldViewModel field in editors.Fields)
            {
                field.Reload();
            }
        }

        OnPropertyChanged(string.Empty);
    }

    internal string? GetText(ObjectField field) => field switch
    {
        ObjectField.Name => Name,
        ObjectField.DefaultValue => DefaultValue,
        ObjectField.LowLimit => LowLimit,
        ObjectField.HighLimit => HighLimit,
        ObjectField.Denotation => _object is not null ? _object.Denotation : _sub!.Denotation,
        ObjectField.UploadFile => _object?.UploadFile,
        ObjectField.DownloadFile => _object?.DownloadFile,
        ObjectField.ParamRefd => _object is not null ? _object.ParamRefd : _sub!.ParamRefd,
        ObjectField.InvertedSrad => _object is not null ? _object.InvertedSrad : _sub!.InvertedSrad,
        ObjectField.ObjectLinks => _object is null ? null : ObjectLinkList.Write(_object.ObjectLinks),
        _ => Value,
    };

    /// <summary>
    /// For an entry of a PDO or SRDO mapping parameter, what its default value maps: the address, the name
    /// of the object and the bit length, e.g. <c>0x6041:00 · Statusword · 16 bit</c>. Empty otherwise.
    /// </summary>
    public string DefaultMappingText => MappingText(DefaultValue);

    /// <summary><see langword="true"/> when <see cref="DefaultMappingText"/> has something to show.</summary>
    public bool HasDefaultMapping => DefaultMappingText.Length > 0;

    /// <summary>The same as <see cref="DefaultMappingText"/> for the configured value of a DCF.</summary>
    public string ValueMappingText => MappingText(Value);

    /// <summary><see langword="true"/> when <see cref="ValueMappingText"/> has something to show.</summary>
    public bool HasValueMapping => ValueMappingText.Length > 0;

    /// <summary>Reads the mapped names again: another object was renamed, added or removed, or the language changed.</summary>
    internal void RefreshMapping()
    {
        OnPropertyChanged(nameof(DefaultMappingText));
        OnPropertyChanged(nameof(HasDefaultMapping));
        OnPropertyChanged(nameof(ValueMappingText));
        OnPropertyChanged(nameof(HasValueMapping));
    }

    private string MappingText(string? raw)
    {
        if (SubIndex is null or 0 || !PdoMappingEntry.IsAnyMappingParameter(Index) || PdoMappingEntry.Parse(raw, _context.NodeId()) is not { } entry)
        {
            return string.Empty;
        }

        ILocalizer localizer = _context.Localizer;
        string address = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{ObjectDescriptions.Index(entry.Index)}:{entry.SubIndex:X2}");
        string name = entry.IsDummy
            ? ObjectDescriptions.DataType(entry.Index)
            : _context.NameOf?.Invoke(entry.Index, entry.SubIndex) ?? localizer["Detail_MappingMissing"];
        return $"{address} · {name} · {localizer.Format("Detail_BitLengthValue", entry.BitLength)}";
    }

    internal string? OtherNotation(string? raw) => ValueNotation.Describe(raw, DataTypeIndex, _context.NodeId())?.Other;

    // Whether an attribute can be edited here: the document must be editable; the name always, the
    // values for an entry that holds a value (no sub-objects) and where a save writes them, the
    // configured value only in a configuration.
    internal bool CanEdit(ObjectField field)
        => IsEditable
            && field switch
            {
                ObjectField.Name => true,
                ObjectField.Value => CanEditValue,
                ObjectField.Denotation => Rules.CanEditDenotation(Model, SubIndex),
                ObjectField.UploadFile or ObjectField.DownloadFile => _object is not null && Rules.CanEditTransferFiles(_object),
                ObjectField.ParamRefd => Rules.CanEditParamRefd(Model, SubIndex),
                ObjectField.InvertedSrad => CanEditSafety && (_context.HasSrdos() || !string.IsNullOrEmpty(GetText(field))),
                ObjectField.ObjectLinks => _object is not null && _context.CanEditLinks(_object),
                ObjectField.DefaultValue => CanEditAttribute(EntryAttribute.DefaultValue),
                ObjectField.LowLimit => CanEditAttribute(EntryAttribute.LowLimit),
                ObjectField.HighLimit => CanEditAttribute(EntryAttribute.HighLimit),
                _ => false,
            };

    // The model is changed through a command, so that the change can be taken back.
    internal void ApplyText(ObjectField field, string? value)
    {
        string? previous = field == ObjectField.Name ? Name : GetText(field);
        string keyword = Fields[(int)field].Keyword;
        if (field == ObjectField.ObjectLinks)
        {
            // The check has read the list already.
            (Action apply, Action revert) = _context.ChangeLinks!(_object!, ObjectLinkList.Parse(value)!);
            Execute(keyword, apply, revert);
            return;
        }

        Execute(keyword, () => SetText(field, value), () => SetText(field, previous));
    }

    // How to set and to take back an access type or the PDO mapping: the parts of a change of one
    // entry, and of one change of several.
    internal (Action Apply, Action Revert) AccessChange(AccessType type)
    {
        AccessType previous = _object?.AccessType ?? _sub!.AccessType;
        return (() => SetAccess(type), () => SetAccess(previous));
    }

    internal (Action Apply, Action Revert) NameChange(string name) => TextChange(ObjectField.Name, name);

    internal (Action Apply, Action Revert) ValueChange(string? value) => TextChange(ObjectField.Value, value);

    internal (Action Apply, Action Revert) TextChange(ObjectField field, string? value)
    {
        string? previous = GetText(field);
        return (() => SetText(field, value), () => SetText(field, previous));
    }

    // The configured value times a factor plus an offset; null when it is no number.
    internal ScaledValue? ScaledValue(decimal factor, decimal offset) => ValueScaling.Scale(Value, DataTypeIndex, factor, offset);

    // The configured value that is the default value; null when there is nothing to change.
    internal string? ValueFromDefault => ConfiguredValues.FromDefault(Value, DefaultValue, DataTypeIndex, _context.NodeId());

    internal (Action Apply, Action Revert) PdoMappingChange(bool value)
    {
        // The mode, not the yes or no: XDD and XDC tell TPDO, RPDO and optional apart.
        PdoMappingMode previous = _object?.PdoMappingMode ?? _sub!.PdoMappingMode;
        return (() => SetPdoMapping(value), () => SetPdoMappingMode(previous));
    }

    internal (Action Apply, Action Revert) ObjFlagChange(uint bit, bool set)
    {
        uint previous = _object?.ObjFlags ?? _sub!.ObjFlags;
        uint changed = ObjectAttributes.With(previous, bit, set);
        return (() => SetObjFlags(changed), () => SetObjFlags(previous));
    }

    private void ApplyObjFlag(uint bit, bool set)
    {
        (Action apply, Action revert) = ObjFlagChange(bit, set);
        Execute(ObjectDescriptions.ObjFlagsKeyword, apply, revert);
    }

    private void SetObjFlags(uint flags)
    {
        if (_object is not null)
        {
            _object.ObjFlags = flags;
        }
        else
        {
            _sub!.ObjFlags = flags;
        }
    }

    private void ApplyAccess(AccessType type)
    {
        (Action apply, Action revert) = AccessChange(type);
        Execute("AccessType", apply, revert);
    }

    private void ApplyPdoMapping(bool value)
    {
        (Action apply, Action revert) = PdoMappingChange(value);
        Execute("PDOMapping", apply, revert);
    }

    private void Execute(string keyword, Action apply, Action revert)
    {
        if (_context.History is not { IsEditable: true } history)
        {
            return;
        }

        string address = FullAddress;
        history.Execute(new EditCommand(l => l.Format("Edit_Change", keyword, address), apply, revert, this));
    }

    private void SetText(ObjectField field, string? value)
    {
        switch (field)
        {
            case ObjectField.Name when _object is not null:
                _object.ParameterName = value ?? string.Empty;
                break;
            case ObjectField.Name:
                _sub!.ParameterName = value ?? string.Empty;
                break;
            case ObjectField.DefaultValue when _object is not null:
                _object.DefaultValue = value;
                break;
            case ObjectField.DefaultValue:
                _sub!.DefaultValue = value;
                break;
            case ObjectField.LowLimit when _object is not null:
                _object.LowLimit = value;
                break;
            case ObjectField.LowLimit:
                _sub!.LowLimit = value;
                break;
            case ObjectField.HighLimit when _object is not null:
                _object.HighLimit = value;
                break;
            case ObjectField.HighLimit:
                _sub!.HighLimit = value;
                break;
            case ObjectField.Value when _object is not null:
                _object.ParameterValue = value;
                break;
            case ObjectField.Value:
                _sub!.ParameterValue = value;
                break;
            case ObjectField.Denotation when _object is not null:
                _object.Denotation = value;
                break;
            case ObjectField.Denotation:
                _sub!.Denotation = value;
                break;
            case ObjectField.UploadFile:
                _object!.UploadFile = value;
                break;
            case ObjectField.DownloadFile:
                _object!.DownloadFile = value;
                break;
            case ObjectField.ParamRefd when _object is not null:
                _object.ParamRefd = value;
                break;
            case ObjectField.ParamRefd:
                _sub!.ParamRefd = value;
                break;
            case ObjectField.InvertedSrad when _object is not null:
                _object.InvertedSrad = value;
                break;
            case ObjectField.InvertedSrad:
                _sub!.InvertedSrad = value;
                break;
        }
    }

    private void SetAccess(AccessType type)
    {
        if (_object is not null)
        {
            _object.AccessType = type;
        }
        else
        {
            _sub!.AccessType = type;
        }
    }

    private void SetPdoMappingMode(PdoMappingMode mode)
    {
        if (_object is not null)
        {
            _object.PdoMappingMode = mode;
        }
        else
        {
            _sub!.PdoMappingMode = mode;
        }
    }

    // Whether the key is there is kept too, so that undo leaves the file as it was.
    private void SetSrdoMapping(bool value, bool isSpecified)
    {
        if (_object is not null)
        {
            _object.SrdoMapping = value;
            _object.SrdoMappingSpecified = isSpecified;
        }
        else
        {
            _sub!.SrdoMapping = value;
            _sub.SrdoMappingSpecified = isSpecified;
        }
    }

    private void SetPdoMapping(bool value)
    {
        if (_object is not null)
        {
            _object.PdoMapping = value;
        }
        else
        {
            _sub!.PdoMapping = value;
        }
    }

    /// <summary>
    /// The findings that belong to this entry: for an object its own and those of its
    /// sub-objects, for a sub-object its own — in the order of the validation's result. Empty
    /// without findings.
    /// </summary>
    public IReadOnlyList<ValidationIssueViewModel> Findings { get; private set; } = [];

    /// <summary>Takes the findings of the last validation that belong to this entry.</summary>
    internal void SetFindings(IReadOnlyList<ValidationIssueViewModel> findings)
    {
        Findings = findings;
        SetFindingCounts(findings.Count(f => f.IsError), findings.Count(f => f.IsWarning), _context.Localizer);
    }

    /// <summary>Renders the translated parts again after the language changed.</summary>
    internal void Relocalize()
    {
        RelocalizeFindings(_context.Localizer);
        foreach (EditableFieldViewModel field in Editors)
        {
            field.Relocalize();
        }

        OnPropertyChanged(nameof(CompactNote));
        OnPropertyChanged(nameof(BitLengthText));
        OnPropertyChanged(nameof(ConfiguredRangeText));
        OnPropertyChanged(nameof(ConfiguredAccessHint));
        RefreshMapping();
        foreach (ObjectEntryViewModel child in Children.OfType<ObjectEntryViewModel>())
        {
            child.Relocalize();
        }
    }

    /// <summary>The address as text: <c>0x1018</c> for an object, <c>0x1018:01</c> for a sub-object.</summary>
    public string FullAddress => SubIndex is { } sub ? $"{IndexText}:{sub:X2}" : IndexText;

    /// <inheritdoc />
    public override string AccessibleName => SpokenText.Join(Address, Name, FindingsText);

    /// <summary>What a screen reader says for the row of the table: its columns; the values with their titles, as either can be missing.</summary>
    public override string ToString()
        => SpokenText.Join(
            FullAddress,
            Name,
            ObjectType,
            DataType,
            Access,
            PdoMapping ? _context.Localizer["Detail_PdoMapping"] : null,
            string.IsNullOrEmpty(DefaultValue) ? null : $"{_context.Localizer["Detail_DefaultValue"]}: {DefaultValue}",
            string.IsNullOrEmpty(Value) ? null : $"{_context.Localizer["Detail_Value"]}: {Value}",
            FindingsText);

    /// <summary>
    /// The columns of the object table, in the order of <see cref="ObjectTableColumn"/>, as the
    /// copy commands write them.
    /// </summary>
    public IReadOnlyList<string> RowFields =>
    [
        IndexText,
        SubIndexText ?? string.Empty,
        Name,
        ObjectType,
        DataType,
        Access,
        PdoMapping ? "1" : "0",
        DefaultValue ?? string.Empty,
        Value ?? string.Empty,
    ];

    /// <summary>Copies the index (<c>0x1018</c>).</summary>
    [RelayCommand]
    private Task CopyIndexAsync() => _context.Clipboard.SetTextAsync(IndexText);

    /// <summary>
    /// Copies <c>index:sub-index</c>; for an object without a sub-index, the index. For one of
    /// several selected rows, the addresses of all of them, one on each line.
    /// </summary>
    [RelayCommand]
    private Task CopyAddressAsync() => _context.Clipboard.SetTextAsync(_context.SelectedAddresses?.Invoke(this) ?? FullAddress);

    /// <summary>Copies the object with its sub-objects, or all selected ones when it is one of several, for pasting.</summary>
    [RelayCommand]
    private Task CopyObjectsAsync() => _context.CopyObjects(this);

    /// <summary>Adds the copied objects to the document of the entry.</summary>
    [RelayCommand]
    private Task PasteObjectsAsync() => _context.PasteObjects();

    /// <summary>Copies the table row as one CSV record.</summary>
    [RelayCommand]
    private Task CopyCsvRowAsync() => _context.Clipboard.SetTextAsync(ObjectRowFormat.Csv(RowFields));

    /// <summary>Copies the table row as one Markdown table row.</summary>
    [RelayCommand]
    private Task CopyMarkdownRowAsync() => _context.Clipboard.SetTextAsync(ObjectRowFormat.Markdown(RowFields));

    /// <summary>
    /// Whether this entry on its own matches what is in the search box: the address in any spelling
    /// the command palette takes, or a case-insensitive part of the name or of the hexadecimal
    /// index. The table shows one row per entry, so a sub-object's name does not make its object
    /// match.
    /// </summary>
    public bool MatchesAlone(ObjectQuery search)
    {
        ArgumentNullException.ThrowIfNull(search);

        return search.IsEmpty
            || search.AddressRank(Index, SubIndex) is not null
            || Name.Contains(search.Text, StringComparison.OrdinalIgnoreCase)
            || IndexText.Contains(search.Text, StringComparison.OrdinalIgnoreCase);
    }
}

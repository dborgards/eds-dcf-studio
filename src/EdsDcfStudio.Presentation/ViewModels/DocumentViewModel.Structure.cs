using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>Adding, duplicating, moving, removing, expanding and retyping objects and sub-objects.</content>
public sealed partial class DocumentViewModel
{
    private readonly ObjectEntryContext _entryContext;

    // Kept by model object, so that one that is removed and put back keeps its view model: the
    // history's changes hold on to it.
    private readonly Dictionary<CanOpenObject, ObjectEntryViewModel> _objectEntries = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// The form that asks for what a new object, sub-object, duplicate or move needs;
    /// <see langword="null"/> while none is open.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStructureForm))]
    public partial StructureFormViewModel? StructureForm { get; private set; }

    // The entry the open form changes or copies; null for the form of a new object.
    private ObjectEntryViewModel? _formSource;

    // The entry an open move, duplicate or add-sub-object form is about; none for a new object.
    private ObjectEntryViewModel? FormSource => StructureForm is null ? null : _formSource;

    /// <summary><see langword="true"/> while <see cref="StructureForm"/> is open.</summary>
    public bool HasStructureForm => StructureForm is not null;

    /// <summary>Whether objects can be added: the document can be edited.</summary>
    public bool CanAddObject => History.IsEditable;

    /// <summary>
    /// Whether <paramref name="entry"/> can be given a sub-object, duplicated, moved or removed. For
    /// one of several selected rows: whether that can be done to them, or some of them, together.
    /// </summary>
    public bool Allows(ObjectEntryViewModel? entry, StructureAction action)
    {
        // An entry that is not shown is not changed: the user would not see what happens to it.
        if (entry is null || !History.IsEditable || !IsInSight(entry))
        {
            return false;
        }

        if (IsOneOfSeveral(entry))
        {
            return AllowsForSeveral(action);
        }

        return action switch
        {
            StructureAction.AddSubObject => ObjectStructure.CanAddSubObject(Document, entry.Model),
            StructureAction.Duplicate => entry.SubIndex is not { } copied || ObjectStructure.CanDuplicateSubObject(Document, entry.Model, copied),
            StructureAction.Move => entry.SubIndex is { } moved
                ? ObjectStructure.CanMoveSubObject(Document, entry.Model, moved)
                : ObjectStructure.CanMoveObject(Document, entry.Index),
            StructureAction.Expand => ObjectStructure.CanExpandCompactObject(Document, entry.Model),
            StructureAction.Rename => false,
            _ => entry.SubIndex is not { } sub || ObjectStructure.CanRemoveSubObject(entry.Model, sub),
        };
    }

    /// <summary>
    /// Gives the selected entry's object a sub-object, duplicates, moves or removes the selected
    /// entry, or expands its compact object. With several rows selected it duplicates, moves, removes
    /// or renames all of them.
    /// </summary>
    public void Run(StructureAction action)
    {
        if (SelectedEntry is { } entry)
        {
            Run(entry, action);
        }
    }

    private void Run(ObjectEntryViewModel entry, StructureAction action)
    {
        if (IsOneOfSeveral(entry))
        {
            RunForSeveral(entry, action);
            return;
        }

        // Typed text is applied first; an invalid one stops the action, with its message. What was
        // applied may have taken the entry out of the search, so it is asked about again.
        if (!Allows(entry, action) || !CommitEditing() || !Allows(entry, action))
        {
            return;
        }

        SelectedNode = entry;
        _formSource = entry;
        switch (action)
        {
            case StructureAction.AddSubObject:
                OpenAddSubObject(entry.Parent ?? entry);
                break;
            case StructureAction.Duplicate when entry.SubIndex is { } sub:
                DuplicateSubObject(entry, sub);
                break;
            case StructureAction.Duplicate:
                OpenDuplicate(entry);
                break;
            case StructureAction.Move:
                OpenMove(entry);
                break;
            case StructureAction.Expand:
                Expand(entry);
                break;
            default:
                Remove(entry);
                break;
        }
    }

    /// <summary>Opens the form for a new object. Does nothing in a read-only document.</summary>
    [RelayCommand]
    public void BeginAddObject()
    {
        if (!CanAddObject || !CommitEditing())
        {
            return;
        }

        _formSource = null;
        StructureForm = new StructureFormViewModel(
            StructureFormKind.AddObject,
            _localizer,
            l => l["Form_AddObject"],
            AddObject,
            CheckNewObject,
            CloseStructureForm,
            addingTo: Document);
    }

    /// <summary>Closes the form without doing anything.</summary>
    public void CloseStructureForm()
    {
        _formSource = null;
        StructureForm = null;
    }

    private void CloseStructureFormOutOfSight()
    {
        if (_formSource is { } source && !IsInSight(source))
        {
            CloseStructureForm();
        }
    }

    // One text box at a time: the form of a new object makes way for the field that opens, in the
    // object details as much as in the cards of the overview.
    internal bool CommitBeforeOpeningAField()
    {
        CloseStructureForm();
        return CommitEditing();
    }

    private void OpenAddSubObject(ObjectEntryViewModel target)
    {
        ushort? elementType = ObjectStructure.ElementDataType(target.Model);
        string address = target.FullAddress;
        StructureForm = new StructureFormViewModel(
            StructureFormKind.AddSubObject,
            _localizer,
            l => l.Format("Form_AddSubObject", address),
            form => AddSubObject(form, target),
            form => form.TryGetName(out _),
            CloseStructureForm,
            elementType)
        {
            Parent = (Document, target.Model),
        };
    }

    private void OpenDuplicate(ObjectEntryViewModel source)
    {
        string address = source.FullAddress;
        StructureForm = new StructureFormViewModel(
            StructureFormKind.Duplicate,
            _localizer,
            l => l.Format("Form_Duplicate", address),
            form => Duplicate(form, source),
            form => form.TryGetIndex(Document, source.Model.ObjectType, out _),
            CloseStructureForm,
            sourceType: source.Model.ObjectType);
    }

    private void OpenMove(ObjectEntryViewModel source)
    {
        string address = source.FullAddress;
        Func<ILocalizer, string>? warning = WarnOfStaying(source);
        StructureForm = source.IsSubObject
            ? new StructureFormViewModel(
                StructureFormKind.MoveSubObject,
                _localizer,
                l => l.Format("Form_MoveSubObject", address),
                form => MoveSubObject(form, source),
                form => form.TryGetSubIndex(Document, source.Model, out _),
                CloseStructureForm,
                warning: warning)
            : new StructureFormViewModel(
                StructureFormKind.Move,
                _localizer,
                l => l.Format("Form_Move", address),
                form => Move(form, source),
                form => form.TryGetIndex(Document, source.Model.ObjectType, out _),
                CloseStructureForm,
                warning: warning,
                sourceType: source.Model.ObjectType);
    }

    private IReadOnlyList<byte> ObjectTypeChoices(ObjectEntryViewModel entry)
        => entry.IsSubObject ? [] : ObjectRetyping.ObjectTypeChoices(Document, entry.Model);

    private void ChangeObjectType(ObjectEntryViewModel entry, byte objectType)
    {
        if (!History.IsEditable || !CommitEditing() || !IsInSight(entry))
        {
            return;
        }

        string address = entry.FullAddress;
        Retype(
            ObjectRetyping.ChangeObjectType(Document, entry.Index, objectType),
            l => l.Format("Edit_ChangeObjectType", address),
            entry,
            objectType == CanOpenObjectType.Var ? ReportOfDropped(entry) : null);
    }

    // The elements a VAR does not keep. Not asked beforehand, like removing: undo brings them back.
    private static Func<EditKind, Func<ILocalizer, string>>? ReportOfDropped(ObjectEntryViewModel entry)
    {
        if (ObjectRetyping.ElementKeptByVar(entry.Model) is not { } kept)
        {
            return null;
        }

        int dropped = entry.Model.SubObjects.Keys.Except([(byte)0, kept]).Count();
        if (dropped == 0)
        {
            return null;
        }

        string address = entry.FullAddress;
        string from = SubAddress(entry, kept);
        Func<ILocalizer, string> restored = l => l.Format("Status_Restored", address);
        Func<ILocalizer, string> reduced = l => l.Format("Status_ReducedToVar", address, from, dropped);
        return kind => kind == EditKind.Undo ? restored : reduced;
    }

    private void ChangeDataType(ObjectEntryViewModel entry, ushort dataType)
    {
        if (!History.IsEditable || !CommitEditing() || !IsInSight(entry))
        {
            return;
        }

        string address = entry.FullAddress;
        Retype(ObjectRetyping.ChangeDataType(Document, entry.Index, entry.SubIndex, dataType), l => l.Format("Edit_ChangeDataType", address), entry);
    }

    private IReadOnlyList<(string Name, ushort Code)> MemberTypeChoices(ObjectEntryViewModel entry)
        => StructureDefinition.IsMember(entry.Model, entry.SubIndex) ? Named(StructureDefinition.TypeChoices(Document, entry.Model, entry.SubIndex)) : [];

    private IReadOnlyList<(string Name, ushort Code)> Named(IEnumerable<ushort> dataTypes)
        => [.. dataTypes.Select(t => (StructureDefinition.TypeName(Document, t), t))];

    private void ChangeMemberType(ObjectEntryViewModel entry, ushort dataType)
    {
        if (!History.IsEditable || !CommitEditing() || !IsInSight(entry) || !StructureDefinition.IsMember(entry.Model, entry.SubIndex))
        {
            return;
        }

        string address = entry.FullAddress;
        Retype(
            StructureDefinition.ChangeMemberType(Document, entry.Index, entry.SubIndex!.Value, dataType), l => l.Format("Edit_ChangeDataType", address), entry);
    }

    // The entry stays selected, before and after: its address does not change.
    private void Retype(
        StructureChange change, Func<ILocalizer, string> description, ObjectEntryViewModel entry,
        Func<EditKind, Func<ILocalizer, string>>? report = null)
        => Execute(change, description, Address(entry), Address(entry), report);

    // The submits: check the input in Core, apply what is typed elsewhere, make the change.
    private void AddObject(StructureFormViewModel form)
    {
        // index:sub-index adds a sub-object; the object type, chosen or not, plays no part then.
        if (StructureInput.SplitAddress(form.IndexText) is { } address)
        {
            AddSubObjectAt(form, address.Index, address.SubIndex);
            return;
        }

        if (!TryGetNewObject(form, out ushort index, out string name) || !CommitEditing())
        {
            return;
        }

        CanOpenObject added = ObjectStructure.CreateObject(index, name, form.ObjectType, form.DataType);
        Add(added, l => l.Format("Edit_AddObject", ObjectDescriptions.Index(index)));
    }

    private void AddSubObjectAt(StructureFormViewModel form, string indexText, string subIndexText)
    {
        if (!TryGetNewSubObject(form, indexText, subIndexText, out CanOpenObject? target, out byte subIndex, out string name)
            || !CommitEditing())
        {
            return;
        }

        ushort dataType = ObjectStructure.ElementDataType(target) ?? form.DataType;
        StructureChange change = ObjectStructure.AddSubObject(Document, target, name, dataType, subIndex);
        ExecuteAddedSubObject(change, _byAddress[(target.Index, null)]);
    }

    // The checks of the form of a new object, the same while typing as on submit.
    private void CheckNewObject(StructureFormViewModel form)
    {
        if (StructureInput.SplitAddress(form.IndexText) is { } address)
        {
            TryGetNewSubObject(form, address.Index, address.SubIndex, out _, out _, out _);
        }
        else
        {
            TryGetNewObject(form, out _, out _);
        }
    }

    private bool TryGetNewObject(StructureFormViewModel form, out ushort index, out string name)
    {
        name = string.Empty;
        return form.TryGetIndex(Document, form.ObjectType, out index) && form.TryGetName(out name);
    }

    private bool TryGetNewSubObject(
        StructureFormViewModel form, string indexText, string subIndexText,
        [NotNullWhen(true)] out CanOpenObject? target, out byte subIndex, out string name)
    {
        name = string.Empty;
        return form.TryGetNewSubObject(Document, indexText, subIndexText, out target, out subIndex) && form.TryGetName(out name);
    }

    private void Duplicate(StructureFormViewModel form, ObjectEntryViewModel source)
    {
        if (!form.TryGetIndex(Document, source.Model.ObjectType, out ushort index) || !CommitEditing())
        {
            return;
        }

        string from = source.FullAddress;
        Add(ObjectCopy.To(source.Model, index), l => l.Format("Edit_Duplicate", from, ObjectDescriptions.Index(index)));
    }

    private void Move(StructureFormViewModel form, ObjectEntryViewModel source)
    {
        if (!form.TryGetIndex(Document, source.Model.ObjectType, out ushort index) || !CommitEditing() || !Allows(source, StructureAction.Move))
        {
            return;
        }

        string from = source.FullAddress;
        string target = ObjectDescriptions.Index(index);
        ExecuteMove(
            ObjectStructure.MoveObject(Document, source.Index, index),
            l => l.Format("Edit_MoveObject", from, target),
            from,
            target,
            new EntryAddress(index, null),
            new EntryAddress(source.Index, null));
    }

    private void MoveSubObject(StructureFormViewModel form, ObjectEntryViewModel source)
    {
        if (source.SubIndex is not { } sub || !form.TryGetSubIndex(Document, source.Model, out byte to)
            || !CommitEditing() || !Allows(source, StructureAction.Move))
        {
            return;
        }

        string from = source.FullAddress;
        string target = SubAddress(source, to);
        ExecuteMove(
            ObjectStructure.MoveSubObject(Document, source.Model, sub, to),
            l => l.Format("Edit_MoveSubObject", from, target),
            from,
            target,
            new EntryAddress(source.Index, to),
            new EntryAddress(source.Index, sub));
    }

    // A move says where to, how many references followed and how many did not; taken back, it says
    // the way back.
    private void ExecuteMove(
        StructureChange change, Func<ILocalizer, string> description, string from, string to,
        EntryAddress moved, EntryAddress origin)
    {
        int followed = change.ReferencesFollowed;
        EditCommand command = new(description, change.Apply, change.Revert)
        {
            Structure = new StructureSelection(change.Index, moved, origin),
            Vacates = [(origin, moved)],
            Report = Report,
        };
        History.Execute(command);

        Func<ILocalizer, string> Report(EditKind kind)
        {
            (string source, string target) = kind == EditKind.Undo ? (to, from) : (from, to);
            int left = kind == EditKind.Undo ? 0 : ReferenceRows(LeftBy(ObjectReferences.All(Document), origin, moved, NothingKept)).Count;
            if (left > 0)
            {
                return l => l.Format("Status_MovedLeavingReferences", source, target, followed, left);
            }

            return followed > 0
                ? l => l.Format("Status_MovedWithReferences", source, target, followed)
                : l => l.Format("Status_Moved", source, target);
        }
    }

    private void DuplicateSubObject(ObjectEntryViewModel source, byte subIndex)
    {
        StructureChange change = ObjectStructure.DuplicateSubObject(Document, source.Model, subIndex);
        string from = source.FullAddress;
        string target = SubAddress(source, change.SubIndex!.Value);
        Execute(change, l => l.Format("Edit_DuplicateSubObject", from, target), new EntryAddress(change.Index, change.SubIndex), Address(source));
    }

    private static string SubAddress(ObjectEntryViewModel entry, byte subIndex)
        => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{entry.IndexText}:{subIndex:X2}");

    private void Add(CanOpenObject added, Func<ILocalizer, string> description)
        => Execute(ObjectStructure.AddObject(Document, added), description, new EntryAddress(added.Index, null), Address(SelectedEntry));

    private void AddSubObject(StructureFormViewModel form, ObjectEntryViewModel target)
    {
        if (!form.TryGetName(out string name) || !CommitEditing() || !ObjectStructure.CanAddSubObject(Document, target.Model))
        {
            return;
        }

        ExecuteAddedSubObject(ObjectStructure.AddSubObject(Document, target.Model, name, form.DataType), target);
    }

    private void ExecuteAddedSubObject(StructureChange change, ObjectEntryViewModel target)
    {
        string address = SubAddress(target, change.SubIndex!.Value);
        Execute(change, l => l.Format("Edit_AddSubObject", address), new EntryAddress(change.Index, change.SubIndex), Address(SelectedEntry));
    }

    // A step of its own in the history: the file is stored differently from then on, and undo
    // brings the compact form back. The selected entry keeps its address.
    private void Expand(ObjectEntryViewModel entry)
    {
        string address = entry.Parent?.FullAddress ?? entry.FullAddress;
        CloseStructureForm();
        Execute(
            ObjectStructure.ExpandCompactObject(Document, entry.Index),
            l => l.Format("Edit_ExpandObject", address),
            Address(entry),
            Address(entry));
    }

    private void Remove(ObjectEntryViewModel entry)
    {
        EntryAddress? neighbour = NeighbourOf(entry);
        string address = entry.FullAddress;
        var origin = new EntryAddress(entry.Index, entry.SubIndex);
        (StructureChange change, string description) = entry.SubIndex is { } sub
            ? (ObjectStructure.RemoveSubObject(Document, entry.Model, sub), "Edit_RemoveSubObject")
            : (ObjectStructure.RemoveObject(Document, entry.Index), "Edit_RemoveObject");
        History.Execute(new EditCommand(l => l.Format(description, address), change.Apply, change.Revert)
        {
            Structure = new StructureSelection(change.Index, neighbour, origin),
            Vacates = [(origin, null)],
            Report = Report,
        });

        // Removing asks nothing, since undo brings everything back; it says what still names the address.
        Func<ILocalizer, string> Report(EditKind kind)
        {
            if (kind == EditKind.Undo)
            {
                return l => l.Format("Status_Restored", address);
            }

            int left = ReferenceRows(LeftBy(ObjectReferences.All(Document), origin, null, NothingKept)).Count;
            return left > 0
                ? l => l.Format("Status_RemovedLeavingReferences", address, left)
                : l => l.Format("Status_Removed", address);
        }
    }

    /// <summary>Makes a change that was prepared by the comparison: what <paramref name="from"/> says is taken over.</summary>
    /// <returns>The change as the history has it.</returns>
    internal EditCommand TakeOver(TakeOverChange change, string from)
    {
        int count = change.Taken.Count;
        int left = change.Refused.Count;
        ComparisonEntry first = change.Taken[0];
        string what = first.Index is null ? first.Name : first.Address;

        // An entry that is removed leaves the selection to its object, or to nothing.
        EntryAddress? before = Address(SelectedEntry);
        EntryAddress? after = count == 1 && first.Index is { } index ? new EntryAddress(index, first.SubIndex) : before;

        History.Execute(new EditCommand(
            l => count == 1 ? l.Format("Edit_TakeOver", what, from) : l.Format("Edit_TakeOverSeveral", count, from),
            change.Apply,
            change.Revert)
        {
            Structure = change.Indexes.Count > 0 ? new StructureSelection(change.Indexes.First(), after, before) { Others = change.Indexes } : null,
            RebuildsSections = change.ChangesSections,
            Report = kind => kind switch
            {
                EditKind.Undo when count == 1 => l => l.Format("Status_TakenBack", what, Title),
                EditKind.Undo => l => l.Format("Status_TakenBackSeveral", count, Title),
                EditKind.Do when left > 0 => l => l.Format("Status_TakenOverPartly", count, Title, left),
                _ when count == 1 => l => l.Format("Status_TakenOver", what, Title),
                _ => l => l.Format("Status_TakenOverSeveral", count, Title),
            },
        });
        return History.NextUndo!;
    }

    /// <summary>Adds the objects of a prepared change, which come from <paramref name="from"/>, as one step of the history.</summary>
    internal void InsertObjects(TakeOverChange change, string from)
    {
        int count = change.Taken.Count;
        int left = change.Refused.Count;
        EntryAddress? before = Address(SelectedEntry);
        var first = new EntryAddress(change.Taken[0].Index!.Value, null);
        History.Execute(new EditCommand(l => l.Format("Edit_InsertObjects", from), change.Apply, change.Revert)
        {
            Structure = new StructureSelection(first.Index, first, before) { Others = change.Indexes },
            Report = kind => kind switch
            {
                EditKind.Undo => l => l.Format("Status_ObjectsInsertUndone", count, Title),
                EditKind.Do when left > 0 => l => l.Format("Status_ObjectsInsertedPartly", count, Title, left),
                _ => l => l.Format("Status_ObjectsInserted", count, Title),
            },
        });
    }

    private void Execute(
        StructureChange change, Func<ILocalizer, string> description, EntryAddress? afterApply, EntryAddress? afterRevert,
        Func<EditKind, Func<ILocalizer, string>>? report = null)
        => History.Execute(new EditCommand(description, change.Apply, change.Revert)
        {
            Structure = new StructureSelection(change.Index, afterApply, afterRevert),
            Report = report,
        });

    private static EntryAddress? Address(ObjectEntryViewModel? entry)
        => entry is null ? null : new EntryAddress(entry.Index, entry.SubIndex);

    // What is selected when the entry is gone: for a sub-object the next of its siblings, the one
    // before or the object; for an object the next one as the tree or table shows them, or the one before.
    private EntryAddress? NeighbourOf(ObjectEntryViewModel entry)
    {
        if (entry.Parent is { } parent)
        {
            ObjectEntryViewModel[] siblings = [.. parent.Children.OfType<ObjectEntryViewModel>()];
            int at = Array.IndexOf(siblings, entry);
            return Address(at + 1 < siblings.Length ? siblings[at + 1] : at > 0 ? siblings[at - 1] : parent);
        }

        IReadOnlyList<ObjectEntryViewModel> shown = IsTableView
            ? Rows
            : [.. Areas.OfType<ObjectAreaViewModel>().SelectMany(a => a.Children.OfType<ObjectEntryViewModel>())];
        return Address(Beside(shown) ?? Beside(_objects));

        ObjectEntryViewModel? Beside(IReadOnlyList<ObjectEntryViewModel> list)
        {
            int at = -1;
            for (int i = 0; i < list.Count && at < 0; i++)
            {
                at = list[i] == entry ? i : -1;
            }

            return at < 0
                ? null
                : list.Skip(at + 1).FirstOrDefault(e => e.Index != entry.Index)
                    ?? list.Take(at).LastOrDefault(e => e.Index != entry.Index);
        }
    }

    private void SelectAfterStructureChange(EntryAddress? address, IReadOnlyList<EntryAddress> rows)
    {
        if (rows.Count > 1)
        {
            ShowChanged([.. rows.Select(r => _byAddress[(r.Index, r.SubIndex)])]);
        }
        else if (address is { } a && _byAddress.TryGetValue((a.Index, a.SubIndex), out ObjectEntryViewModel? entry))
        {
            GoTo(entry);
        }
        else
        {
            SelectedNode = null;
        }
    }

    // After a change of the structure: a move rewrites values and data types of other objects, and any
    // change may add, remove or rename what an entry maps.
    private void ReloadReferringEntries()
    {
        foreach (ObjectEntryViewModel entry in _entries.Where(e => e.IsOutdated || PdoMappingEntry.IsAnyMappingParameter(e.Index)))
        {
            entry.Reload();
        }
    }

    // The entries follow the object dictionary. An entry that stays is the same instance as before,
    // so that selection and expansion stay; the changed object and those that come (back) are read again.
    private void SyncEntries(StructureSelection? changed)
    {
        HashSet<ObjectEntryViewModel> before = [.. _objects];
        Dictionary<ushort, bool> expanded = _objects.ToDictionary(o => o.Index, o => o.IsExpanded);
        _objects.Clear();
        foreach (CanOpenObject source in Document.ObjectDictionary.Objects.Values.OrderBy(o => o.Index))
        {
            if (!_objectEntries.TryGetValue(source, out ObjectEntryViewModel? entry))
            {
                _objectEntries.Add(source, entry = new ObjectEntryViewModel(source, _entryContext));
                entry.PropertyChanged += OnNodeFolded;
            }
            else if (source.Index == changed?.Index || changed?.Others.Contains(source.Index) == true || !before.Contains(entry))
            {
                entry.SyncChildren();
                entry.Reload();
                foreach (ObjectEntryViewModel child in entry.Children.OfType<ObjectEntryViewModel>())
                {
                    child.Reload();
                }

                entry.Relocalize();
            }

            // A change of the type puts another object, and so another entry, in the place of one.
            if (expanded.TryGetValue(source.Index, out bool open))
            {
                entry.IsExpanded = open;
            }

            _objects.Add(entry);
        }

        _entries.Clear();
        _entries.AddRange(_objects.SelectMany(o => o.Children.OfType<ObjectEntryViewModel>().Prepend(o)));
        _byAddress.Clear();
        foreach (ObjectEntryViewModel entry in _entries)
        {
            _byAddress.Add((entry.Index, entry.SubIndex), entry);
        }
    }
}

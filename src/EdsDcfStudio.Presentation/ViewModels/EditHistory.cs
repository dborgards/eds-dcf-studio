using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// One change to a document that can be taken back: what it does, what undoes it, and how to
/// describe it to the user.
/// </summary>
/// <remarks>
/// A command touches the model and nothing else. The document view model refreshes what shows
/// the model (tree, table, details, findings) after every apply and revert.
/// </remarks>
public sealed class EditCommand
{
    private readonly Action _apply;
    private readonly Action _revert;

    /// <summary>Creates a command.</summary>
    /// <param name="description">The recipe of the command's text ("Change DefaultValue of 0x1017"); kept so that it follows the language.</param>
    /// <param name="apply">Makes the change. Called when the command is executed and again for every redo.</param>
    /// <param name="revert">Takes the change back exactly.</param>
    /// <param name="entry">The object or sub-object the change belongs to, if it belongs to one; undo and redo bring it into sight.</param>
    public EditCommand(Func<ILocalizer, string> description, Action apply, Action revert, ObjectEntryViewModel? entry = null)
    {
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(apply);
        ArgumentNullException.ThrowIfNull(revert);

        Description = description;
        _apply = apply;
        _revert = revert;
        Entry = entry;
    }

    /// <summary>The recipe of the command's text.</summary>
    public Func<ILocalizer, string> Description { get; }

    /// <summary>The entry the change belongs to; <see langword="null"/> when it belongs to none.</summary>
    public ObjectEntryViewModel? Entry { get; }

    /// <summary>
    /// The entries a change of several objects belongs to (a change of the table's selection);
    /// empty for every other change, which names its one entry in <see cref="Entry"/>.
    /// </summary>
    public IReadOnlyList<ObjectEntryViewModel> Entries { get; init; } = [];

    /// <summary>
    /// Set for a change that adds or removes objects or sub-objects: the document then builds its
    /// entries again. <see langword="null"/> for a change of values.
    /// </summary>
    public StructureSelection? Structure { get; init; }

    /// <summary>
    /// Set for a change that takes objects or sub-objects away from their addresses: those addresses
    /// and the ones they move to, which are <see langword="null"/> when they are removed.
    /// </summary>
    public IReadOnlyList<(EntryAddress From, EntryAddress? To)>? Vacates { get; init; }

    /// <summary>The references that go on naming an address of <see cref="Vacates"/> which another entry took in the same change.</summary>
    public IReadOnlySet<ObjectReference> Kept { get; init; } = new HashSet<ObjectReference>();

    /// <summary>
    /// <see langword="true"/> for a change that alters how every entry is shown (the node-ID, with
    /// which <c>$NODEID</c> expressions are evaluated): the document then reads all of them again.
    /// </summary>
    public bool ReloadsEntries { get; init; }

    /// <summary>
    /// <see langword="true"/> for a change that puts another section, or a part of the model, in the
    /// place of one: the document then builds its cards again.
    /// </summary>
    public bool RebuildsSections { get; init; }

    /// <summary>
    /// What to say in the status line when the change was made, taken back or made again;
    /// <see langword="null"/> for a change that needs no words.
    /// </summary>
    public Func<EditKind, Func<ILocalizer, string>>? Report { get; init; }

    /// <summary>The signatures of SRDOs that were calculated anew with the change; they belong to it for undo and redo.</summary>
    internal IReadOnlyList<SrdoSignatureChange> Signatures { get; private set; } = [];

    internal void Apply()
    {
        _apply();
        foreach (SrdoSignatureChange signature in Signatures)
        {
            signature.Apply();
        }
    }

    internal void Revert()
    {
        foreach (SrdoSignatureChange signature in Signatures)
        {
            signature.Revert();
        }

        _revert();
    }

    internal void AddSignatures(IReadOnlyList<SrdoSignatureChange> signatures)
    {
        Signatures = signatures;
        foreach (SrdoSignatureChange signature in signatures)
        {
            signature.Apply();
        }
    }
}

/// <summary>What a change of the object dictionary's structure affects and what is selected after it.</summary>
/// <param name="Index">The object that was added, removed or changed.</param>
/// <param name="AfterApply">The entry to select after the change was made or made again; <see langword="null"/> for none.</param>
/// <param name="AfterRevert">The entry to select after the change was taken back; <see langword="null"/> for none.</param>
public sealed record StructureSelection(ushort Index, EntryAddress? AfterApply, EntryAddress? AfterRevert)
{
    /// <summary>The other objects of a change that affects several.</summary>
    public IReadOnlySet<ushort> Others { get; init; } = new HashSet<ushort>();

    /// <summary>The entries to select after the change, where it leaves several selected; <see cref="AfterApply"/> is one of them.</summary>
    public IReadOnlyList<EntryAddress> RowsAfterApply { get; init; } = [];

    /// <summary>The entries to select after the change was taken back, where several were; <see cref="AfterRevert"/> is one of them.</summary>
    public IReadOnlyList<EntryAddress> RowsAfterRevert { get; init; } = [];
}

/// <summary>How a change reached the document.</summary>
public enum EditKind
{
    /// <summary>The user made a new change.</summary>
    Do,

    /// <summary>A change was taken back.</summary>
    Undo,

    /// <summary>A change that was taken back was made again.</summary>
    Redo,
}

/// <summary>
/// The undo and redo stacks of one document, unlimited within a session, and the knowledge of
/// whether the document is modified: it is when the history is not at the position it had when
/// the document was last saved (or opened). Undoing back to that position is therefore not a
/// modification, and a change made after undoing past the saved position can no longer return to it.
/// </summary>
public sealed class EditHistory
{
    // The saved state is "this many commands done"; null once it cannot be reached any more
    // (the commands that led to it were undone and then discarded by a new change).
    private int? _cleanPosition = 0;
    private readonly List<EditCommand> _done = [];
    private readonly List<EditCommand> _undone = [];

    /// <summary>
    /// Whether the document can be changed at the moment; not while another tab overwrites its file.
    /// </summary>
    public bool IsEditable { get; internal set; } = true;

    /// <summary>
    /// Asked before a new change is made; what it returns is asked after it, for the signatures that
    /// have to follow the change.
    /// </summary>
    internal Func<Func<IReadOnlyList<SrdoSignatureChange>>>? Signatures { get; init; }

    /// <summary>Raised after every change of the history: a command was done, undone or redone, or the saved position moved.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised after a command has changed the model, so that the view of it can be refreshed.</summary>
    public event EventHandler<EditAppliedEventArgs>? Applied;

    /// <summary>How many commands are done: the position in the history.</summary>
    public int Position => _done.Count;

    /// <summary><see langword="true"/> when there is a change to take back.</summary>
    public bool CanUndo => IsEditable && _done.Count > 0;

    /// <summary><see langword="true"/> when there is a change that was taken back and can be made again.</summary>
    public bool CanRedo => IsEditable && _undone.Count > 0;

    /// <summary>The change <see cref="Undo"/> would take back; <see langword="null"/> when there is none.</summary>
    internal EditCommand? NextUndo => CanUndo ? _done[^1] : null;

    /// <summary>The change <see cref="Redo"/> would make again; <see langword="null"/> when there is none.</summary>
    internal EditCommand? NextRedo => CanRedo ? _undone[^1] : null;

    /// <summary>The description of the change <see cref="Undo"/> takes back; <see langword="null"/> when there is none.</summary>
    public Func<ILocalizer, string>? UndoDescription => CanUndo ? _done[^1].Description : null;

    /// <summary>The description of the change <see cref="Redo"/> makes again; <see langword="null"/> when there is none.</summary>
    public Func<ILocalizer, string>? RedoDescription => CanRedo ? _undone[^1].Description : null;

    /// <summary>
    /// <see langword="true"/> when the history is not at the position of the last save. A document
    /// that was never changed is not modified.
    /// </summary>
    public bool IsModified => _cleanPosition != Position;

    /// <summary>Makes the change and records it; the changes that were taken back are dropped.</summary>
    public void Execute(EditCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!IsEditable)
        {
            return;
        }

        Func<IReadOnlyList<SrdoSignatureChange>>? signatures = Signatures?.Invoke();
        command.Apply();
        if (signatures is not null)
        {
            command.AddSignatures(signatures());
        }

        if (_undone.Count > 0)
        {
            _undone.Clear();

            // The saved state was among the dropped ones: no way back to it.
            if (_cleanPosition > _done.Count)
            {
                _cleanPosition = null;
            }
        }

        _done.Add(command);
        Raise(command, EditKind.Do);
    }

    /// <summary>Takes back the last change; does nothing without one.</summary>
    /// <returns><see langword="true"/> when a change was taken back.</returns>
    public bool Undo()
    {
        if (!CanUndo)
        {
            return false;
        }

        EditCommand command = _done[^1];
        command.Revert();
        _done.RemoveAt(_done.Count - 1);
        _undone.Add(command);
        Raise(command, EditKind.Undo);
        return true;
    }

    /// <summary>Makes the last change that was taken back again; does nothing without one.</summary>
    /// <returns><see langword="true"/> when a change was made again.</returns>
    public bool Redo()
    {
        if (!CanRedo)
        {
            return false;
        }

        EditCommand command = _undone[^1];
        command.Apply();
        _undone.RemoveAt(_undone.Count - 1);
        _done.Add(command);
        Raise(command, EditKind.Redo);
        return true;
    }

    /// <summary>
    /// A point in the history, taken before a document is written, so that the document can be
    /// declared saved at that point even when the user went on editing while the file was written.
    /// </summary>
    public EditPoint Snapshot() => new(Position, Position == 0 ? null : _done[^1]);

    /// <summary>
    /// Records that the document was saved at <paramref name="point"/>. When that point no longer
    /// exists (the user undid past it and made another change meanwhile), the saved state cannot be
    /// reached any more and the document stays modified.
    /// </summary>
    /// <param name="point">The point the saved text was made at; the current position when omitted.</param>
    public void MarkClean(EditPoint? point = null)
    {
        _cleanPosition = point is not { } p ? Position : Reaches(p) ? p.Position : null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // The command that leads to position p is the p-th one: among the done ones, or among those that were undone (last undone = next position).
    private bool Reaches(EditPoint point)
    {
        if (point.Position == 0)
        {
            return true;
        }

        EditCommand? at = point.Position <= _done.Count
            ? _done[point.Position - 1]
            : point.Position - _done.Count <= _undone.Count ? _undone[^(point.Position - _done.Count)] : null;
        return ReferenceEquals(at, point.Last);
    }

    private void Raise(EditCommand command, EditKind kind)
    {
        Applied?.Invoke(this, new EditAppliedEventArgs(command, kind));
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>What <see cref="EditHistory.Applied"/> reports.</summary>
public sealed class EditAppliedEventArgs(EditCommand command, EditKind kind) : EventArgs
{
    /// <summary>The command that changed the model.</summary>
    public EditCommand Command { get; } = command;

    /// <summary>Whether the user made it, took it back or made it again.</summary>
    public EditKind Kind { get; } = kind;
}

/// <summary>A position in an <see cref="EditHistory"/> and the command that leads to it.</summary>
/// <param name="Position">How many commands were done.</param>
/// <param name="Last">The last of them; <see langword="null"/> at the start.</param>
public readonly record struct EditPoint(int Position, EditCommand? Last);

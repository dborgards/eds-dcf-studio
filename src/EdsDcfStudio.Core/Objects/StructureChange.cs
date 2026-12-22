namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// A change to the structure of an object dictionary that can be made and taken back exactly: an
/// object or a sub-object added, moved or removed, with everything that follows from it.
/// </summary>
/// <remarks>
/// <see cref="Apply"/> and <see cref="Revert"/> are called alternately, starting with
/// <see cref="Apply"/>. Both put the very same model instances in place again, so that whoever
/// holds a reference to one of them keeps a valid one.
/// </remarks>
public sealed class StructureChange
{
    private readonly Action _apply;
    private readonly Action _revert;

    internal StructureChange(ushort index, byte? subIndex, Action apply, Action revert)
    {
        Index = index;
        SubIndex = subIndex;
        _apply = apply;
        _revert = revert;
    }

    /// <summary>The index of the object that is added, removed or changed; for a move the new one.</summary>
    public ushort Index { get; }

    /// <summary>The sub-index that is added, removed or moved to; <see langword="null"/> when a whole object is.</summary>
    public byte? SubIndex { get; }

    /// <summary>
    /// For a move, how many PDO mapping entries and object links follow to the new address; 0 for
    /// every other change.
    /// </summary>
    public int ReferencesFollowed { get; internal init; }

    /// <summary>Makes the change.</summary>
    public void Apply() => _apply();

    /// <summary>Takes the change back.</summary>
    public void Revert() => _revert();
}

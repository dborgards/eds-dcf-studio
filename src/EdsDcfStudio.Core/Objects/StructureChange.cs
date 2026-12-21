namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// A change to the structure of an object dictionary that can be made and taken back exactly: an
/// object or a sub-object added or removed, with everything that follows from it.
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

    /// <summary>The index of the object that is added, removed or changed.</summary>
    public ushort Index { get; }

    /// <summary>The sub-index that is added or removed; <see langword="null"/> when a whole object is.</summary>
    public byte? SubIndex { get; }

    /// <summary>Makes the change.</summary>
    public void Apply() => _apply();

    /// <summary>Takes the change back.</summary>
    public void Revert() => _revert();
}

using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Validation;

/// <summary>What a <see cref="QuickFix"/> does.</summary>
public enum QuickFixKind
{
    /// <summary><c>SubNumber</c> is set to the number of described sub-objects (OBJ006).</summary>
    SetSubNumber,

    /// <summary>Sub-index 0 is set to the highest described sub-index (OBJ007).</summary>
    SetHighestSubIndex,

    /// <summary>A <c>$NODEID</c> formula is written with <c>$NODEID</c> first (FRM002).</summary>
    PutNodeIdFirst,

    /// <summary>An object listed more than once keeps one entry (LST004).</summary>
    RemoveDuplicateEntries,

    /// <summary>An object is moved to the object list its index belongs in (LST005, LST007).</summary>
    MoveToObjectList,
}

/// <summary>
/// The one obvious repair of a finding (docs/decisions/0020-quick-fixes.md): what it does, with the
/// values it writes, and the change that makes it.
/// </summary>
public sealed class QuickFix
{
    internal QuickFix(QuickFixKind kind, StructureChange change)
    {
        Kind = kind;
        Change = change;
    }

    /// <summary>What the fix does.</summary>
    public QuickFixKind Kind { get; }

    /// <summary>The change of the model, to be made and taken back; see <see cref="StructureChange"/>.</summary>
    public StructureChange Change { get; }

    /// <summary>The index of the object the fix concerns.</summary>
    public ushort Index => Change.Index;

    /// <summary>The sub-index, when the fix concerns a sub-object.</summary>
    public byte? SubIndex => Change.SubIndex;

    /// <summary>The key of the file the fix writes (<c>DefaultValue</c>, …); <see langword="null"/> when it writes no value.</summary>
    public string? Key { get; internal init; }

    /// <summary>The value the fix writes, as the file will have it; <see langword="null"/> when it writes none.</summary>
    public string? Value { get; internal init; }

    /// <summary>The object list the entry is in afterwards (<c>OptionalObjects</c>, …); <see langword="null"/> for a fix of values.</summary>
    public string? ObjectList { get; internal init; }
}

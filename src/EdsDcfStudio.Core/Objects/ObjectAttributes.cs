using EdsDcfNet;
using EdsDcfNet.Models;

namespace EdsDcfStudio.Core.Objects;

/// <summary>An attribute of an object or sub-object that a save does not write for every object type.</summary>
public enum EntryAttribute
{
    /// <summary><c>AccessType</c>.</summary>
    AccessType,

    /// <summary><c>DefaultValue</c>.</summary>
    DefaultValue,

    /// <summary><c>LowLimit</c>.</summary>
    LowLimit,

    /// <summary><c>HighLimit</c>.</summary>
    HighLimit,

    /// <summary><c>PDOMapping</c>.</summary>
    PdoMapping,
}

/// <summary>
/// Where the attributes of an object can be changed so that a save writes the change, and the two
/// bits of <c>ObjFlags</c> (CiA 306).
/// </summary>
public static class ObjectAttributes
{
    /// <summary><c>ObjFlags</c> bit 0: refuse write on download.</summary>
    public const uint RefuseWriteOnDownload = 0x1;

    /// <summary><c>ObjFlags</c> bit 1: refuse read on scan.</summary>
    public const uint RefuseReadOnScan = 0x2;

    /// <summary>Whether <paramref name="bit"/> is set in <paramref name="flags"/>.</summary>
    public static bool IsSet(uint flags, uint bit) => (flags & bit) != 0;

    /// <summary><paramref name="flags"/> with <paramref name="bit"/> set or cleared; every other bit as it was.</summary>
    public static uint With(uint flags, uint bit, bool set) => set ? flags | bit : flags & ~bit;

    /// <summary>Whether <paramref name="flags"/> has a bit set that CiA 306 does not define for an EDS or DCF.</summary>
    public static bool HasOtherBits(uint flags) => (flags & ~(RefuseWriteOnDownload | RefuseReadOnScan)) != 0;

    /// <summary>
    /// Whether <c>ObjFlags</c> of an entry can be changed. Not for a sub-object of an object stored
    /// with <c>CompactSubObj</c>: a save would have to write the sub-object out as a section of its own.
    /// </summary>
    /// <param name="owner">The object, or the object the sub-object belongs to.</param>
    /// <param name="subIndex"><see langword="null"/> for the object itself.</param>
    public static bool CanEditObjFlags(CanOpenObject owner, byte? subIndex)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return subIndex is null || !ObjectStructure.IsCompact(owner);
    }

    /// <summary>
    /// Whether an attribute of an entry can be changed, as far as its object type decides: whether a
    /// save writes the key. The library says so (CiA 306 states which keys an object type has):
    /// everything for NULL, DEFTYPE and VAR; no limits and no <c>PDOMapping</c> for DOMAIN; none of
    /// the attributes of <see cref="EntryAttribute"/> for DEFSTRUCT, ARRAY and RECORD written as
    /// single sections. What was changed there would not be in the file. <c>ParameterValue</c> is
    /// written for every object type.
    /// </summary>
    /// <param name="owner">The object, or the object the sub-object belongs to.</param>
    /// <param name="subIndex"><see langword="null"/> for the object itself.</param>
    /// <param name="attribute">The attribute.</param>
    public static bool CanEdit(CanOpenObject owner, byte? subIndex, EntryAttribute attribute)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return subIndex is { } sub
            ? CanOpenFile.Eds.SupportsSubObjectKey(owner.SubObjects[sub], Key(attribute))
            : CanOpenFile.Eds.SupportsObjectKey(owner, Key(attribute));
    }

    /// <summary>Whether a save writes the key of <paramref name="attribute"/> for an object of <paramref name="objectType"/> without sub-objects.</summary>
    internal static bool Writes(byte objectType, EntryAttribute attribute)
        => CanOpenFile.Eds.SupportsObjectKey(new CanOpenObject { ObjectType = objectType }, Key(attribute));

    private static string Key(EntryAttribute attribute) => attribute switch
    {
        EntryAttribute.AccessType => "AccessType",
        EntryAttribute.DefaultValue => "DefaultValue",
        EntryAttribute.LowLimit => "LowLimit",
        EntryAttribute.HighLimit => "HighLimit",
        EntryAttribute.PdoMapping => "PDOMapping",
        _ => throw new ArgumentOutOfRangeException(nameof(attribute), attribute, "Unknown attribute."),
    };

    /// <summary>
    /// Whether <c>Denotation</c> of an entry can be changed. A sub-object of an object stored with
    /// <c>CompactSubObj</c> has its line in <c>[xxxxDenotation]</c>; sub-index 0 and FFh are not in
    /// that list and would be written out as sections of their own.
    /// </summary>
    /// <param name="owner">The object, or the object the sub-object belongs to.</param>
    /// <param name="subIndex"><see langword="null"/> for the object itself.</param>
    public static bool CanEditDenotation(CanOpenObject owner, byte? subIndex)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return subIndex is not (0 or 0xFF) || !ObjectStructure.IsCompact(owner);
    }

    /// <summary>
    /// Whether an object takes <c>UploadFile</c> and <c>DownloadFile</c>: a DOMAIN object, by its
    /// object type or its data type, without sub-objects.
    /// </summary>
    public static bool TakesTransferFiles(CanOpenObject owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return owner.SubObjects.Count == 0
            && (owner.ObjectType == CanOpenObjectType.Domain || owner.DataType == CanOpenDataType.Domain);
    }
}

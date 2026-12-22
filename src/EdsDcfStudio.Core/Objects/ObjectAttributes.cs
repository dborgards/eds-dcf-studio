using EdsDcfNet;
using EdsDcfNet.Models;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// The attributes of an object beyond its values: the two bits of <c>ObjFlags</c> (CiA 306), and
/// where <c>ObjFlags</c>, <c>Denotation</c>, <c>UploadFile</c> and <c>DownloadFile</c> can be changed.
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
    /// Whether <c>PDOMapping</c> of an entry can be changed. A save writes the key for the object
    /// types NULL, DEFTYPE and VAR only: what was changed on a DOMAIN, DEFSTRUCT, ARRAY or RECORD
    /// would not be in the file.
    /// </summary>
    /// <param name="owner">The object, or the object the sub-object belongs to.</param>
    /// <param name="subIndex"><see langword="null"/> for the object itself.</param>
    public static bool CanEditPdoMapping(CanOpenObject owner, byte? subIndex)
    {
        ArgumentNullException.ThrowIfNull(owner);
        byte type = subIndex is { } sub ? owner.SubObjects[sub].ObjectType : owner.ObjectType;
        return type is not (CanOpenObjectType.Domain or CanOpenObjectType.DefStruct or CanOpenObjectType.Array or CanOpenObjectType.Record);
    }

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

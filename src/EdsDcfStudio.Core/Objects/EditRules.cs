using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// What can be changed in a document of one format so that a save writes the change. The INI
/// formats (EDS, DCF) and the XML formats (XDD, XDC) keep different things; an editor is offered
/// only where these rules say so (docs/decisions/0015-lossless-save-through-updatestring.md).
/// </summary>
public sealed class EditRules
{
    // Section entries the XML formats have no place for, or that UpdateString of EdsDcfNet 1.21 does
    // not change (OrderCode and RevisionNumber).
    private static readonly HashSet<string> NotKeptInXml =
        ["FileRevision", "Description", "LastEDS", "RevisionNumber", "OrderCode", "LSS_SerialNumber"];

    private static readonly IReadOnlyList<AccessType> AllAccessTypes =
    [
        AccessType.ReadOnly, AccessType.WriteOnly, AccessType.ReadWrite,
        AccessType.ReadWriteInput, AccessType.ReadWriteOutput, AccessType.Constant,
    ];

    private readonly DeviceDescriptionFormat _format;

    private EditRules(DeviceDescriptionFormat format) => _format = format;

    /// <summary>The rules of a format.</summary>
    public static EditRules For(DeviceDescriptionFormat format) => new(format);

    private bool IsXml => !_format.IsIni();

    /// <summary>
    /// The access types that can be chosen. The XML formats have no <c>rwr</c> and <c>rww</c> that
    /// a save could write.
    /// </summary>
    public IReadOnlyList<AccessType> AccessTypes
        => IsXml ? [.. AllAccessTypes.Where(t => t is not (AccessType.ReadWriteInput or AccessType.ReadWriteOutput))] : AllAccessTypes;

    /// <summary>
    /// Whether an attribute of an entry can be changed. In EDS and DCF the object type decides
    /// (<see cref="ObjectAttributes.CanEdit"/>). XDD and XDC write every attribute for every object
    /// type; the access type of an entry the file gives <c>rwr</c> or <c>rww</c> is left alone, as
    /// a change to <c>rw</c> could not be saved.
    /// </summary>
    /// <param name="owner">The object, or the object the sub-object belongs to.</param>
    /// <param name="subIndex"><see langword="null"/> for the object itself.</param>
    /// <param name="attribute">The attribute.</param>
    public bool CanEdit(CanOpenObject owner, byte? subIndex, EntryAttribute attribute)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (!IsXml)
        {
            return ObjectAttributes.CanEdit(owner, subIndex, attribute);
        }

        return attribute != EntryAttribute.AccessType
            || AccessTypes.Contains(subIndex is { } sub ? owner.SubObjects[sub].AccessType : owner.AccessType);
    }

    /// <summary>Whether <c>ObjFlags</c> of an entry can be changed.</summary>
    public bool CanEditObjFlags(CanOpenObject owner, byte? subIndex)
        => IsXml || ObjectAttributes.CanEditObjFlags(owner, subIndex);

    /// <summary>Whether <c>Denotation</c> of an entry can be changed: in a DCF and an XDC only.</summary>
    public bool CanEditDenotation(CanOpenObject owner, byte? subIndex) => _format switch
    {
        DeviceDescriptionFormat.Dcf => ObjectAttributes.CanEditDenotation(owner, subIndex),
        DeviceDescriptionFormat.Xdc => true,
        _ => false,
    };

    /// <summary>
    /// Whether <c>UploadFile</c> and <c>DownloadFile</c> of an object can be changed: in a DCF only,
    /// XML has no place for them.
    /// </summary>
    public bool CanEditTransferFiles(CanOpenObject owner)
        => _format == DeviceDescriptionFormat.Dcf && ObjectAttributes.TakesTransferFiles(owner);

    /// <summary>
    /// Whether <c>SRDOMapping</c> and <c>InvertedSRAD</c> of an entry can be changed: in an EDS or DCF,
    /// where the PDO mapping can be. An entry of a compact object would get a section of its own.
    /// </summary>
    public bool CanEditSrdoMapping(CanOpenObject owner, byte? subIndex)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return !IsXml && !ObjectStructure.IsCompact(owner) && ObjectAttributes.CanEdit(owner, subIndex, EntryAttribute.PdoMapping);
    }

    /// <summary>
    /// Whether <c>ParamRefd</c> of an entry can be changed: in a DCF only; a sub-object of a compact
    /// object would get a section of its own.
    /// </summary>
    public bool CanEditParamRefd(CanOpenObject owner, byte? subIndex)
        => _format == DeviceDescriptionFormat.Dcf && (subIndex is null || !ObjectStructure.IsCompact(owner));

    /// <summary>
    /// Whether a save writes a change of an entry of <c>[FileInfo]</c>, <c>[DeviceInfo]</c> or
    /// <c>[DeviceComissioning]</c>, named by its keyword.
    /// </summary>
    public bool Keeps(string keyword) => !IsXml || !NotKeptInXml.Contains(keyword);
}

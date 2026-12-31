using System.Globalization;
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
    // Section entries the XML formats have no place for, or that UpdateString of EdsDcfNet does not
    // change.
    private static readonly HashSet<string> NotKeptInXml =
        ["FileRevision", "Description", "LastEDS", "LSS_SerialNumber"];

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

    /// <summary>
    /// Whether a save writes a change of <c>RevisionNumber</c>. An XDD or XDC has it as its firmware
    /// version, which can be a text (<c>V1.04</c>) or be there more than once; then it is no revision
    /// number, and there is nothing a number could replace.
    /// </summary>
    public bool KeepsRevisionNumber(DeviceInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        DeviceVersion[] firmware = [.. info.Versions.Where(IsFirmware)];
        return !IsXml || firmware.Length == 0
            || (firmware.Length == 1 && uint.TryParse(firmware[0].Value, NumberStyles.None, CultureInfo.InvariantCulture, out _));
    }

    /// <summary>
    /// The change of <c>OrderCode</c>, and what takes it back. An XDD or XDC can list several order
    /// numbers; the order code is the first of them, and the others stay.
    /// </summary>
    public (Action Apply, Action Revert) ChangeOrderCode(DeviceInfo info, string orderCode)
    {
        ArgumentNullException.ThrowIfNull(info);
        string previous = info.OrderCode;
        DeviceOrderNumber? entry = info.OrderNumbers.FirstOrDefault();
        return Change(
            info.OrderNumbers,
            entry,
            new DeviceOrderNumber { Value = orderCode, ReadOnly = entry?.ReadOnly ?? true },
            () => info.OrderCode = orderCode,
            () => info.OrderCode = previous);
    }

    /// <summary>
    /// The change of <c>RevisionNumber</c>, and what takes it back. In an XDD or XDC it is the firmware
    /// version; the software and hardware versions stay.
    /// </summary>
    public (Action Apply, Action Revert) ChangeRevisionNumber(DeviceInfo info, uint revisionNumber)
    {
        ArgumentNullException.ThrowIfNull(info);
        uint previous = info.RevisionNumber;
        DeviceVersion? entry = info.Versions.FirstOrDefault(IsFirmware);
        return Change(
            info.Versions,
            entry,
            new DeviceVersion
            {
                Type = DeviceVersionType.Firmware,
                Value = revisionNumber.ToString(CultureInfo.InvariantCulture),
                ReadOnly = entry?.ReadOnly ?? true,
            },
            () => info.RevisionNumber = revisionNumber,
            () => info.RevisionNumber = previous);
    }

    private static bool IsFirmware(DeviceVersion version) => version.Type == DeviceVersionType.Firmware;

    // The library's writer takes the list, not the single property, as soon as the list has an entry,
    // so both say the same. EDS and DCF have no lists.
    private (Action Apply, Action Revert) Change<T>(List<T> list, T? entry, T replacement, Action set, Action reset)
        where T : class
    {
        if (!IsXml)
        {
            return (set, reset);
        }

        T[] before = [.. list];
        T[] after = entry is null ? [.. before, replacement] : [.. before.Select(e => ReferenceEquals(e, entry) ? replacement : e)];
        return (() => Put(after, set), () => Put(before, reset));

        void Put(T[] entries, Action setProperty)
        {
            list.Clear();
            list.AddRange(entries);
            setProperty();
        }
    }
}

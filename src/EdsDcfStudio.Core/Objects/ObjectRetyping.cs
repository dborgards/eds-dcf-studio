using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// Changes the object type of an object and the data type of an object or sub-object, with what
/// follows from it (docs/decisions/0017-object-lists-and-structure-changes.md).
/// </summary>
/// <remarks>
/// A change does not touch the object it starts from: it puts a new one in its place, so that
/// taking it back restores exactly what was there. Sub-objects that do not change are the same
/// instances in both. The object lists keep their entries, as the index stays.
/// </remarks>
public static class ObjectRetyping
{
    // CiA 301: FFh is not an element but describes the structure.
    private const byte StructureSubIndex = 0xFF;

    // A DEFTYPE or DEFSTRUCT is not among them: it belongs in an index range of its own, and the index stays.
    private static readonly byte[] InterchangeableTypes =
        [CanOpenObjectType.Var, CanOpenObjectType.Array, CanOpenObjectType.Record, CanOpenObjectType.Domain];

    /// <summary>
    /// The object types the object can be given, its own included, in the order VAR, ARRAY, RECORD,
    /// DOMAIN; empty when it cannot be changed.
    /// </summary>
    /// <remarks>
    /// Nothing is offered for an object in the compact form or of another object type. A VAR needs a
    /// data type, which its element takes over, and a file without sub-object sections of its index
    /// that the library did not load. A RECORD becomes an ARRAY only when its elements have one data
    /// type. An ARRAY or RECORD always becomes a VAR, which keeps one element
    /// (<see cref="ElementKeptByVar"/>). A DOMAIN becomes a VAR and a VAR a DOMAIN. In an XDD or XDC an
    /// object that refers to a parameter with <c>uniqueIDRef</c> stays what it is: the library cannot
    /// write the change into the file.
    /// </remarks>
    public static IReadOnlyList<byte> ObjectTypeChoices(DeviceDocument document, CanOpenObject target)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(target);
        if (ObjectStructure.IsCompact(target)
            || (!document.Format.IsIni() && RefersToParameter(target))
            || !InterchangeableTypes.Contains(target.ObjectType))
        {
            return [];
        }

        byte[] choices = [.. InterchangeableTypes.Where(t => t == target.ObjectType || CanBecome(document, target, t))];
        return choices.Length > 1 ? choices : [];
    }

    /// <summary>
    /// The sub-index whose value an ARRAY or RECORD keeps when it becomes a VAR: the lowest element;
    /// <see langword="null"/> when it has none.
    /// </summary>
    public static byte? ElementKeptByVar(CanOpenObject target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return Elements(target).Select(e => (byte?)e.Key).Min();
    }

    /// <summary>
    /// The data types that can be chosen for a VAR or DEFTYPE object (<paramref name="subIndex"/>
    /// <see langword="null"/>), for all elements of an ARRAY together (<see langword="null"/> as
    /// well) or for a sub-object of a RECORD: <see cref="ObjectStructure.NewDataTypes"/> and the
    /// current one; empty when the data type cannot be changed there.
    /// </summary>
    public static IReadOnlyList<ushort> DataTypeChoices(CanOpenObject target, byte? subIndex)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!HasDataType(target, subIndex))
        {
            return [];
        }

        return CurrentDataType(target, subIndex) is { } current && !ObjectStructure.NewDataTypes.Contains(current)
            ? [current, .. ObjectStructure.NewDataTypes]
            : ObjectStructure.NewDataTypes;
    }

    /// <summary>
    /// The data type of an object or sub-object; for an ARRAY the one all its elements share.
    /// <see langword="null"/> when there is none, or the elements differ.
    /// </summary>
    public static ushort? CurrentDataType(CanOpenObject target, byte? subIndex)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (subIndex is { } sub)
        {
            return target.SubObjects.TryGetValue(sub, out CanOpenSubObject? found) && found.DataType != 0 ? found.DataType : null;
        }

        if (target.ObjectType != CanOpenObjectType.Array)
        {
            return target.DataType;
        }

        ushort[] types = [.. Elements(target).Select(e => e.Value.DataType).Distinct()];
        return types is [var one] && one != 0 ? one : null;
    }

    /// <summary>
    /// Gives the object at <paramref name="index"/> another object type. VAR to ARRAY or RECORD
    /// makes the value of the VAR its element at sub-index 1; ARRAY or RECORD to VAR takes the
    /// value of the lowest element and drops the others, or makes an <c>UNSIGNED32</c> with access
    /// <c>rw</c> when there is none. VAR to DOMAIN drops the limits and the mapping; DOMAIN to VAR
    /// makes an <c>UNSIGNED32</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The object cannot be given this type; see <see cref="ObjectTypeChoices"/>.</exception>
    public static StructureChange ChangeObjectType(DeviceDocument document, ushort index, byte objectType)
    {
        CanOpenObject original = Find(document, index);
        if (objectType == original.ObjectType || !ObjectTypeChoices(document, original).Contains(objectType))
        {
            throw new InvalidOperationException(
                $"{ObjectDescriptions.Index(index)} cannot be made a {ObjectDescriptions.ObjectType(objectType)}.");
        }

        CanOpenObject changed;
        if (objectType == CanOpenObjectType.Domain)
        {
            changed = VarToDomain(original);
        }
        else if (original.ObjectType == CanOpenObjectType.Domain)
        {
            changed = DomainToVar(original);
        }
        else if (original.ObjectType == CanOpenObjectType.Var)
        {
            changed = FromVar(original, objectType);
        }
        else if (objectType == CanOpenObjectType.Var)
        {
            changed = ToVar(original);
        }
        else
        {
            changed = Copy(original);
            changed.ObjectType = objectType;
        }

        return Replace(document, original, changed, null);
    }

    /// <summary>
    /// Gives a VAR, all elements of an ARRAY or a sub-object of a RECORD another data type.
    /// Default value, limits and configured value stay, as they are written, where they are input
    /// the new type takes (<see cref="ValueInput"/>), and are removed where they are not.
    /// </summary>
    /// <exception cref="InvalidOperationException">The data type cannot be changed there; see <see cref="DataTypeChoices"/>.</exception>
    public static StructureChange ChangeDataType(DeviceDocument document, ushort index, byte? subIndex, ushort dataType)
    {
        CanOpenObject original = Find(document, index);
        if (!DataTypeChoices(original, subIndex).Contains(dataType))
        {
            throw new InvalidOperationException(
                $"The data type of {ObjectDescriptions.Index(index)} cannot be changed to {ObjectDescriptions.DataType(dataType)}.");
        }

        CanOpenObject changed = Copy(original);
        if (subIndex is { } sub)
        {
            changed.SubObjects[sub] = Retyped(original, sub, dataType);
        }
        else if (original.ObjectType == CanOpenObjectType.Array)
        {
            foreach ((byte element, _) in Elements(original))
            {
                changed.SubObjects[element] = Retyped(original, element, dataType);
            }

        }
        else
        {
            changed.DataType = dataType;
            changed.DefaultValue = Keep(changed.DefaultValue, dataType);
            changed.LowLimit = Keep(changed.LowLimit, dataType);
            changed.HighLimit = Keep(changed.HighLimit, dataType);
            changed.ParameterValue = Keep(changed.ParameterValue, dataType);
        }

        return Replace(document, original, changed, subIndex);
    }

    private static bool RefersToParameter(CanOpenObject target)
        => !string.IsNullOrEmpty(target.UniqueIdRef) || target.SubObjects.Values.Any(s => !string.IsNullOrEmpty(s.UniqueIdRef));

    private static bool CanBecome(DeviceDocument document, CanOpenObject target, byte objectType)
    {
        if (target.ObjectType == CanOpenObjectType.Domain || objectType == CanOpenObjectType.Domain)
        {
            return (target.ObjectType == CanOpenObjectType.Var || objectType == CanOpenObjectType.Var) && target.SubObjects.Count == 0;
        }

        if (target.ObjectType == CanOpenObjectType.Var)
        {
            // The new object is made as a new one is, and that needs a name.
            return target.DataType is not null && target.SubObjects.Count == 0 && !HasSubSections(document, target.Index)
                && !string.IsNullOrWhiteSpace(target.ParameterName);
        }

        return objectType != CanOpenObjectType.Array || Elements(target).Select(e => e.Value.DataType).Distinct().Count() <= 1;
    }

    // Whether a value of this place has a data type of its own to change.
    private static bool HasDataType(CanOpenObject target, byte? subIndex)
    {
        if (ObjectStructure.IsCompact(target))
        {
            return false;
        }

        if (subIndex is { } sub)
        {
            return target.ObjectType == CanOpenObjectType.Record
                && sub is not (0 or StructureSubIndex)
                && target.SubObjects.TryGetValue(sub, out CanOpenSubObject? found)
                && found.ObjectType == CanOpenObjectType.Var;
        }

        if (target.ObjectType is CanOpenObjectType.Var or CanOpenObjectType.DefType)
        {
            return target.SubObjects.Count == 0;
        }

        // UpdateString does not write the DataType of an ARRAY: a line the ARRAY has would keep
        // the old type beside elements of the new one.
        return target.ObjectType == CanOpenObjectType.Array
            && target.DataType is null
            && Elements(target).Any()
            && Elements(target).All(e => e.Value.ObjectType == CanOpenObjectType.Var);
    }

    // Stray [2000sub1] sections, which a new element would be written over.
    private static bool HasSubSections(DeviceDocument document, ushort index)
        => ObjectStructure.UnloadedSubIndexes(document, index).Count > 0;

    private static IEnumerable<KeyValuePair<byte, CanOpenSubObject>> Elements(CanOpenObject target)
        => target.SubObjects.Where(s => s.Key is not (0 or StructureSubIndex));

    private static CanOpenObject Find(DeviceDocument document, ushort index)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.ObjectDictionary.Objects.TryGetValue(index, out CanOpenObject? found)
            ? found
            : throw new ArgumentException($"There is no object {ObjectDescriptions.Index(index)}.", nameof(index));
    }

    private static StructureChange Replace(DeviceDocument document, CanOpenObject original, CanOpenObject changed, byte? subIndex)
    {
        return new StructureChange(
            original.Index,
            subIndex,
            () => document.ObjectDictionary.Objects[original.Index] = changed,
            () => document.ObjectDictionary.Objects[original.Index] = original);
    }

    // A new object that says what the original says and holds the very same sub-objects.
    private static CanOpenObject Copy(CanOpenObject original)
    {
        CanOpenObject copy = ObjectCopy.To(original, original.Index);
        foreach ((byte subIndex, CanOpenSubObject sub) in original.SubObjects)
        {
            copy.SubObjects[subIndex] = sub;
        }

        return copy;
    }

    private static CanOpenSubObject Retyped(CanOpenObject original, byte subIndex, ushort dataType)
    {
        CanOpenSubObject sub = ObjectCopy.To(original, original.Index).SubObjects[subIndex];
        sub.DataType = dataType;
        sub.DefaultValue = Keep(sub.DefaultValue, dataType);
        sub.LowLimit = Keep(sub.LowLimit, dataType);
        sub.HighLimit = Keep(sub.HighLimit, dataType);
        sub.ParameterValue = Keep(sub.ParameterValue, dataType);
        return sub;
    }

    // The text as it is when the type takes it; otherwise no value. Never rewritten.
    private static string? Keep(string? value, ushort dataType) => ValueInput.Check(value, dataType).IsValid ? value : null;

    // The VAR becomes the element at sub-index 1 of an object made as a new ARRAY or RECORD is.
    private static CanOpenObject FromVar(CanOpenObject original, byte objectType)
    {
        CanOpenObject created = ObjectStructure.CreateObject(original.Index, original.ParameterName, objectType, 0);
        created.ObjFlags = original.ObjFlags;
        created.Denotation = original.Denotation;
        created.UniqueIdRef = original.UniqueIdRef;
        created.UploadFile = original.UploadFile;
        created.DownloadFile = original.DownloadFile;
        created.ObjectLinks.AddRange(original.ObjectLinks);
        foreach (KeyValuePair<string, string> entry in original.RemainingEntries)
        {
            created.RemainingEntries.Add(entry.Key, entry.Value);
        }

        var element = new CanOpenSubObject
        {
            SubIndex = 1,
            ParameterName = original.ParameterName,
            ObjectType = CanOpenObjectType.Var,
            DataType = original.DataType!.Value,
            AccessType = original.AccessType,
            DefaultValue = original.DefaultValue,
            LowLimit = original.LowLimit,
            HighLimit = original.HighLimit,
            PdoMappingMode = original.PdoMappingMode,
            ParameterValue = original.ParameterValue,
            ObjFlags = original.ObjFlags,
            InvertedSrad = original.InvertedSrad,
            ParamRefd = original.ParamRefd,
        };
        if (original.SrdoMappingSpecified)
        {
            element.SrdoMapping = original.SrdoMapping;
        }

        created.SubObjects.Add(1, element);
        created.SubNumber = 2;
        created.SubObjects[0].DefaultValue = "1";
        return created;
    }

    // A DOMAIN has neither limits nor a mapping: a save would not write them.
    private static CanOpenObject VarToDomain(CanOpenObject original)
    {
        CanOpenObject domain = ObjectCopy.To(original, original.Index);
        domain.ObjectType = CanOpenObjectType.Domain;
        domain.DataType = CanOpenDataType.Domain;
        domain.DefaultValue = Keep(domain.DefaultValue, CanOpenDataType.Domain);
        domain.ParameterValue = Keep(domain.ParameterValue, CanOpenDataType.Domain);
        domain.LowLimit = null;
        domain.HighLimit = null;
        domain.PdoMappingMode = default;
        domain.InvertedSrad = null;
        if (domain.SrdoMappingSpecified)
        {
            domain.SrdoMapping = default;
        }

        return domain;
    }

    // The files a DOMAIN is transferred with mean nothing for a value.
    private static CanOpenObject DomainToVar(CanOpenObject original)
    {
        CanOpenObject variable = ObjectCopy.To(original, original.Index);
        variable.ObjectType = CanOpenObjectType.Var;
        variable.DataType = CanOpenDataType.Unsigned32;
        variable.DefaultValue = Keep(variable.DefaultValue, CanOpenDataType.Unsigned32);
        variable.ParameterValue = Keep(variable.ParameterValue, CanOpenDataType.Unsigned32);
        variable.UploadFile = null;
        variable.DownloadFile = null;
        return variable;
    }

    // The lowest element, where there is one, becomes the value of the VAR; its name goes with it,
    // and so do the other elements.
    private static CanOpenObject ToVar(CanOpenObject original)
    {
        CanOpenObject variable = ObjectCopy.To(original, original.Index);
        CanOpenSubObject? element = ElementKeptByVar(original) is { } kept ? variable.SubObjects[kept] : null;
        variable.SubObjects.Clear();
        variable.SubNumber = null;
        variable.CompactSubObj = null;
        variable.ObjectType = CanOpenObjectType.Var;
        if (element is null)
        {
            variable.DataType = CanOpenDataType.Unsigned32;
            variable.AccessType = AccessType.ReadWrite;
            variable.DefaultValue = null;
            variable.LowLimit = null;
            variable.HighLimit = null;
            variable.ParameterValue = null;
            variable.PdoMapping = false;
            return variable;
        }

        variable.DataType = element.DataType == 0 ? null : element.DataType;
        variable.AccessType = element.AccessType;
        variable.DefaultValue = element.DefaultValue;
        variable.LowLimit = element.LowLimit;
        variable.HighLimit = element.HighLimit;
        variable.ParameterValue = element.ParameterValue;
        variable.PdoMappingMode = element.PdoMappingMode;
        variable.InvertedSrad = element.InvertedSrad;
        variable.ParamRefd = element.ParamRefd;
        if (element.SrdoMappingSpecified)
        {
            variable.SrdoMapping = element.SrdoMapping;
        }

        if (variable.ObjFlags == 0)
        {
            variable.ObjFlags = element.ObjFlags;
        }

        // What only the element says is kept; what the object says itself stays.
        if (string.IsNullOrEmpty(variable.Denotation))
        {
            variable.Denotation = element.Denotation;
        }

        if (string.IsNullOrEmpty(variable.UniqueIdRef))
        {
            variable.UniqueIdRef = element.UniqueIdRef;
        }

        foreach (KeyValuePair<string, string> entry in element.RemainingEntries)
        {
            variable.RemainingEntries.TryAdd(entry.Key, entry.Value);
        }

        return variable;
    }
}

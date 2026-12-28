using System.Globalization;
using System.Numerics;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// The members of a DEFSTRUCT, the object that defines a structured data type: each sub-object
/// holds, as its value, the index of the data type the member has
/// (docs/decisions/0017-object-lists-and-structure-changes.md).
/// </summary>
public static class StructureDefinition
{
    /// <summary>Whether the sub-object is a member whose data type can be changed.</summary>
    /// <param name="owner">The object.</param>
    /// <param name="subIndex">The sub-object; <see langword="null"/> for the object itself.</param>
    public static bool IsMember(CanOpenObject owner, byte? subIndex)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return owner.ObjectType == CanOpenObjectType.DefStruct
            && !ObjectStructure.IsCompact(owner)
            && subIndex is { } sub and not (0 or 0xFF)
            && owner.SubObjects.TryGetValue(sub, out CanOpenSubObject? member)
            && ObjectAttributes.CanEdit(owner, sub, EntryAttribute.DefaultValue)
            && member.ObjectType == CanOpenObjectType.Var;
    }

    /// <summary>The data type a member names; <see langword="null"/> when its value is no index.</summary>
    public static ushort? MemberType(CanOpenObject owner, byte subIndex)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return ValueNotation.TryParseInteger(owner.SubObjects[subIndex].DefaultValue, out BigInteger number)
            && number > 0 && number <= ushort.MaxValue
                ? (ushort)number
                : null;
    }

    /// <summary>
    /// The data types a member can be given: <see cref="ObjectStructure.NewDataTypes"/>, then the DEFTYPE
    /// objects of the file by their index. Not a DEFSTRUCT: CiA 301 (7.4.1) composes structures of standard
    /// data types. For a member that is an UNSIGNED8, as in old implementations, only what fits into it.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="owner">The DEFSTRUCT.</param>
    /// <param name="subIndex">The member, whose current type is offered too; <see langword="null"/> for a new one.</param>
    public static IReadOnlyList<ushort> TypeChoices(DeviceDocument document, CanOpenObject owner, byte? subIndex = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(owner);
        List<ushort> types =
        [
            .. ObjectStructure.NewDataTypes,
            .. document.ObjectDictionary.Objects.Values
                .Where(o => o.ObjectType == CanOpenObjectType.DefType && !ObjectStructure.NewDataTypes.Contains(o.Index))
                .Select(o => o.Index)
                .Order(),
        ];
        if (subIndex is { } sub)
        {
            if (owner.SubObjects[sub].DataType == CanOpenDataType.Unsigned8)
            {
                types.RemoveAll(t => t > byte.MaxValue);
            }

            if (MemberType(owner, sub) is { } current && !types.Contains(current))
            {
                types.Insert(0, current);
            }
        }

        return types;
    }

    /// <summary>
    /// How a data type is named: as CiA 301 names it, or by its index, with the name the file gives it
    /// where it defines it.
    /// </summary>
    public static string TypeName(DeviceDocument document, ushort dataType)
    {
        ArgumentNullException.ThrowIfNull(document);
        string name = ObjectDescriptions.DataType(dataType);
        return CanOpenDataType.GetName(dataType) is null && document.ObjectDictionary.Objects.TryGetValue(dataType, out CanOpenObject? defined)
            ? $"{name} {defined.ParameterName}"
            : name;
    }

    /// <summary>Gives a member another data type, in the notation its value has.</summary>
    /// <exception cref="InvalidOperationException">It is no member that can be changed; see <see cref="IsMember"/>.</exception>
    public static StructureChange ChangeMemberType(DeviceDocument document, ushort index, byte subIndex, ushort dataType)
    {
        ArgumentNullException.ThrowIfNull(document);
        CanOpenObject owner = document.ObjectDictionary.Objects[index];
        if (!IsMember(owner, subIndex))
        {
            throw new InvalidOperationException($"{ObjectDescriptions.Index(index)} has no member {subIndex}.");
        }

        CanOpenSubObject member = owner.SubObjects[subIndex];
        string? before = member.DefaultValue;
        string after = MemberType(owner, subIndex) is null ? Value(dataType) : ValueNotation.WriteLike(dataType, before!, CanOpenDataType.Unsigned16);
        return new StructureChange(index, subIndex, () => member.DefaultValue = after, () => member.DefaultValue = before);
    }

    // What an SDO reads there: the index of the data type as an UNSIGNED16 (CiA 301, 7.4.7.1), which nothing can change.
    internal static CanOpenSubObject NewMember(byte subIndex, string name, ushort dataType) => new()
    {
        SubIndex = subIndex,
        ParameterName = name,
        ObjectType = CanOpenObjectType.Var,
        DataType = CanOpenDataType.Unsigned16,
        AccessType = AccessType.ReadOnly,
        DefaultValue = Value(dataType),
    };

    private static string Value(ushort dataType) => string.Create(CultureInfo.InvariantCulture, $"0x{dataType:X4}");
}

using System.Globalization;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Objects;

/// <summary>Why a typed index was not accepted for a new or moved object.</summary>
public enum IndexProblem
{
    /// <summary>Nothing: the index was accepted.</summary>
    None,

    /// <summary>The text is empty or not a hexadecimal number.</summary>
    NotAnIndex,

    /// <summary>The number is not in 0x1000 … 0xFFFF or, for a data type definition, not in 0x0001 … 0x025F.</summary>
    OutOfRange,

    /// <summary>The object dictionary has an object at the index.</summary>
    Exists,

    /// <summary>The file has sections of this index that no object list names; an object there would overwrite them.</summary>
    UsedByFile,

    /// <summary>
    /// The file, as last read or saved, has an object here, removed or moved away since, with a
    /// default value or limit that a save would leave to an object of the new type: neither that
    /// type nor the old one writes the key.
    /// </summary>
    KeepsValues,
}

/// <summary>Why a typed sub-index was not accepted for a sub-object.</summary>
public enum SubIndexProblem
{
    /// <summary>Nothing: the sub-index was accepted.</summary>
    None,

    /// <summary>The text is empty or not a hexadecimal number.</summary>
    NotASubIndex,

    /// <summary>The number is not in 0x01 … 0xFE.</summary>
    OutOfRange,

    /// <summary>The object has a sub-object at the sub-index.</summary>
    Exists,

    /// <summary>The file has a section of this sub-index that was not loaded; a sub-object there would overwrite it.</summary>
    UsedByFile,
}

/// <summary>Why the object named before the colon of an <c>index:sub-index</c> takes no sub-object.</summary>
public enum TargetProblem
{
    /// <summary>Nothing: the object takes sub-objects.</summary>
    None,

    /// <summary>The text is empty or not a hexadecimal number.</summary>
    NotAnIndex,

    /// <summary>The number is no 16-bit index.</summary>
    OutOfRange,

    /// <summary>The object dictionary has no object at the index.</summary>
    Missing,

    /// <summary>The object is no ARRAY or RECORD.</summary>
    NoSubObjects,

    /// <summary>The object is stored with <c>CompactSubObj</c>.</summary>
    Compact,
}

/// <summary>Checks what the user types to add to the object dictionary. Pure: no UI, no file.</summary>
public static class StructureInput
{
    /// <summary>Checks an index for a new object: hexadecimal, with or without <c>0x</c>, and free.</summary>
    /// <param name="input">The text the user typed; <see langword="null"/> is empty.</param>
    /// <param name="document">The document the object is to be added to.</param>
    /// <param name="objectType">The object type of the object that is to take the index.</param>
    /// <returns>The problem and, without one, the index.</returns>
    public static (IndexProblem Problem, ushort Index) CheckIndex(string? input, DeviceDocument document, byte objectType)
    {
        ArgumentNullException.ThrowIfNull(document);
        (IndexProblem problem, ushort index) = ParseIndex(input);
        if (problem != IndexProblem.None)
        {
            return (problem, 0);
        }

        problem = CheckIndex(index, document, objectType, () => ObjectsInFile(document));
        return (problem, problem == IndexProblem.None ? index : (ushort)0);
    }

    /// <summary>Reads an index, without asking whether an object can have it: hexadecimal, with or without <c>0x</c>.</summary>
    /// <param name="input">The text the user typed; <see langword="null"/> is empty.</param>
    public static (IndexProblem Problem, ushort Index) ParseIndex(string? input)
        => HexDigits(input) is not { } text ? (IndexProblem.NotAnIndex, (ushort)0)
            : ushort.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort index)
                ? (IndexProblem.None, index)
                : (IndexProblem.OutOfRange, (ushort)0);

    /// <summary>Checks whether the indexes of new objects are in the range of their object type and free.</summary>
    /// <param name="document">The document the objects are to be added to.</param>
    /// <param name="objects">The index and the object type of each.</param>
    /// <returns>The first problem and the index it is about.</returns>
    internal static (IndexProblem Problem, ushort Index) CheckIndexes(DeviceDocument document, IEnumerable<(ushort Index, byte ObjectType)> objects)
    {
        // Both paste and batch editing share the same index checks. Read the file only once.
        var inFile = new Lazy<IReadOnlyDictionary<ushort, CanOpenObject>>(() => ObjectsInFile(document));
        foreach ((ushort index, byte objectType) in objects)
        {
            IndexProblem problem = CheckIndex(index, document, objectType, () => inFile.Value);
            if (problem != IndexProblem.None)
            {
                return (problem, index);
            }
        }

        return (IndexProblem.None, 0);
    }

    /// <summary>Whether an object of this type can take the index.</summary>
    /// <param name="index">The index.</param>
    /// <param name="document">The document of the object.</param>
    /// <param name="objectType">The object type of the object that is to take the index.</param>
    /// <param name="inFile">The objects as the text of the file has them; asked for only when the index is free.</param>
    /// <param name="vacated">The indexes whose objects move away in the same change.</param>
    internal static IndexProblem CheckIndex(
        int index, DeviceDocument document, byte objectType,
        Func<IReadOnlyDictionary<ushort, CanOpenObject>> inFile, IReadOnlySet<ushort>? vacated = null)
    {
        if (index > ushort.MaxValue || !ObjectStructure.IsIndexFor(objectType, (ushort)index))
        {
            return IndexProblem.OutOfRange;
        }

        ushort wanted = (ushort)index;
        if (vacated?.Contains(wanted) != true)
        {
            if (document.ObjectDictionary.Objects.ContainsKey(wanted))
            {
                return IndexProblem.Exists;
            }

            if (ObjectStructure.SectionsOf(document).Keys.Any(s => ObjectStructure.BelongsTo(s, wanted)))
            {
                return IndexProblem.UsedByFile;
            }
        }

        return inFile().TryGetValue(wanted, out CanOpenObject? written) && WouldInherit(written, objectType)
            ? IndexProblem.KeepsValues
            : IndexProblem.None;
    }

    /// <summary>
    /// The two parts of an <c>index:sub-index</c> as typed, split at the first colon;
    /// <see langword="null"/> for a text without a colon, which names an object only.
    /// </summary>
    /// <param name="input">The text the user typed; <see langword="null"/> is empty.</param>
    public static (string Index, string SubIndex)? SplitAddress(string? input)
    {
        int colon = input?.IndexOf(':', StringComparison.Ordinal) ?? -1;
        return colon < 0 ? null : (input![..colon], input[(colon + 1)..]);
    }

    /// <summary>
    /// Checks the index of an object a sub-object is to be added to: hexadecimal, with or without
    /// <c>0x</c>, and of an ARRAY or RECORD that is not stored in the compact form. Whether the
    /// sub-index is free is for <see cref="CheckSubIndex"/>.
    /// </summary>
    /// <param name="input">The text before the colon; <see langword="null"/> is empty.</param>
    /// <param name="document">The document of the object.</param>
    /// <returns>The problem, the index where the text is one, and the object where there is one.</returns>
    public static (TargetProblem Problem, ushort Index, CanOpenObject? Target) CheckTarget(string? input, DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (HexDigits(input) is not { } text)
        {
            return (TargetProblem.NotAnIndex, 0, null);
        }

        if (!ushort.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort index))
        {
            return (TargetProblem.OutOfRange, 0, null);
        }

        if (!document.ObjectDictionary.Objects.TryGetValue(index, out CanOpenObject? target))
        {
            return (TargetProblem.Missing, index, null);
        }

        if (ObjectStructure.IsCompact(target))
        {
            return (TargetProblem.Compact, index, target);
        }

        return (target.ObjectType is CanOpenObjectType.Array or CanOpenObjectType.Record ? TargetProblem.None : TargetProblem.NoSubObjects, index, target);
    }

    /// <summary>Checks a sub-index for a new or moved sub-object: hexadecimal, with or without <c>0x</c>, and free.</summary>
    /// <param name="input">The text the user typed; <see langword="null"/> is empty.</param>
    /// <param name="document">The document of the object.</param>
    /// <param name="target">The object the sub-object belongs to.</param>
    /// <returns>The problem and, without one, the sub-index.</returns>
    public static (SubIndexProblem Problem, byte SubIndex) CheckSubIndex(string? input, DeviceDocument document, CanOpenObject target)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(target);
        if (HexDigits(input) is not { } text)
        {
            return (SubIndexProblem.NotASubIndex, 0);
        }

        if (!byte.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte subIndex))
        {
            return (SubIndexProblem.OutOfRange, 0);
        }

        SubIndexProblem problem = CheckSubIndex(subIndex, document, target);
        return (problem, problem == SubIndexProblem.None ? subIndex : (byte)0);
    }

    /// <summary>Whether a sub-object can take the sub-index.</summary>
    /// <param name="subIndex">The sub-index.</param>
    /// <param name="document">The document of the object.</param>
    /// <param name="target">The object the sub-object belongs to.</param>
    /// <param name="vacated">The sub-indices whose sub-objects move away in the same change.</param>
    internal static SubIndexProblem CheckSubIndex(
        int subIndex, DeviceDocument document, CanOpenObject target, IReadOnlySet<byte>? vacated = null)
    {
        if (subIndex is < 1 or > ObjectStructure.HighestSubIndex)
        {
            return SubIndexProblem.OutOfRange;
        }

        byte wanted = (byte)subIndex;
        if (vacated?.Contains(wanted) != true && target.SubObjects.ContainsKey(wanted))
        {
            return SubIndexProblem.Exists;
        }

        return ObjectStructure.UnloadedSubIndexes(document, target.Index).Contains(wanted)
            ? SubIndexProblem.UsedByFile
            : SubIndexProblem.None;
    }

    /// <summary>Checks a parameter name for a new object or sub-object: required, one line.</summary>
    public static ValueInputResult CheckName(string? input)
    {
        ValueInputResult result = ValueInput.Check(input, null);
        return result is { IsValid: true, Value: null } ? new ValueInputResult(ValueInputProblem.Required, null) : result;
    }

    // UpdateString takes a line out when the object type of the file or the new one writes the key.
    // When neither does, the line stays, and the new object would be read with it.
    private static bool WouldInherit(CanOpenObject written, byte objectType)
    {
        (EntryAttribute Attribute, string? Value)[] values =
        [
            (EntryAttribute.DefaultValue, written.DefaultValue),
            (EntryAttribute.LowLimit, written.LowLimit),
            (EntryAttribute.HighLimit, written.HighLimit),
        ];
        return values.Any(v => !string.IsNullOrEmpty(v.Value)
            && !ObjectAttributes.Writes(written.ObjectType, v.Attribute)
            && !ObjectAttributes.Writes(objectType, v.Attribute));
    }

    // The objects the text of an opened EDS or DCF has, whatever the model has now; none for an XDD
    // or XDC, whose save leaves nothing of a removed object.
    internal static IReadOnlyDictionary<ushort, CanOpenObject> ObjectsInFile(DeviceDocument document)
        => (document.SourceText, document.Format) switch
        {
            ({ } text, DeviceDescriptionFormat.Eds) => CanOpenFile.Eds.ReadString(text).ObjectDictionary.Objects,
            ({ } text, DeviceDescriptionFormat.Dcf) => CanOpenFile.Dcf.ReadString(text).ObjectDictionary.Objects,
            _ => new Dictionary<ushort, CanOpenObject>(),
        };

    // A number typed in hexadecimal; one too large for any index is still a number, above all of them.
    internal static int? ReadHexadecimal(string? input)
        => HexDigits(input) is not { } text ? null
            : int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int number) && number is >= 0 and <= 0xFFFFFF ? number
            : 0xFFFFFF;

    // The digits of a hexadecimal number as typed, without 0x; null when it is none.
    internal static string? HexDigits(string? input)
    {
        string text = input?.Trim() ?? string.Empty;
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }

        return text.Length > 0 && text.All(char.IsAsciiHexDigit) ? text : null;
    }
}

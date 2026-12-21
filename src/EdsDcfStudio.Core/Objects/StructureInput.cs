using System.Globalization;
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

    /// <summary>The number is not in 0x1000 … 0xFFFF.</summary>
    OutOfRange,

    /// <summary>The object dictionary has an object at the index.</summary>
    Exists,

    /// <summary>The file has sections of this index that no object list names; an object there would overwrite them.</summary>
    UsedByFile,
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

/// <summary>Checks what the user types to add to the object dictionary. Pure: no UI, no file.</summary>
public static class StructureInput
{
    /// <summary>Checks an index for a new object: hexadecimal, with or without <c>0x</c>, and free.</summary>
    /// <param name="input">The text the user typed; <see langword="null"/> is empty.</param>
    /// <param name="document">The document the object is to be added to.</param>
    /// <returns>The problem and, without one, the index.</returns>
    public static (IndexProblem Problem, ushort Index) CheckIndex(string? input, DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (HexDigits(input) is not { } text)
        {
            return (IndexProblem.NotAnIndex, 0);
        }

        if (!ushort.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort index)
            || index < ObjectStructure.LowestIndex)
        {
            return (IndexProblem.OutOfRange, 0);
        }

        if (document.ObjectDictionary.Objects.ContainsKey(index))
        {
            return (IndexProblem.Exists, 0);
        }

        return ObjectStructure.SectionsOf(document).Keys.Any(s => ObjectStructure.BelongsTo(s, index))
            ? (IndexProblem.UsedByFile, (ushort)0)
            : (IndexProblem.None, index);
    }

    /// <summary>Checks a sub-index to move a sub-object to: hexadecimal, with or without <c>0x</c>, and free.</summary>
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

        if (!byte.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte subIndex)
            || subIndex is 0 or > ObjectStructure.HighestSubIndex)
        {
            return (SubIndexProblem.OutOfRange, 0);
        }

        if (target.SubObjects.ContainsKey(subIndex))
        {
            return (SubIndexProblem.Exists, 0);
        }

        return ObjectStructure.UnloadedSubIndexes(document, target.Index).Contains(subIndex)
            ? (SubIndexProblem.UsedByFile, (byte)0)
            : (SubIndexProblem.None, subIndex);
    }

    /// <summary>Checks a parameter name for a new object or sub-object: required, one line.</summary>
    public static ValueInputResult CheckName(string? input)
    {
        ValueInputResult result = ValueInput.Check(input, null);
        return result is { IsValid: true, Value: null } ? new ValueInputResult(ValueInputProblem.Required, null) : result;
    }

    // The digits of a hexadecimal number as typed, without 0x; null when it is none.
    private static string? HexDigits(string? input)
    {
        string text = input?.Trim() ?? string.Empty;
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }

        return text.Length > 0 && text.All(char.IsAsciiHexDigit) ? text : null;
    }
}

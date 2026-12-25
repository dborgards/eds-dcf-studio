using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Comparison;

/// <summary>How an entry of a comparison came out, seen from the left document to the right one.</summary>
public enum DifferenceKind
{
    /// <summary>Only the right document has it.</summary>
    Added,

    /// <summary>Only the left document has it.</summary>
    Removed,

    /// <summary>Both have it, and it says something else.</summary>
    Changed,
}

/// <summary>What a difference is about; the filter of a comparison works on it.</summary>
public enum DifferenceCategory
{
    /// <summary>Default, limits, configured value, identity numbers, commissioning.</summary>
    Value,

    /// <summary>What there is and what it is: objects, types, access, PDO mapping, capabilities of the device.</summary>
    Structure,

    /// <summary>Text for people: names, descriptions, file information, comments.</summary>
    Description,
}

/// <summary>One attribute that differs.</summary>
/// <param name="Name">The key as the file spells it (<c>DefaultValue</c>), or <see cref="ObjectList"/>.</param>
/// <param name="Left">What the left document says; empty when it says nothing.</param>
/// <param name="Right">What the right document says; empty when it says nothing.</param>
/// <param name="Category">What the difference is about.</param>
public sealed record AttributeDifference(string Name, string Left, string Right, DifferenceCategory Category)
{
    /// <summary>
    /// The <see cref="Name"/> for the list an object is in; the values are the section names
    /// (<c>OptionalObjects</c>). No key of the file, so the view names it.
    /// </summary>
    public const string ObjectList = "";
}

/// <summary>An object, a sub-object or another section that differs.</summary>
/// <param name="Kind">Added, removed or changed.</param>
/// <param name="Index">The index of the object; <see langword="null"/> for any other section.</param>
/// <param name="SubIndex">The sub-index of a sub-object.</param>
/// <param name="Name">The name of the object (the right document's when it is there), or the section as the file spells it (<c>[DeviceInfo]</c>, an XML path).</param>
/// <param name="Category">What an entry that is on one side only is about; a changed entry says so for each attribute.</param>
/// <param name="Attributes">The attributes that differ; empty unless <paramref name="Kind"/> is <see cref="DifferenceKind.Changed"/>.</param>
/// <param name="SubObjectCount">The sub-objects that come or go with an object that is on one side only.</param>
public sealed record ComparisonEntry(
    DifferenceKind Kind,
    ushort? Index,
    byte? SubIndex,
    string Name,
    DifferenceCategory Category,
    IReadOnlyList<AttributeDifference> Attributes,
    int SubObjectCount = 0)
{
    /// <summary><c>0x1018</c> or <c>0x1018:01</c>; empty for a section that is no object.</summary>
    public string Address => (Index, SubIndex) switch
    {
        ({ } index, { } sub) => $"{ObjectDescriptions.Index(index)}:{sub:X2}",
        ({ } index, _) => ObjectDescriptions.Index(index),
        _ => string.Empty,
    };
}

/// <summary>Which differences are wanted.</summary>
/// <param name="Values">Show differences of <see cref="DifferenceCategory.Value"/>.</param>
/// <param name="Structure">Show differences of <see cref="DifferenceCategory.Structure"/>.</param>
/// <param name="Descriptions">Show differences of <see cref="DifferenceCategory.Description"/>.</param>
/// <param name="SafetyObjects">Show these objects only, the safety-relevant ones (<see cref="Mapping.SafetyObjects"/>); <see langword="null"/> for everything.</param>
public sealed record ComparisonFilter(bool Values = true, bool Structure = true, bool Descriptions = true, IReadOnlySet<ushort>? SafetyObjects = null)
{
    /// <summary>Whether differences of <paramref name="category"/> are wanted.</summary>
    public bool Includes(DifferenceCategory category) => category switch
    {
        DifferenceCategory.Value => Values,
        DifferenceCategory.Structure => Structure,
        _ => Descriptions,
    };

    /// <summary>
    /// The entries with a wanted difference. Of a changed entry only the wanted attributes are
    /// left; one without any is left out.
    /// </summary>
    public IReadOnlyList<ComparisonEntry> Apply(IReadOnlyList<ComparisonEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        List<ComparisonEntry> wanted = [];
        foreach (ComparisonEntry entry in entries.Where(e => SafetyObjects is null || (e.Index is { } index && SafetyObjects.Contains(index))))
        {
            if (entry.Kind != DifferenceKind.Changed)
            {
                if (Includes(entry.Category))
                {
                    wanted.Add(entry);
                }

                continue;
            }

            AttributeDifference[] attributes = [.. entry.Attributes.Where(a => Includes(a.Category))];
            if (attributes.Length > 0)
            {
                wanted.Add(attributes.Length == entry.Attributes.Count ? entry : entry with { Attributes = attributes });
            }
        }

        return wanted;
    }
}

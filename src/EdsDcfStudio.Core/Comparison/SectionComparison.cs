using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Comparison;

/// <summary>Compares everything but the objects, in the canonical text of the library's writers.</summary>
internal static class SectionComparison
{
    private const string Commissioning = "[DeviceComissioning]";

    private static readonly HashSet<string> ObjectLists = new(StringComparer.OrdinalIgnoreCase)
    {
        "[MandatoryObjects]", "[OptionalObjects]", "[ManufacturerObjects]",
    };

    /// <summary>Lists the differences outside the object dictionary, one entry for each section or element.</summary>
    /// <param name="left">The left document as the library writes it.</param>
    /// <param name="right">The right document as the library writes it, in the same syntax.</param>
    /// <param name="isIni">Whether the texts are INI; otherwise XML.</param>
    /// <param name="sameKind">Whether both are device types or both are configurations.</param>
    public static IEnumerable<ComparisonEntry> Compare(string left, string right, bool isIni, bool sameKind)
        => ConversionComparison.Compare(left, right, isIni)
            .Where(loss => loss.Index is null && !IsAboutObjects(loss) && (sameKind || !IsOnlyInConfigurations(loss)))
            .GroupBy(loss => loss.Place)
            .SelectMany(Entries);

    // One entry for each place, and one for each part of it that is on one side only.
    private static IEnumerable<ComparisonEntry> Entries(IGrouping<string, ConversionLoss> place)
    {
        List<AttributeDifference> attributes = [];
        foreach (ConversionLoss loss in place)
        {
            if (loss.Item.Length == 0 && loss.Before.Length == 0 && loss.After.Length == 0)
            {
                yield return new ComparisonEntry(
                    loss.Kind == ConversionLossKind.Added ? DifferenceKind.Added : DifferenceKind.Removed,
                    null, null, place.Key, CategoryOf(place.Key, string.Empty), []);
                continue;
            }

            // An XML element that has content but no text of its own has nothing to show but its name.
            bool nameOnly = loss.Before.Length == 0 && loss.After.Length == 0;
            attributes.Add(new AttributeDifference(
                loss.Item.Length > 0 ? loss.Item : place.Key[(place.Key.LastIndexOf('/') + 1)..],
                nameOnly && loss.Kind != ConversionLossKind.Added ? loss.Item : loss.Before,
                nameOnly && loss.Kind == ConversionLossKind.Added ? loss.Item : loss.After,
                CategoryOf(place.Key, loss.Item)));
        }

        if (attributes.Count > 0)
        {
            yield return new ComparisonEntry(DifferenceKind.Changed, null, null, place.Key, attributes[0].Category, attributes);
        }
    }

    // The object lists follow from the objects, which are compared by themselves. A list with its
    // first or without its last object comes or goes as a whole section.
    private static bool IsAboutObjects(ConversionLoss loss)
        => loss.Place.EndsWith("CANopenObjectList", StringComparison.Ordinal) || ObjectLists.Contains(loss.Place);

    private static bool IsOnlyInConfigurations(ConversionLoss loss)
        => loss.Place.Equals(Commissioning, StringComparison.OrdinalIgnoreCase)
            || loss.Place.Contains("deviceCommissioning", StringComparison.OrdinalIgnoreCase)
            || loss.Item.Equals("deviceCommissioning", StringComparison.OrdinalIgnoreCase)
            || loss.Item.Equals("LastEDS", StringComparison.OrdinalIgnoreCase);

    // The keys that are neither numbers of the device nor something it can do. XML spells them as
    // elements (vendorName) or attributes (@fileVersion).
    private static DifferenceCategory CategoryOf(string place, string item)
    {
        string name = item.TrimStart('@').Split(' ')[0];
        if (name.Length == 0)
        {
            name = place[(place.LastIndexOf('/') + 1)..];
        }

        if (place.Equals("[FileInfo]", StringComparison.OrdinalIgnoreCase)
            || place.Equals("[Comments]", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("file", StringComparison.Ordinal)
            || name is "label" or "description" or "labelRef" or "descriptionRef")
        {
            return DifferenceCategory.Description;
        }

        return name.ToUpperInvariant() switch
        {
            "VENDORNAME" or "PRODUCTNAME" or "ORDERCODE" or "ORDERNUMBER" or "VENDORTEXT" or "PRODUCTTEXT" or "PRODUCTFAMILY"
                or "NODENAME" or "NETWORKNAME" => DifferenceCategory.Description,
            "VENDORNUMBER" or "PRODUCTNUMBER" or "REVISIONNUMBER" or "VENDORID" or "PRODUCTID" or "VERSION" => DifferenceCategory.Value,
            _ when place.Equals(Commissioning, StringComparison.OrdinalIgnoreCase)
                || place.Contains("deviceCommissioning", StringComparison.OrdinalIgnoreCase) => DifferenceCategory.Value,
            _ => DifferenceCategory.Structure,
        };
    }
}

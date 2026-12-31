using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace EdsDcfStudio.Core.Documents;

/// <summary>
/// Compares two texts the library wrote in one format, section by section (INI) or element by
/// element (XML). The writer's canonical form keeps spelling and order out of the comparison.
/// </summary>
internal static partial class ConversionComparison
{
    private const string CommentIdentifier = "EdsDcfNet.Comment";

    public static IReadOnlyList<ConversionLoss> Compare(string before, string after, bool isIni)
    {
        IEnumerable<ConversionLoss> losses = isIni
            ? CompareIni(ParseIni(before), ParseIni(after))
            : CompareXml(XDocument.Parse(before).Root!, XDocument.Parse(after).Root!, new Place("", null, null));

        // Both profiles of an XDD or XDC state the file information; once is enough.
        return [.. losses.Distinct()];
    }

    /// <summary>The comments of a source file: <c>;</c> lines, or XML comments other than the device's own.</summary>
    public static int CountComments(string text, bool isIni)
        => isIni
            ? text.ReplaceLineEndings("\n").Split('\n').Count(line => line.TrimStart().StartsWith(';'))
            : XDocument.Parse(text).DescendantNodes().OfType<XComment>()
                .Count(c => !c.Value.TrimStart().StartsWith(CommentIdentifier, StringComparison.Ordinal));

    /// <summary>The sections of an INI text and their entries, both by name without its case.</summary>
    internal static Dictionary<string, Dictionary<string, string>> ParseIni(string text)
    {
        var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string>? section = null;
        foreach (string trimmed in text.ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim()))
        {
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                string name = trimmed[1..^1];
                if (!sections.TryGetValue(name, out section))
                {
                    sections[name] = section = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }
            }
            else if (section is not null && !trimmed.StartsWith(';') && trimmed.IndexOf('=', StringComparison.Ordinal) is > 0 and var equals)
            {
                section[trimmed[..equals].TrimEnd()] = trimmed[(equals + 1)..].TrimStart();
            }
        }

        return sections;
    }

    private static IEnumerable<ConversionLoss> CompareIni(
        Dictionary<string, Dictionary<string, string>> before,
        Dictionary<string, Dictionary<string, string>> after)
    {
        foreach ((string name, Dictionary<string, string> entries) in before)
        {
            (ushort? index, byte? sub) = AddressOf(name);
            string place = $"[{name}]";
            if (!after.TryGetValue(name, out Dictionary<string, string>? other))
            {
                yield return new ConversionLoss(ConversionLossKind.Dropped, place, Index: index, SubIndex: sub);
                continue;
            }

            if (IsObjectList(name))
            {
                foreach (ConversionLoss loss in CompareObjectLists(place, entries, other))
                {
                    yield return loss;
                }

                continue;
            }

            foreach ((string key, var difference) in entries.Keys.Union(other.Keys, StringComparer.OrdinalIgnoreCase)
                .Select(key => (key, Difference: Difference(entries.GetValueOrDefault(key), other.GetValueOrDefault(key))))
                .Where(pair => pair.Difference is not null))
            {
                yield return new ConversionLoss(difference!.Value.Kind, place, key, difference.Value.Before, difference.Value.After, index, sub);
            }
        }

        foreach (string name in after.Keys.Where(name => !before.ContainsKey(name)))
        {
            (ushort? index, byte? sub) = AddressOf(name);
            yield return new ConversionLoss(ConversionLossKind.Added, $"[{name}]", Index: index, SubIndex: sub);
        }
    }

    private static bool IsObjectList(string section)
        => section.Equals("MandatoryObjects", StringComparison.OrdinalIgnoreCase)
            || section.Equals("OptionalObjects", StringComparison.OrdinalIgnoreCase)
            || section.Equals("ManufacturerObjects", StringComparison.OrdinalIgnoreCase);

    // The lists say which objects there are; their numbering follows the order they were given in.
    private static IEnumerable<ConversionLoss> CompareObjectLists(string place, Dictionary<string, string> before, Dictionary<string, string> after)
    {
        static HashSet<string> Members(Dictionary<string, string> entries)
            => [.. entries.Where(e => !e.Key.Equals("SupportedObjects", StringComparison.OrdinalIgnoreCase)).Select(e => e.Value)];

        HashSet<string> first = Members(before);
        HashSet<string> second = Members(after);
        foreach (string member in first.Except(second, StringComparer.OrdinalIgnoreCase))
        {
            yield return new ConversionLoss(ConversionLossKind.Dropped, place, member, member, Index: ParseIndex(member));
        }

        foreach (string member in second.Except(first, StringComparer.OrdinalIgnoreCase))
        {
            yield return new ConversionLoss(ConversionLossKind.Added, place, member, After: member, Index: ParseIndex(member));
        }
    }

    private static ushort? ParseIndex(string value)
        => ushort.TryParse(value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? value[2..] : value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort index)
            ? index
            : null;

    // Absent and empty say the same: the writers print an empty value for some keys they have nothing for.
    private static (ConversionLossKind Kind, string Before, string After)? Difference(string? before, string? after)
    {
        string first = before ?? string.Empty;
        string second = after ?? string.Empty;
        if (string.Equals(first, second, StringComparison.Ordinal))
        {
            return null;
        }

        ConversionLossKind kind = second.Length == 0 ? ConversionLossKind.Dropped
            : first.Length == 0 ? ConversionLossKind.Added
            : ConversionLossKind.Altered;
        return (kind, first, second);
    }

    // The library writes the index without leading zeros: [40] is the DEFSTRUCT at 0x0040.
    [GeneratedRegex("^(?<index>[0-9A-F]{1,4})(sub(?<sub>[0-9A-F]+))?(Value|Name|Denotation|ObjectLinks)?$", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture)]
    private static partial Regex ObjectSection();

    private static (ushort? Index, byte? SubIndex) AddressOf(string section)
    {
        Match match = ObjectSection().Match(section);
        if (!match.Success)
        {
            return (null, null);
        }

        byte? sub = byte.TryParse(match.Groups["sub"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte parsed) ? parsed : null;
        return (ParseIndex(match.Groups["index"].Value), sub);
    }

    // Where an element is: the path below the profile body, and the object it belongs to.
    private sealed record Place(string Path, ushort? Index, byte? SubIndex)
    {
        public Place Enter(XElement element)
        {
            string name = element.Name.LocalName;
            return name switch
            {
                "ISO15745ProfileContainer" or "ISO15745Profile" => this,
                "ProfileBody" => this with { Path = "" },
                "CANopenObject" => new Place(name, ParseIndex(element.Attribute("index")?.Value ?? ""), null),
                "CANopenSubObject" => this with
                {
                    Path = name,
                    SubIndex = byte.TryParse(element.Attribute("subIndex")?.Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte sub) ? sub : null,
                },
                _ => this with { Path = Path.Length == 0 ? name : Path + "/" + name },
            };
        }

        public ConversionLoss Loss(ConversionLossKind kind, string item = "", string before = "", string after = "")
            => new(kind, Path.Length == 0 ? "ProfileBody" : Path, item, before, after, Index, SubIndex);
    }

    private static IEnumerable<ConversionLoss> CompareXml(XElement before, XElement after, Place place)
    {
        foreach (XName name in before.Attributes().Concat(after.Attributes())
            .Where(a => !a.IsNamespaceDeclaration && a.Name.NamespaceName.Length == 0)
            .Select(a => a.Name)
            .Distinct())
        {
            // An attribute both sides spell alike is no difference.
            (ConversionLossKind Kind, string Before, string After)? difference = Difference(before.Attribute(name)?.Value, after.Attribute(name)?.Value);
            if (difference is null)
            {
                continue;
            }

            yield return place.Loss(difference.Value.Kind, "@" + name.LocalName, difference.Value.Before, difference.Value.After);
        }

        if (!before.HasElements && !after.HasElements)
        {
            if (Difference(before.Value.Trim(), after.Value.Trim()) is { } text)
            {
                yield return place.Loss(text.Kind, before: text.Before, after: text.After);
            }

            yield break;
        }

        // Children are paired by what identifies them, and in their order where nothing does.
        var others = after.Elements().GroupBy(Identity).ToDictionary(g => g.Key, g => new Queue<XElement>(g));
        foreach (XElement child in before.Elements())
        {
            if (others.TryGetValue(Identity(child), out Queue<XElement>? candidates) && candidates.TryDequeue(out XElement? match))
            {
                foreach (ConversionLoss loss in CompareXml(child, match, place.Enter(child)))
                {
                    yield return loss;
                }
            }
            else
            {
                yield return Whole(ConversionLossKind.Dropped, child, place);
            }
        }

        foreach (XElement child in others.Values.SelectMany(queue => queue))
        {
            yield return Whole(ConversionLossKind.Added, child, place);
        }
    }

    // A child that is on one side only. An object is named by its own address, anything else by
    // its name below the element it is missing from.
    private static ConversionLoss Whole(ConversionLossKind kind, XElement child, Place parent)
    {
        string value = child.HasElements ? "" : child.Value.Trim() is { Length: > 0 } text ? text : child.Attribute("value")?.Value ?? "";
        string before = kind == ConversionLossKind.Added ? "" : value;
        string after = kind == ConversionLossKind.Added ? value : "";
        if (child.Name.LocalName is "CANopenObject" or "CANopenSubObject")
        {
            return parent.Enter(child).Loss(kind, before: before, after: after);
        }

        string key = child.Attribute("lang")?.Value ?? child.Attribute("versionType")?.Value ?? child.Attribute("uniqueID")?.Value ?? "";
        string item = key.Length == 0 ? child.Name.LocalName : $"{child.Name.LocalName} {key}";
        return parent.Loss(kind, item, before, after);
    }

    private static string Identity(XElement element)
    {
        string name = element.Name.LocalName;
        string? key = name switch
        {
            "ISO15745Profile" => element.Descendants().FirstOrDefault(e => e.Name.LocalName == "ProfileClassID")?.Value,
            "CANopenObject" => element.Attribute("index")?.Value,
            "CANopenSubObject" => element.Attribute("subIndex")?.Value,
            "dummy" => element.Attribute("entry")?.Value.Split('=')[0],
            "supportedBaudRate" => element.Attribute("value")?.Value,
            "version" => element.Attribute("versionType")?.Value,
            "dynamicChannel" => element.Attribute("startIndex")?.Value,
            _ => element.Attribute("uniqueID")?.Value ?? element.Attribute("lang")?.Value,
        };

        return name + "|" + key;
    }
}

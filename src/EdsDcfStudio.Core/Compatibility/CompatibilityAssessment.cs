using System.Text.RegularExpressions;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Compatibility;

/// <summary>
/// What the differences between two documents mean for those who use the device
/// (docs/decisions/0038-compatibility-rates-the-comparison.md): the left document is the one in
/// use, the right one is to replace it. Every difference the comparison finds has a rating.
/// </summary>
public sealed partial class CompatibilityAssessment
{
    // XML spells the entries of [DeviceInfo] its own way.
    private static readonly Dictionary<string, string> XmlNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["vendorID"] = "VendorNumber",
        ["productID"] = "ProductNumber",
        ["bootUpMaster"] = "SimpleBootUpMaster",
        ["bootUpSlave"] = "SimpleBootUpSlave",
        ["layerSettingServiceSlave"] = "LSS_Supported",
        ["dynamicChannels"] = "DynamicChannelsSupported",
        ["version"] = "RevisionNumber",
        ["auto-baudRate"] = "AutoBaudRate",
    };

    // What an object with sub-objects says about them as a whole; the sub-objects are rated themselves.
    private static readonly HashSet<string> SaidBySubObjects = new(StringComparer.Ordinal)
    {
        "DataType", "AccessType", "DefaultValue", "LowLimit", "HighLimit", "PDOMapping", "uniqueIDRef",
    };

    private const string LostDummy = "-dummy";
    private const string NewDummy = "+dummy";

    private readonly ILookup<(ushort? Index, byte? SubIndex, string? Attribute), CompatibilityRule> _rules;

    private CompatibilityAssessment(IEnumerable<CompatibilityFinding> findings)
        => _rules = findings.ToLookup(f => (f.Index, f.SubIndex, f.Attribute?.ToUpperInvariant()), f => f.Rule);

    /// <summary>Rates the changes from <paramref name="left"/> to <paramref name="right"/>.</summary>
    /// <param name="left">The document that is in use.</param>
    /// <param name="right">The document that is to replace it.</param>
    /// <exception cref="DeviceDocumentException">A model cannot be brought into the form it is compared in.</exception>
    public static CompatibilityAssessment Create(DeviceDocument left, DeviceDocument right)
    {
        (byte, byte)? nodeIds = NodeIdOf(left) is { } first && NodeIdOf(right) is { } second ? (first, second) : null;
        (left, right) = DocumentComparison.InOneSyntax(left, right);

        // Between a device type and a configuration, the question is what the device can do.
        bool configured = left.Configuration is not null && right.Configuration is not null;
        List<CompatibilityFinding> findings = [];
        DeviceInfoCompatibility.Compare(InfoOf(left), InfoOf(right), findings);
        new ObjectCompatibility(left.ObjectDictionary, right.ObjectDictionary, configured, nodeIds, findings).Compare(CancellationToken.None);

        // Of a <dummy> element that came or went, the comparison does not say which data type it was.
        findings.AddRange([.. findings.Where(f => f.Name == "DummyUsage").Select(f => f with { Attribute = f.Baseline == "1" ? LostDummy : NewDummy })]);
        return new CompatibilityAssessment(findings);

        static DeviceInfo InfoOf(DeviceDocument document) => document.Configuration?.DeviceInfo ?? document.DataSheet!.DeviceInfo;
    }

    /// <summary>The rules that rate an entry as a whole or one of its attributes; at least one, the most severe first.</summary>
    /// <param name="entry">A difference between the two documents.</param>
    /// <param name="attribute">One of its attributes; <see langword="null"/> for an entry that is on one side only.</param>
    public IReadOnlyList<CompatibilityRule> RulesFor(ComparisonEntry entry, AttributeDifference? attribute)
    {
        ArgumentNullException.ThrowIfNull(entry);

        CompatibilityRule[] rules =
        [
            .. NamesOf(entry, attribute)
                .SelectMany(name => _rules[(entry.Index, entry.SubIndex, name?.ToUpperInvariant())])
                .Distinct()
                .OrderByDescending(r => r.Impact),
        ];
        return rules.Length > 0 ? rules : [Fallback(entry, attribute)];
    }

    /// <summary>What an entry means: the most severe of its attributes.</summary>
    /// <param name="entry">A difference between the two documents, with the attributes that count.</param>
    public CompatibilityImpact ImpactOf(ComparisonEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Attributes.Count == 0
            ? RulesFor(entry, null)[0].Impact
            : entry.Attributes.Max(a => RulesFor(entry, a)[0].Impact);
    }

    /// <summary>The entries with the most severe first; those of the same impact keep their order.</summary>
    public IReadOnlyList<ComparisonEntry> Sort(IEnumerable<ComparisonEntry> entries) => [.. entries.OrderByDescending(ImpactOf)];

    /// <summary>
    /// Whether two assessments say the same about the entries. A rating also depends on what does
    /// not differ, such as the number of entries of a PDO that are in use.
    /// </summary>
    /// <param name="first">An assessment, if there is one.</param>
    /// <param name="second">Another one, if there is one.</param>
    /// <param name="entries">The differences both are asked about.</param>
    public static bool SayTheSame(CompatibilityAssessment? first, CompatibilityAssessment? second, IEnumerable<ComparisonEntry> entries)
        => first is null || second is null
            ? first == second
            : entries.All(e => e.Attributes.Count == 0
                ? first.RulesFor(e, null).SequenceEqual(second.RulesFor(e, null))
                : e.Attributes.All(a => first.RulesFor(e, a).SequenceEqual(second.RulesFor(e, a))));

    private static CompatibilityRule Fallback(ComparisonEntry entry, AttributeDifference? attribute)
        => (attribute?.Category ?? entry.Category) == DifferenceCategory.Description ? CompatibilityRules.TextChanged
            : attribute is null || entry.Index is null ? CompatibilityRules.NotRated
            : attribute.Name == "ParameterValue" ? CompatibilityRules.ConfiguredValueChanged
            : SaidBySubObjects.Contains(attribute.Name) ? CompatibilityRules.NoEffect
            : CompatibilityRules.NotRated;

    // The names the rules use for an attribute; one line of XML can stand for two of them.
    private static IEnumerable<string?> NamesOf(ComparisonEntry entry, AttributeDifference? attribute)
    {
        if (attribute is null)
        {
            return [null];
        }

        if (entry.Index is not null)
        {
            return [attribute.Name == AttributeDifference.ObjectList ? "ObjectList" : attribute.Name];
        }

        if (attribute.Name == "dummy")
        {
            return [attribute.Left.Length > 0 ? LostDummy : NewDummy];
        }

        // <supportedBaudRate value="250 Kbps"/>, entry="Dummy0005;1": which one it is, is the value.
        string[] values = [.. EntryInValue().Matches($"{attribute.Left} {attribute.Right}")
            .Select(m => m.Groups["rate"].Success ? $"BaudRate_{m.Groups["rate"].Value}" : m.Value)];
        string name = attribute.Name.TrimStart('@');
        return values.Length > 0 ? values : [XmlNames.GetValueOrDefault(name, name)];
    }

    // The node a configuration is for. The reader takes 1 where a DCF does not say it; any other number was read or entered.
    private static byte? NodeIdOf(DeviceDocument document)
        => document.Commissioning is not { NodeId: > 0 and var nodeId } ? null
            : nodeId == 1 && document.Format.IsIni() && document.SourceText is { } text && !StatedNodeId().IsMatch(text) ? null
            : nodeId;

    [GeneratedRegex(@"^[ \t]*NodeID[ \t]*=[ \t]*[0-9]", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StatedNodeId();

    [GeneratedRegex("(?<rate>[0-9]+) Kbps|Dummy[0-9A-Fa-f]{4}", RegexOptions.CultureInvariant)]
    private static partial Regex EntryInValue();
}

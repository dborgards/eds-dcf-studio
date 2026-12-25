using EdsDcfNet.Models;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Tests.Compatibility;

/// <summary>What the library offers around the copied rules and the studio does not need.</summary>
internal static class CanOpenCompatibility
{
    public static IReadOnlyList<CompatibilityFinding> Compare(ElectronicDataSheet baseline, ElectronicDataSheet candidate)
        => Compare((baseline.DeviceInfo, baseline.ObjectDictionary), (candidate.DeviceInfo, candidate.ObjectDictionary), false, null);

    public static IReadOnlyList<CompatibilityFinding> Compare(DeviceConfigurationFile baseline, DeviceConfigurationFile candidate)
        => Compare(
            (baseline.DeviceInfo, baseline.ObjectDictionary),
            (candidate.DeviceInfo, candidate.ObjectDictionary),
            true,
            baseline.DeviceCommissioning.NodeId > 0 && candidate.DeviceCommissioning.NodeId > 0
                ? (baseline.DeviceCommissioning.NodeId, candidate.DeviceCommissioning.NodeId)
                : null);

    private static List<CompatibilityFinding> Compare(
        (DeviceInfo Info, ObjectDictionary Objects) baseline,
        (DeviceInfo Info, ObjectDictionary Objects) candidate,
        bool configured,
        (byte, byte)? nodeIds)
    {
        List<CompatibilityFinding> findings = [];
        DeviceInfoCompatibility.Compare(baseline.Info, candidate.Info, findings);
        new ObjectCompatibility(baseline.Objects, candidate.Objects, configured, nodeIds, findings).Compare(CancellationToken.None);
        return findings;
    }

    private static string Shown(string value) => value.Length > 0 ? value : "(none)";

    extension(CompatibilityFinding finding)
    {
        public CompatibilityImpact Impact => finding.Rule.Impact;

        public string Address => finding.Index is not { } index ? string.Empty
            : ObjectDescriptions.Index(index) + (finding.SubIndex is { } sub ? $":{sub:X2}" : string.Empty);

        public string Change => finding.Attribute is null
            ? finding.Rule.Title
            : $"{finding.Attribute} {Shown(finding.Baseline)} -> {Shown(finding.Candidate)}";

        public string ToDisplayString()
            => $"{finding.Impact.ToString().ToLowerInvariant()} {finding.Rule.Id} "
                + (finding.Index is null ? $"[{finding.Name}]" : $"{finding.Address} {finding.Name}")
                + $": {finding.Change}. {finding.Rule.Reason}";
    }
}

using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>
/// The safety-relevant objects of a device description: the parameters of its SRDOs, the global fail-safe
/// command and the safety configuration (EN 50325-5), and every object that is mapped into an SRDO or
/// that the file marks for it.
/// </summary>
public static class SafetyObjects
{
    private const ushort GlobalFailSafeCommand = 0x1300;
    private const ushort LastParameter = 0x13FF;

    /// <summary>The indices of the safety-relevant objects of <paramref name="document"/>; empty for a device without any.</summary>
    /// <param name="document">The document.</param>
    public static IReadOnlySet<ushort> Of(DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        HashSet<ushort> found = [.. document.ObjectDictionary.Objects.Values.Where(IsSafetyRelevant).Select(o => o.Index)];
        found.UnionWith(SrdoReader.Read(document).SelectMany(s => s.Entries)
            .Where(e => e.IsActive)
            .Select(e => e.Target)
            .OfType<PdoMappingEntry>()
            .Where(t => !t.IsDummy)
            .Select(t => t.Index));
        return found;
    }

    private static bool IsSafetyRelevant(CanOpenObject o)
        => o.Index is >= GlobalFailSafeCommand and <= LastParameter || o.SrdoMapping || o.SubObjects.Values.Any(s => s.SrdoMapping);
}

using System.Globalization;
using System.Text;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;

namespace EdsDcfStudio.Core.Compatibility;

/// <summary>What supports the finding. Only a structural inconsistency is established by the model alone.</summary>
public enum ImportFindingKind
{
    /// <summary>An inconsistency in the open dictionary.</summary>
    Structure,
    /// <summary>A related parser fixture failed or lost information.</summary>
    Risk,
    /// <summary>A check suggested by a vendor rule or a gap in its evidence.</summary>
    Review,
}

/// <summary>Index and sub-index always refer to the open document. Null denotes a file-level check.</summary>
public sealed record ImportFinding(string Code, ImportFindingKind Kind, string Evidence, ushort? Index = null,
    byte? SubIndex = null, string? Detail = null);

/// <summary>Conditions reviewed against the observations pinned in ADR 0046. Never runs an importer.</summary>
internal static class TargetDiagnostics
{
    internal static IReadOnlyList<ImportFinding> Check(DeviceDocument document, ImportTarget target,
        IReadOnlyList<ImportEvidence> evidence)
    {
        List<ImportFinding> findings = [];
        var objects = document.ObjectDictionary.Objects;
        bool dcf = document.Format == DeviceDescriptionFormat.Dcf;
        var statuses = evidence.ToDictionary(e => e.Id, e => e.Status, StringComparer.Ordinal);
        bool Has(string id, string status) => statuses.GetValueOrDefault(id) == status;

        // These checks use the configured count and slots for DCF, including an explicit zero.
        foreach (var srdo in SrdoReader.Read(document))
        {
            foreach (var pair in srdo.Pairs)
            {
                if (pair.Plain is null || pair.Inverted is null)
                {
                    findings.Add(new("TC001", ImportFindingKind.Structure, "SRDO", srdo.MappingIndex,
                        (pair.Plain ?? pair.Inverted)!.SubIndex));
                }
                else if (pair.Plain.Target is { } plain && pair.Inverted.Target is { } inverse && !pair.HasSameLength)
                {
                    findings.Add(new("TC002", ImportFindingKind.Structure, "SRDO", srdo.MappingIndex,
                        pair.Inverted.SubIndex, FormattableString.Invariant($"{plain.BitLength} / {inverse.BitLength} bit")));
                }
            }
        }

        foreach (var pdo in PdoReader.Read(document))
        {
            if (Has("BCK-002", "documented") && pdo.CobId?.Raw.Contains("$NODEID", StringComparison.OrdinalIgnoreCase) == true)
            {
                findings.Add(new("TC202", ImportFindingKind.Review, "BCK-002", pdo.CommunicationIndex, 1));
            }

            foreach (var slot in pdo.Entries)
            {
                if (!slot.IsActive || slot.Target is not { IsDummy: false } mapped)
                {
                    continue;
                }

                string address = FormattableString.Invariant($"0x{mapped.Index:X4}:{mapped.SubIndex:X2}");
                if (!objects.TryGetValue(mapped.Index, out var item))
                {
                    // A module may supply the object when the device is assembled.
                    if (document.SupportedModules.Count == 0 && document.DynamicChannels is null)
                    {
                        findings.Add(new("TC003", ImportFindingKind.Structure, "PDO", pdo.MappingIndex, slot.SubIndex, address));
                    }
                }
                else if (Has("EPEC-002", "documented") && item.ObjectType == CanOpenObjectType.Array)
                {
                    findings.Add(new("TC201", ImportFindingKind.Review, "EPEC-002", pdo.MappingIndex, slot.SubIndex, address));
                }
            }
        }

        if (target.IsVendor)
        {
            foreach (var rule in evidence.Where(r => r.Status == "unknown"))
            {
                findings.Add(new("TC203", ImportFindingKind.Review, rule.Id));
            }

            return findings;
        }

        if (dcf)
        {
            // The objdictgen EDS reader rejected this section in each DCF fixture.
            if (target.Key == "objdictgen" && (document.IsNew || HasCommissioning(document.SourceText))
                && evidence.FirstOrDefault(e => e.Status == "import-error") is { } rejected)
            {
                findings.Add(new("TC108", ImportFindingKind.Risk, rejected.Id));
            }

            return findings;
        }

        if (Has("bom.eds", "import-error") && document.SourceEncoding is { Encoding.CodePage: 65001, HasByteOrderMark: true })
        {
            findings.Add(new("TC101", ImportFindingKind.Risk, "bom.eds"));
        }

        if ((Has("latin1.eds", "import-error") || Has("latin1.eds", "different")) && InvalidUtf8(document))
        {
            findings.Add(new("TC102", ImportFindingKind.Risk, "latin1.eds"));
        }

        if (Has("module.eds", "import-error") && document.SupportedModules.Count > 0)
        {
            findings.Add(new("TC103", ImportFindingKind.Risk, "module.eds"));
        }

        bool compact = Has("compact.eds", "different") || Has("compact.eds", "import-error");
        bool safety = Has("srdo.eds", "import-error");
        bool real = Has("real32.eds", "import-error");
        bool visible = Has("visible.eds", "import-error");
        foreach (CanOpenObject item in objects.Values.OrderBy(o => o.Index))
        {
            if (compact && item.CompactSubObj is > 0)
            {
                findings.Add(new("TC104", ImportFindingKind.Risk, "compact.eds", item.Index));
            }

            CheckEntry(item.Index, null, item.DataType, item.DefaultValue, item.SrdoMappingSpecified, item.InvertedSrad);
            foreach (var sub in item.SubObjects.Values.OrderBy(s => s.SubIndex))
            {
                CheckEntry(item.Index, sub.SubIndex, sub.DataType, sub.DefaultValue, sub.SrdoMappingSpecified, sub.InvertedSrad);
            }
        }

        return findings;

        void CheckEntry(ushort index, byte? sub, ushort? type, string? initial, bool declared, string? inverse)
        {
            if (safety && (declared || (target.Key == "lely" && !string.IsNullOrWhiteSpace(inverse))))
            {
                findings.Add(new("TC105", ImportFindingKind.Risk, "srdo.eds", index, sub,
                    declared ? "SRDOMapping" : "InvertedSRAD"));
            }

            if (string.IsNullOrWhiteSpace(initial))
            {
                return;
            }

            string value = initial.Trim();
            if (real && type == CanOpenDataType.Real32 && value.Contains('.')
                && float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            {
                findings.Add(new("TC106", ImportFindingKind.Risk, "real32.eds", index, sub));
            }

            if (visible && type == CanOpenDataType.VisibleString && value.Contains(' ') && value[0] is not ('"' or '\''))
            {
                findings.Add(new("TC107", ImportFindingKind.Risk, "visible.eds", index, sub));
            }
        }
    }

    internal static bool HasCommissioning(string? text)
    {
        foreach (var line in text.AsSpan().EnumerateLines())
        {
            if (line.Trim().Equals("[DeviceComissioning]", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // Only the saved encoding is known. A Windows-1252 fallback alone does not establish a problem.
    private static bool InvalidUtf8(DeviceDocument document)
    {
        if (document.SourceEncoding is not { Encoding.CodePage: 28591 or 1252 } encoding || document.SourceText is not { } text)
        {
            return false;
        }

        try
        {
            return !System.Text.Unicode.Utf8.IsValid(encoding.GetBytes(text));
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }
}

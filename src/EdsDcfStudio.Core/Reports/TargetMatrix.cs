using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Reports;

/// <summary>One rule with the English recommendation frozen at inspection time.</summary>
public sealed record TargetIssue(ImportFinding Finding, string Recommendation)
{
    /// <summary>Address in the open dictionary, never in the sample.</summary>
    public string? Address => Finding.Index is not { } index ? null
        : Finding.SubIndex is { } sub ? $"0x{index:X4}:{sub:X2}" : $"0x{index:X4}";
}

/// <summary>Result for one target and one feature. References retain their original evidence grade.</summary>
public sealed record TargetCell(string Feature, string Status, IReadOnlyList<TargetIssue> Issues,
    IReadOnlyList<ImportEvidence> References);

/// <summary>Evidence scope applies only to the references. Issues always concern the open model.</summary>
public sealed record TargetRow(ImportTarget Target, string Scope, IReadOnlyList<TargetCell> Cells);

/// <summary>Snapshot shared by the matrix dialog and its three report writers.</summary>
public sealed record TargetMatrix(string FileName, string Format, bool Unsaved, string? Sha256,
    string StudioVersion, DateTimeOffset GeneratedAt, IReadOnlyList<TargetRow> Rows)
{
    /// <summary>Version of the exported JSON contract.</summary>
    public int SchemaVersion => 1;

    /// <summary>Identifier for the diagnostic conditions and their aggregation.</summary>
    public string RuleSet => "TC-1";

    /// <summary>Pinned catalog containing parser observations and vendor rules.</summary>
    public string Source => TargetCompatibility.Source;

    /// <summary>Stable feature order across all formats.</summary>
    public static IReadOnlyList<string> Features { get; } =
        ["Import", "PDO", "SRDO", "Compact", "Modules", "Encoding", "REAL32", "Types", "DCF"];

    /// <summary>Inspect all profiles once on demand. No model or path survives in the snapshot.</summary>
    public static TargetMatrix Create(DeviceDocument document, bool modified, string version, DateTimeOffset when,
        Func<ImportFinding, string> explain)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(explain);
        if (document.Format is not (DeviceDescriptionFormat.Eds or DeviceDescriptionFormat.Dcf))
        {
            throw new ArgumentException("Only EDS and DCF have importer profiles.", nameof(document));
        }

        bool unsaved = modified || document.IsNew;
        List<TargetRow> rows = [];
        foreach (var target in TargetCompatibility.Targets)
        {
            var report = TargetCompatibility.Inspect(document, target, unsaved);
            var findings = report.Findings.ToLookup(f => Feature(f.Evidence));
            var evidence = report.Evidence.ToLookup(e => Feature(e.Id));
            List<TargetCell> cells = [];
            foreach (var feature in Features)
            {
                TargetIssue[] issues = [.. findings[feature].Select(f => new TargetIssue(f, explain(f)))];
                ImportEvidence[] references = [.. evidence[feature]];
                cells.Add(new(feature, Classify(report.Exact, issues, references), issues, references));
            }

            rows.Add(new(target, target.IsVendor ? "vendor" : report.Exact ? "exact" : "examples", cells));
        }

        return new(Path.GetFileName(document.FileName), document.Format.ToString().ToUpperInvariant(), unsaved,
            unsaved ? null : TargetCompatibility.SourceHash(document), version, when.ToUniversalTime(), rows);
    }

    private static string Classify(bool exact, TargetIssue[] issues, ImportEvidence[] references)
    {
        if (issues.Any(i => i.Finding.Kind == ImportFindingKind.Structure)
            || (exact && references.Any(r => r.Status is "different" or "import-error")))
        {
            return "problem";
        }

        if (issues.Any(i => i.Finding.Code != "TC203") || (exact && references.Any(r => r.Status == "partial")))
        {
            return "risk";
        }

        return exact && references is [{ Status: "match" }] ? "match" : "unknown";
    }

    private static string Feature(string id) => id.Split(' ')[0] switch
    {
        "PDO" or "pdo.eds" or "rpdo.eds" or "tpdo.eds" or "full-pdo.eds" or "extended.eds" or "disabled.eds"
            or "EPEC-002" or "BCK-002" => "PDO",
        "SRDO" or "srdo.eds" => "SRDO",
        "compact.eds" => "Compact",
        "module.eds" => "Modules",
        "bom.eds" or "latin1.eds" or "utf8.eds" => "Encoding",
        "real32.eds" => "REAL32",
        "signed.eds" or "u24.eds" or "u64.eds" or "domain.eds" or "octets.eds" or "visible.eds"
            or "array.eds" or "record.eds" or "hex.eds" => "Types",
        "zero.dcf" or "override.dcf" or "remap.dcf" or "SIE-003" or "BCK-003" or "SCH-003" or "BR-004" or "CDS-003" => "DCF",
        _ => "Import",
    };
}

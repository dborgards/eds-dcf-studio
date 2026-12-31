using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;

namespace EdsDcfStudio.Core.Compatibility;

/// <summary>A versioned parser or a specific IDE import path from the research catalog.</summary>
public sealed record ImportTarget(string Key, string Name, bool IsVendor)
{
    /// <summary>Full parser revision. Vendor constraints are attached to individual rules.</summary>
    public string? Version { get; init; }

    /// <inheritdoc/>
    public override string ToString() => Name;
}

/// <summary>One fixture observation or a rule with the original catalog text and source URLs.</summary>
public sealed record ImportEvidence(string Id, string Status, string Details, string Sources);

/// <summary>Exact only for a saved snapshot with identical bytes and format.</summary>
public sealed record TargetReport(bool Exact, IReadOnlyList<ImportEvidence> Evidence)
{
    /// <summary>Checks of the current document, independent of the reference addresses in Evidence.</summary>
    public IReadOnlyList<ImportFinding> Findings { get; init; } = [];
}

/// <summary>Offline, read-only advice from the reviewed canopen-interop snapshot.</summary>
public static class TargetCompatibility
{
    /// <summary>Source of both embedded catalogs.</summary>
    public const string Source = "https://github.com/busandtrace/canopen-interop/tree/105d5063ecc08c7776272ca83fe766eb80a2aed1";

    private static readonly JsonElement Profiles = Load("profiles.json");
    private static readonly JsonElement Vendors = Load("vendor-profiles.json");

    /// <summary>The parser and IDE selectors share a list, with distinct identities for STW and B&amp;R.</summary>
    public static IReadOnlyList<ImportTarget> Targets { get; } = LoadTargets();

    private static JsonElement Load(string file)
    {
        using Stream stream = typeof(TargetCompatibility).Assembly.GetManifestResourceStream("EdsDcfStudio.Core." + file)
            ?? throw new InvalidDataException(file);
        using var json = JsonDocument.Parse(stream);
        if (json.RootElement.GetProperty("schema").GetInt32() != 1)
        {
            throw new InvalidDataException(file);
        }

        return json.RootElement.Clone();
    }

    private static ImportTarget[] LoadTargets()
    {
        Dictionary<string, string> parsers = new()
        {
            ["python"] = "python-canopen",
            ["lely"] = "Lely dcf-tools",
            ["cankit"] = "CanKit.Pro",
            ["editor"] = "CANopenEditor / libEDSsharp",
            ["opensyde"] = "STW openSYDE Core",
            ["objdictgen"] = "objdictgen",
        };
        List<ImportTarget> targets = [];
        foreach (var parser in Profiles.GetProperty("targets").EnumerateObject())
        {
            string version = parser.Value.GetProperty("version").GetString()!;
            targets.Add(new(parser.Name, parsers[parser.Name] + " " + (version.Length == 40 ? version[..8] : version), false) { Version = version });
        }

        foreach (var vendor in Vendors.GetProperty("targets").EnumerateObject())
        {
            string name = vendor.Value.GetProperty("vendor") + " " + vendor.Value.GetProperty("tool");
            targets.Add(new(vendor.Name, name + (vendor.Name switch
            {
                "br-netx" => " / NetX",
                "br-software" => " / Automation Runtime",
                _ => string.Empty,
            }), true));
        }

        return [.. targets];
    }

    /// <summary>Finds applicable evidence without invoking an importer or re-opening the file.</summary>
    public static TargetReport Inspect(DeviceDocument document, ImportTarget target, bool modified)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(target);
        if (document.Format is not (DeviceDescriptionFormat.Eds or DeviceDescriptionFormat.Dcf))
        {
            return new(false, []);
        }

        TargetReport Report(bool exactMatch, IReadOnlyList<ImportEvidence> references)
            => new(exactMatch, references) { Findings = TargetDiagnostics.Check(document, target, references) };

        bool dcf = document.Format == DeviceDescriptionFormat.Dcf;
        string format = dcf ? "dcf" : "eds";
        if (target.IsVendor)
        {
            return Report(false, Rules(document, target.Key, format));
        }

        string? exact = modified ? null : ExactFixture(document, format);
        IEnumerable<string> names = exact is null ? Examples(document, dcf) : [exact];
        var observations = Profiles.GetProperty("targets").GetProperty(target.Key).GetProperty("observations");
        List<ImportEvidence> rows = [];
        foreach (string name in names.Distinct(StringComparer.Ordinal))
        {
            var observation = observations.GetProperty(name);
            string details = string.Join(", ", observation.GetProperty("differences").EnumerateArray());
            if (observation.TryGetProperty("unobserved", out var gaps))
            {
                details += (details.Length > 0 ? "\n" : "") + "? " + string.Join(", ", gaps.EnumerateArray());
            }

            rows.Add(new(name, observation.GetProperty("status").GetString()!, details, string.Empty));
        }

        return Report(exact is not null, rows);
    }

    private static string? ExactFixture(DeviceDocument document, string format)
    {
        // All pinned fixtures are below 4 KiB. Bound the allocation for large dictionaries.
        if (document.SourceText is { Length: <= 8192 } && SourceHash(document) is { } hash)
        {
            foreach (var f in Profiles.GetProperty("fixtures").EnumerateObject())
            {
                if (f.Name.EndsWith("." + format, StringComparison.Ordinal) && f.Value.ValueEquals(hash))
                {
                    return f.Name;
                }
            }
        }

        return null;
    }

    internal static string? SourceHash(DeviceDocument document)
    {
        if (document.IsNew || document.SourceText is not { } text || document.SourceEncoding is not { } encoding)
        {
            return null;
        }

        // Encoding the text again can give other bytes than the file has.
        if (document.FileHash is { } hash)
        {
            return Convert.ToHexStringLower(hash);
        }

        try
        {
            return Convert.ToHexStringLower(SHA256.HashData(encoding.GetBytes(text)));
        }
        catch (EncoderFallbackException)
        {
            return null;
        }
    }

    private static List<ImportEvidence> Rules(DeviceDocument document, string key, string format)
    {
        var target = Vendors.GetProperty("targets").GetProperty(key);
        var sources = Vendors.GetProperty("sources");
        List<ImportEvidence> rows = [];
        foreach (var rule in target.GetProperty("rules").EnumerateArray())
        {
            if (!rule.GetProperty("formats").EnumerateArray().Any(f => f.ValueEquals(format))
                || (rule.GetProperty("when").ValueEquals("mapped-array") && !MapsArray(document)))
            {
                continue;
            }

            var links = rule.GetProperty("sources").EnumerateArray()
                .Select(s => sources.GetProperty(s.GetString()!).GetProperty("url").GetString());
            string id = rule.GetProperty("id").GetString()!;
            string details = rule.GetProperty("note").GetString()!;
            if (rule.TryGetProperty("version", out var version))
            {
                id += " · " + version;
            }

            if (rule.TryGetProperty("setting", out var setting))
            {
                details += "\n" + setting + "\n" + rule.GetProperty("marker");
            }

            rows.Add(new(id, rule.GetProperty("status").GetString()!, details, string.Join("\n", links)));
        }

        return rows;
    }

    private static bool MapsArray(DeviceDocument document)
        => PdoReader.Read(document).SelectMany(p => p.Entries).Any(e => e.IsActive && e.Target is { IsDummy: false } target
            && document.ObjectDictionary.Objects.GetValueOrDefault(target.Index)?.ObjectType == CanOpenObjectType.Array);

    private static IEnumerable<string> Examples(DeviceDocument document, bool dcf)
    {
        var objects = document.ObjectDictionary.Objects.Values;
        if (!dcf)
        {
            yield return "base.eds";
            if (document.SupportedModules.Count > 0)
            {
                yield return "module.eds";
            }

            if (document.SourceEncoding is { Encoding.CodePage: 65001, HasByteOrderMark: true })
            {
                yield return "bom.eds";
            }
            else if (document.SourceEncoding?.Encoding.CodePage is 28591 or 1252)
            {
                yield return "latin1.eds";
            }
            else if (document.SourceEncoding?.Encoding.CodePage == 65001 && document.SourceText?.Any(c => c > 127) == true)
            {
                yield return "utf8.eds";
            }
        }

        HashSet<string> cases = new(StringComparer.Ordinal);
        void InspectValue(ushort? type, string? initial, string? parameter)
        {
            if (dcf)
            {
                if (!string.IsNullOrWhiteSpace(parameter))
                {
                    cases.Add(ParameterValues.Resolve(parameter.Trim(), null) == 0 ? "zero.dcf" : "override.dcf");
                }

                return;
            }

            string? fixture = type switch
            {
                CanOpenDataType.Domain => "domain.eds",
                CanOpenDataType.OctetString => "octets.eds",
                CanOpenDataType.VisibleString => "visible.eds",
                CanOpenDataType.Real32 => "real32.eds",
                CanOpenDataType.Unsigned64 => "u64.eds",
                CanOpenDataType.Unsigned24 => "u24.eds",
                CanOpenDataType.Integer16 => "signed.eds",
                _ => null,
            };
            if (fixture is not null)
            {
                cases.Add(fixture);
            }

            if (initial?.StartsWith("0x", StringComparison.OrdinalIgnoreCase) == true && type == CanOpenDataType.Unsigned16)
            {
                cases.Add("hex.eds");
            }

            if (initial?.Contains("$NODEID", StringComparison.OrdinalIgnoreCase) == true)
            {
                cases.Add("node.eds");
            }
        }

        foreach (CanOpenObject item in objects)
        {
            if (!dcf)
            {
                if (item.PdoMapping || item.SubObjects.Values.Any(s => s.PdoMapping))
                {
                    cases.Add("pdo.eds");
                }

                if (item.CompactSubObj is > 0)
                {
                    cases.Add("compact.eds");
                }
                else if (item.ObjectType == CanOpenObjectType.Array)
                {
                    cases.Add("array.eds");
                }
                else if (item.ObjectType == CanOpenObjectType.Record)
                {
                    cases.Add("record.eds");
                }

                if (item.Index is >= 0x1301 and <= 0x1340 or >= 0x1381 and <= 0x13C0 || item.SrdoMappingSpecified
                    || !string.IsNullOrWhiteSpace(item.InvertedSrad)
                    || item.SubObjects.Values.Any(s => s.SrdoMappingSpecified || !string.IsNullOrWhiteSpace(s.InvertedSrad)))
                {
                    cases.Add("srdo.eds");
                }
            }

            InspectValue(item.DataType, item.DefaultValue, item.ParameterValue);
            foreach (var sub in item.SubObjects.Values)
            {
                InspectValue(sub.DataType, sub.DefaultValue, sub.ParameterValue);
            }
        }

        foreach (Pdo pdo in PdoReader.Read(document))
        {
            if (dcf)
            {
                if (document.ObjectDictionary.Objects.GetValueOrDefault(pdo.MappingIndex)?.SubObjects.Values
                    .Any(s => !string.IsNullOrWhiteSpace(s.ParameterValue)) == true)
                {
                    cases.Add("remap.dcf");
                }

                continue;
            }

            cases.Add(pdo.Direction == PdoDirection.Transmit ? "tpdo.eds" : "rpdo.eds");
            if (pdo.CobId?.IsSwitchedOff == true)
            {
                cases.Add("disabled.eds");
            }

            if (pdo.CobId?.IsExtended == true)
            {
                cases.Add("extended.eds");
            }

            if (pdo.UsedBits == Pdo.FrameBits)
            {
                cases.Add("full-pdo.eds");
            }
        }

        // The section alone is enough to compare the DCF reader path even without a ParameterValue.
        if (dcf && cases.Count == 0 && (document.IsNew || TargetDiagnostics.HasCommissioning(document.SourceText)))
        {
            cases.Add("zero.dcf");
        }

        foreach (string name in cases.Order(StringComparer.Ordinal))
        {
            yield return name;
        }
    }
}

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using EdsDcfNet;
using EdsDcfNet.Diagnostics;
using EdsDcfNet.Exceptions;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Reports;

public enum ReviewExport { Device, Supplier, Identifiers, Archive }

/// <summary>One committed model and its evidence. Reports use English, independently of UI culture.</summary>
public sealed class DeviceReview
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly Func<ReportFinding, string?>? _action;
    private readonly DeviceDocument _device;
    private readonly ValidationReport _validation;
    private readonly TargetMatrix? _targets;
    private readonly bool _unsaved;
    private readonly IReadOnlyList<ParseDiagnostic>? _reader;
    private readonly string? _hash;
    private readonly ushort[] _missing;
    public DeviceAnalysis Analysis { get; }

    // A stored signature of an SRDO in use that is not the calculated one, or that cannot be held against it.
    private static readonly SrdoSignatureState[] SignaturesToReview = [SrdoSignatureState.Differs, SrdoSignatureState.Unreadable, SrdoSignatureState.NotComparable];

    public string Decision { get; }

    public DeviceReview(DeviceDocument device, ValidationReport validation, bool modified, TargetMatrix? targets, Func<ReportFinding, string?>? action = null)
    {
        _action = action;
        _device = device;
        _validation = validation;
        _targets = targets;
        _reader = device.ReaderDiagnostics ?? ReadSavedSource(device);
        _unsaved = modified || device.IsNew;
        _hash = _unsaved ? null : TargetCompatibility.SourceHash(device);
        Analysis = new(device, validation, modified);
        _missing = [.. new ushort[] { 0x1000, 0x1001, 0x1018 }.Where(i => !device.ObjectDictionary.Objects.ContainsKey(i))];
        Decision = NeedsRework() ? "Rework required"
            : !IsComplete() ? "Incomplete — manual review required"
            : NeedsReview() ? "Review required"
            : "Passed within checked scope";
    }

    // Something in the file is wrong.
    private bool NeedsRework()
        => HasReaderFinding(ParseSeverity.Error) || _validation.ErrorCount > 0 || _missing.Length > 0 || HasFaultyValue();

    private bool HasFaultyValue()
        => Analysis.Identity.Any(i => i.Status == Assessment.Mismatch)
            || Analysis.Assignments.Any(a => a.Status is Assessment.Conflict or Assessment.Invalid)
            || Analysis.Pdos.Any(p => p.Status == Assessment.Invalid);

    // Everything the decision rests on was there and was checked.
    private bool IsComplete()
        => _reader is not null && _hash is not null && AllRulesApplied() && AllChecksRan()
            && !Analysis.Identity.Take(3).Any(i => i.Status is Assessment.Missing or Assessment.Unresolved)
            && !Analysis.Pdos.Any(p => p.Status == Assessment.Unchecked);

    private bool AllRulesApplied()
        => _validation.ProjectRules.Error is null && !_validation.ProjectRules.IsExcluded && !_validation.ProjectRules.Changes.Any(c => c.IsOff);

    private bool AllChecksRan()
        => _validation.ProfileCheckRan && _validation.ProfileHasRules && _validation.CanIdCheckRan
            && (_validation.TextValidationRan || !_device.Format.IsIni());

    // Nothing is wrong for certain, but a person has to look at it.
    private bool NeedsReview()
        => HasReaderFinding(ParseSeverity.Warning) || _validation.WarningCount > 0
            || Analysis.Formulas.Any(f => f.Problems.Count > 0) || Analysis.Assignments.Any(IsOpen)
            || Analysis.Srdos.Any(s => s.Direction != SrdoDirection.Off && SignaturesToReview.Contains(s.SignatureState));

    private bool HasReaderFinding(ParseSeverity severity) => _reader?.Any(d => d.Severity == severity) == true;

    // Without a node-ID a formula has no value yet. What it becomes for each node-ID is judged with the formulas.
    private bool IsOpen(Assignment assignment) => assignment.Status switch
    {
        Assessment.Missing or Assessment.Unchecked => true,
        Assessment.Unresolved => Analysis.NodeId is not null || assignment.Raw is not { } raw || ParameterValues.Resolve(raw, 1) is null,
        _ => false,
    };

    // Said apart from the decision about the file: which target system counts is not known here, and most
    // of the catalogue is guidance, which cannot prove that a file is imported as it stands.
    private string ImportText
    {
        get
        {
            if (_targets is null)
            {
                return "Not assessed";
            }

            string[] With(string status) => [.. _targets.Rows.Where(r => r.Cells.Any(c => c.Status == status)).Select(r => r.Target.Name)];
            (string[] problems, string[] risks) = (With("problem"), With("risk"));
            string[] parts =
            [
                .. problems.Length > 0 ? ["Problems: " + string.Join(", ", problems)] : Array.Empty<string>(),
                .. risks.Except(problems).ToArray() is { Length: > 0 } rest ? ["Risks: " + string.Join(", ", rest)] : Array.Empty<string>(),
            ];
            return parts.Length > 0
                ? string.Join(". ", parts) + ". See the import evidence below"
                : "No known problem. See the import evidence below for what was measured";
        }
    }

    // After saving, the model can differ from the original read. Use the saved snapshot,
    // never a fresh read of a path that may now contain unrelated bytes.
    private static IReadOnlyList<ParseDiagnostic>? ReadSavedSource(DeviceDocument document)
    {
        if (document.SourceText is not { } text)
        {
            return null;
        }

        try
        {
            return document.Format switch
            {
                DeviceDescriptionFormat.Eds => CanOpenFile.Eds.ReadStringWithDiagnostics(text).Diagnostics,
                DeviceDescriptionFormat.Dcf => CanOpenFile.Dcf.ReadStringWithDiagnostics(text).Diagnostics,
                DeviceDescriptionFormat.Xdd => CanOpenFile.Xdd.ReadStringWithDiagnostics(text).Diagnostics,
                DeviceDescriptionFormat.Xdc => CanOpenFile.Xdc.ReadStringWithDiagnostics(text).Diagnostics,
                _ => null,
            };
        }
        catch (Exception ex) when (ex is EdsParseException or XmlException or FormatException)
        {
            return null;
        }
    }

    private static string Hex(uint? number) => number is { } n ? $"0x{n:X8}" : "—";

    private IEnumerable<(string, string)> Facts(ReviewExport kind)
    {
        if (kind == ReviewExport.Supplier)
        {
            yield return ("Decision", Decision);
            yield return ("Import into target systems", ImportText);
        }

        yield return ("File", _device.FileName);
        yield return ("Product", _device.DeviceInfo.VendorName + " · " + _device.DeviceInfo.ProductName);
        yield return ("SHA-256", _hash ?? (_unsaved ? "Unsaved model — no file digest" : "Unavailable"));
        yield return ("Node-ID", Analysis.NodeId?.ToString(CultureInfo.InvariantCulture) ?? "Unassigned");
        yield return ("Generated", _validation.GeneratedAtText);
        yield return ("Tool", _validation.ToolName + " " + _validation.ToolVersion);
        yield return ("Checks", string.Join(", ", _validation.ChecksRun));
        if (_device.Configuration is not null)
        {
            string sheet = _device.Format.IsIni() ? "EDS" : "XDD";
            yield return ("Reference " + sheet, _validation.DataSheetPath ?? $"None — not checked against an {sheet}");
        }

        yield return ("Rules", _validation.ProjectRules.ConfigurationFileName ?? "Built-in rules");
        yield return ("Overrides", string.Join(", ", _validation.ProjectRules.Changes.Select(c => c.Code + "=" + c.SettingName).DefaultIfEmpty("None")));
        yield return ("Configuration", _validation.ProjectRules.Error is not null ? "Invalid — built-in rules used"
            : _validation.ProjectRules.IsExcluded ? "Excluded from folder validation" : "In scope");
        yield return ("Scope", "Offline file review only. No live device, conformity certification or functional safety assessment.");
    }

    private ReportTable Identifiers() => new("Communication assignments",
        ["Object", "Type", "I/O", "COB-ID", "CAN-ID", "Bits", "State"],
        Analysis.Assignments.Select(a => new[] { a.Address, a.Service, a.Direction, a.Raw ?? "—", a.CanId, a.Extended ? "29" : "11", a.Status.ToString() }));

    private static bool ValueRule(string code) => code is "OBJ002" or "OBJ003" or "OBJ004"
        or "INVALID_DATA_TYPE" or "XDD_UNRESOLVED_DATA_TYPE_ID_REF" or "XDD_LEXICAL_VALUE_INVALID"
        || code.StartsWith("VAL", StringComparison.Ordinal);

    private static bool ValueFinding(ReportFinding finding) => ValueRule(finding.Code)
        || finding.Origin == FindingOrigin.Model && (finding.ModelPath ?? finding.Location).Split('.')[^1]
            is "DataType" or "LowLimit" or "HighLimit" or "DefaultValue" or "ParameterValue";

    private IEnumerable<ReportTable> Tables(ReviewExport kind)
    {
        if (kind == ReviewExport.Identifiers)
        {
            yield return Identifiers();
            yield break;
        }

        static bool UnknownField(ReportFinding f) => f.Origin == FindingOrigin.Model && !f.HasCode &&
            string.IsNullOrWhiteSpace(f.ModelPath) && f.Location.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        var v = _validation;
        bool classified = !v.Findings.Any(UnknownField);
        string Result(IEnumerable<ReportFinding> findings, bool checkedArea)
            => findings.Any(f => f.Severity == ReportSeverity.Error) ? "Error"
                : findings.Any() ? "Warning" : checkedArea ? "No findings" : "Not assessed";
        var issues = _targets?.Rows.SelectMany(r => r.Cells.SelectMany(c => c.Issues.Select(i => (r.Target.Name, Issue: i)))).ToArray();
        yield return new("Review summary", ["Check", "Result"], new string[][]
        {
            ["Structure and syntax", Result(v.Findings.Where(f => f.Origin != FindingOrigin.Profile && !ValueFinding(f) && !UnknownField(f)), v.TextValidationRan && classified)],
            ["Data types and value ranges", Result(v.Findings.Where(ValueFinding), v.TextValidationRan && classified &&
                !v.ProjectRules.Changes.Any(c => c.IsOff && ValueRule(c.Code)))],
            ["Identity", string.Join(", ", Analysis.Identity.Take(3).Select(i => i.Status))],
            ["Mandatory objects", _missing.Length == 0 ? "1000h, 1001h and 1018h present" : "Missing: " + string.Join(", ", _missing.Select(ObjectDescriptions.Index))],
            ["Device profile", v.ProfileStatus + " · " + Result(v.Findings.Where(f => f.Origin == FindingOrigin.Profile), v.ProfileCheckRan && v.ProfileHasRules)],
            ["PDO mapping", Summary(Analysis.Pdos.Select(p => p.Status)) + " · " + Result(v.Findings.Where(f => f.Code.StartsWith("PDO", StringComparison.Ordinal)), v.TextValidationRan && Analysis.Pdos.Count > 0)],
            ["COB-IDs", Summary(Analysis.Assignments.Select(a => a.Status)) + " · " + Result(v.Findings.Where(f => f.Code.StartsWith("COB", StringComparison.Ordinal)), v.CanIdCheckRan && Analysis.Assignments.Count > 0)],
            ["SRDO signatures", Analysis.Srdos.Count == 0 ? "No SRDOs" : Summary(Analysis.Srdos.Select(SrdoReport.SignatureText))],
            ["$NODEID", Analysis.Formulas.Count == 0 ? "No formulas" : Analysis.Formulas.Any(f => f.Problems.Count > 0) ? "Review affected node-IDs below" : "Checked 1 to 127"],
            ["Import compatibility", _targets is null ? "Not assessed" : Summary(_targets.Rows.SelectMany(r => r.Cells).Select(c => c.Status))],
            ["Reader diagnostics (last saved source)", _reader is null ? "Not assessed" : _reader.Count == 0 ? "No findings" : Summary(_reader.Select(d => d.Severity))],
        });
        yield return new("Identity", ["Field", "DeviceInfo", "Object", "Value", "Result"],
            Analysis.Identity.Select(i => new[] { i.Key, Hex(i.Header), i.Address, i.Raw ?? "—", i.Status.ToString() }));
        if (_reader is { Count: > 0 })
        {
            yield return new("Reader diagnostics (last saved source)", ["Severity", "Code", "Location", "Line", "Input", "Substitute", "Reason"],
                _reader.Select(d => new[] { d.Severity.ToString(), d.Code, d.Path, d.Line?.ToString(CultureInfo.InvariantCulture) ?? "—",
                    d.RawValue ?? "—", d.CoercedTo ?? "—", d.Message }));
        }

        if (v.Findings.Count > 0)
        {
            yield return new("Findings and corrections", ["Severity", "Rule", "Location", "Line", "Finding", "Action"],
                v.Findings.Select(f => new[] { f.Severity.ToString(), f.Code, f.Location, f.Line?.ToString(CultureInfo.InvariantCulture) ?? "—", f.Message, _action?.Invoke(f) ?? ActionFor(f) }));
        }

        if (Analysis.Identity.Any(i => i.Status == Assessment.Mismatch))
        {
            yield return new("Reconcile identity with the supplier", ["Field", "Action"],
                Analysis.Identity.Where(i => i.Status == Assessment.Mismatch).Select(i => new[] { i.Key, "Confirm " + i.Address + " before changing DeviceInfo." }));
        }

        if (Analysis.Pdos.Count > 0)
        {
            yield return new("PDO mapping", ["PDO", "Object", "Slots", "Bits", "Free", "Usage", "State"],
                Analysis.Pdos.Select(p => new[] { p.Name, ObjectDescriptions.Index(p.Index), Number(p.Pdo.MappedCount), Number(p.Pdo.UsedBits),
                    Number(p.Remaining), FormattableString.Invariant($"{p.Percent:0.##}%"), p.Status.ToString() }));
        }

        if (Analysis.Srdos.Count > 0)
        {
            yield return new("SRDO signatures", ["SRDO", "Object", "Stored", "Calculated", "Result"],
                Analysis.Srdos.Select(s => new[] { Number(s.Number) + (s.Direction == SrdoDirection.Off ? " (not used)" : ""), $"{ObjectDescriptions.Index(SrdoSignature.Index)}:{s.Number:X2}",
                    s.StoredSignature?.Raw ?? "—", s.CalculatedSignature is { } signature ? ObjectDescriptions.Index(signature) : "—", SrdoReport.SignatureText(s) }));
        }

        if (Analysis.Assignments.Any(a => a.Status == Assessment.Conflict))
        {
            yield return new("Assign a unique identifier to each active producer", ["Object", "CAN-ID"],
                Analysis.Assignments.Where(a => a.Status == Assessment.Conflict).Select(a => new[] { a.Address, a.CanId }));
        }

        if (Analysis.Assignments.Count > 0)
        {
            yield return Identifiers();
        }

        if (Analysis.Formulas.Any(f => f.Problems.Count > 0))
        {
            yield return new("Check these formulas before assigning node-IDs", ["Object", "Field", "Expression", "Problem", "Node-IDs"],
                Analysis.Formulas.SelectMany(f => f.Problems.Select(p => new[] { ObjectDescriptions.Index(f.Formula.Index)
                    + (f.Formula.SubIndex is { } i ? $":{i:X2}" : ""), f.Formula.Keyword, f.Formula.Expression, p.Kind.ToString(), string.Join(", ", p.NodeIds) })));
        }

        if (_targets is not null)
        {
            yield return new("Import evidence · " + _targets.RuleSet, ["Target", "Scope", "Import", "PDO", "SRDO"],
                _targets.Rows.Select(r => new[] { r.Target.Name, r.Scope, r.Cells[0].Status, r.Cells[1].Status, r.Cells[2].Status }));
        }

        if (issues is { Length: > 0 })
        {
            yield return new("Import recommendations", ["Target", "Rule", "Object", "Action"],
                issues.Select(row => new[] { row.Name, row.Issue.Finding.Code, row.Issue.Address ?? "File", row.Issue.Recommendation }));
        }
    }

    private static string Summary<T>(IEnumerable<T> values)
        => string.Join(", ", values.GroupBy(x => x).Select(g => $"{g.Key}: {Number(g.Count())}").DefaultIfEmpty("None declared"));

    private static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static string ActionFor(ReportFinding f) => f.Code switch
    {
        "MND005" or "MND005.identity-mismatch" => "Reconcile DeviceInfo with 1018h and confirm the intended device revision.",
        _ when ValueFinding(f) => "Check the declared data type, limits, default and configured value at this address.",
        _ when f.Code.StartsWith("PDO", StringComparison.Ordinal) => "Check mapping target, access, bit width and the 64-bit total.",
        _ when f.Code.StartsWith("COB", StringComparison.Ordinal) => "Check frame format, enable flags and producer assignments.",
        _ => "Verify " + (f.RuleTitle ?? f.Location) + (f.SpecReference is null ? "." : " against " + f.SpecReference + "."),
    };

    private static string Title(ReviewExport kind) => kind switch
    {
        ReviewExport.Supplier => "Supplier Acceptance Report",
        ReviewExport.Identifiers => "CAN-ID allocation",
        _ => "Device analysis",
    };

    public ReportDocument Document(ReviewExport kind)
        => ReportDocument.OfTables(Title(kind), [.. Facts(kind)], [.. Tables(kind)], "No data");

    public string Render(ReviewExport kind, ReportFormat format)
    {
        if (kind == ReviewExport.Archive && format == ReportFormat.Json)
        {
            return Archive();
        }

        if (kind == ReviewExport.Identifiers && format == ReportFormat.Json)
        {
            return JsonSerializer.Serialize(new { schemaVersion = 1, Analysis.NodeId, Analysis.Assignments }, Options);
        }

        if (kind == ReviewExport.Identifiers && format == ReportFormat.Csv)
        {
            ReportTable table = Identifiers();
            return "\uFEFF" + string.Concat(table.Rows.Prepend([.. table.Heads])
                .Select(row => ObjectRowFormat.Csv(row.Select(SpreadsheetText.Of)) + "\r\n"));
        }

        return format switch
        {
            ReportFormat.Html => TableReportWriter.Html(Title(kind), [.. Facts(kind)], [.. Tables(kind)], "No data"),
            ReportFormat.Markdown => TableReportWriter.Markdown(Title(kind), [.. Facts(kind)], [.. Tables(kind)], "No data"),
            _ => throw new ArgumentOutOfRangeException(nameof(format)),
        };
    }

    private string Archive() => JsonSerializer.Serialize(new
    {
        schemaVersion = 1,
        kind = "device",
        tool = new { name = _validation.ToolName, version = _validation.ToolVersion },
        _device.FileName,
        format = _validation.FormatName.ToLowerInvariant(),
        unsaved = _unsaved,
        sha256 = _hash,
        _device.FileInfo,
        _device.DeviceInfo,
        _device.Commissioning,
        objects = _device.ObjectDictionary.Objects.Values.OrderBy(o => o.Index),
        _device.AdditionalSections,
        _device.SupportedModules,
        _device.Comments,
        _device.Tools,
        _device.DynamicChannels,
        formulas = Analysis.Formulas.Select(f => new
        {
            f.Formula,
            problems = f.Problems.Select(p => new
            {
                p.Kind,
                p.NodeIds,
                otherIndex = p.Other?.Index,
                otherSubIndex = p.Other?.SubIndex,
            })
        }),
        Analysis.Identity,
        Analysis.Assignments,
        Analysis.Pdos,
        srdos = Analysis.Srdos.Select(s => new
        {
            s.Number,
            s.Direction,
            s.CommunicationIndex,
            s.MappingIndex,
            s.PlainCobId,
            s.InvertedCobId,
            s.Entries,
            s.SignatureState,
            s.StoredSignature,
            s.CalculatedSignature
        }),
        profile = _validation.ProfileStatus,
        validation = new
        {
            reader = _reader,
            readerSource = _reader is null ? null : "lastSavedSource",
            _validation.ChecksRun,
            _validation.Findings,
            _validation.ProjectRules.Changes,
        },
        targets = _targets,
    }, Options);
}

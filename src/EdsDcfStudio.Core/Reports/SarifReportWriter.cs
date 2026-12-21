using System.Buffers;
using System.Text;
using System.Text.Json;
using EdsDcfStudio.Core.Diagnostics;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Reports;

/// <summary>
/// Writes a <see cref="ValidationReport"/> as SARIF 2.1.0, the format code-scanning pipelines read.
/// The mapping is documented in docs/reports.md.
/// </summary>
public static class SarifReportWriter
{
    /// <summary>The schema the log declares in <c>$schema</c>.</summary>
    public const string SchemaUri = "https://docs.oasis-open.org/sarif/sarif/v2.1.0/errata01/os/schemas/sarif-schema-2.1.0.json";

    /// <summary>
    /// The rule id of a finding that has no rule code: <c>NOCODE-MODEL</c>, <c>NOCODE-TEXT</c>,
    /// <c>NOCODE-PROFILE</c> or <c>NOCODE-READER</c>, one per origin, so that results stay
    /// groupable and the ids stay the same from one run to the next.
    /// </summary>
    public static string PlaceholderRuleId(FindingOrigin origin) => "NOCODE-" + origin.ToString().ToUpperInvariant();

    /// <summary>
    /// The URI of the document for <c>artifactLocation.uri</c>: the file URI of its full path
    /// (<c>file:///home/me/a%20b.dcf</c>), or, for a document without a file, its name as a
    /// relative reference. Every part is percent-encoded as UTF-8.
    /// </summary>
    public static string ArtifactUri(ValidationReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return report.FilePath is { Length: > 0 } path
            && Path.IsPathRooted(path)
            && Uri.TryCreate(path, UriKind.Absolute, out Uri? uri)
            && uri.IsFile
                ? uri.AbsoluteUri
                : Uri.EscapeDataString(report.FileName);
    }

    /// <summary>Renders the report. The text uses <c>\n</c> line endings and ends with one.</summary>
    public static string Write(ValidationReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        string artifact = ArtifactUri(report);
        List<string> ruleIds = [.. report.Findings.Select(RuleId).Distinct(StringComparer.Ordinal)];

        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer, JsonReportWriter.Options))
        {
            json.WriteStartObject();
            json.WriteString("$schema", SchemaUri);
            json.WriteString("version", "2.1.0");
            json.WriteStartArray("runs");
            json.WriteStartObject();

            json.WriteStartObject("tool");
            json.WriteStartObject("driver");
            json.WriteString("name", report.ToolName);
            json.WriteString("version", report.ToolVersion);
            json.WriteString("informationUri", ProjectLinks.Repository.AbsoluteUri);
            json.WriteStartArray("rules");
            foreach (string id in ruleIds)
            {
                WriteRule(json, id, report.Findings.First(f => RuleId(f) == id));
            }

            json.WriteEndArray();
            json.WriteEndObject();
            json.WriteEndObject();

            json.WriteStartArray("artifacts");
            json.WriteStartObject();
            json.WriteStartObject("location");
            json.WriteString("uri", artifact);
            json.WriteEndObject();
            json.WriteEndObject();
            json.WriteEndArray();

            json.WriteStartArray("invocations");
            json.WriteStartObject();
            json.WriteBoolean("executionSuccessful", true);
            json.WriteString("endTimeUtc", report.GeneratedAtText);
            json.WriteEndObject();
            json.WriteEndArray();

            json.WriteStartArray("results");
            foreach (ReportFinding finding in report.Findings)
            {
                WriteResult(json, finding, artifact, ruleIds.IndexOf(RuleId(finding)));
            }

            json.WriteEndArray();

            json.WriteStartObject("properties");
            json.WriteString("format", report.FormatName);
            if (report.ProfileName is { } profile)
            {
                json.WriteString("deviceProfile", profile);
            }

            json.WriteEndObject();

            json.WriteEndObject();
            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n";
    }

    private static string RuleId(ReportFinding finding) => finding.HasCode ? finding.Code : PlaceholderRuleId(finding.Origin);

    private static void WriteRule(Utf8JsonWriter json, string id, ReportFinding example)
    {
        json.WriteStartObject();
        json.WriteString("id", id);
        if (!example.HasCode)
        {
            json.WriteStartObject("shortDescription");
            json.WriteString("text", $"Finding without a rule code ({OriginDescription(example.Origin)})");
            json.WriteEndObject();
        }
        else if (example.RuleTitle is { } title)
        {
            json.WriteStartObject("shortDescription");
            json.WriteString("text", title);
            json.WriteEndObject();
        }

        if (example.SpecReference is { } reference)
        {
            json.WriteStartObject("help");
            json.WriteString("text", "Specification: " + reference);
            json.WriteEndObject();
        }

        if (RuleCatalog.Find(example.Code)?.HelpUri is { } helpUri)
        {
            json.WriteString("helpUri", helpUri.AbsoluteUri);
        }

        json.WriteStartObject("properties");
        if (example.SpecReference is { } specReference)
        {
            json.WriteString("specReference", specReference);
        }

        json.WriteEndObject();
        json.WriteEndObject();
    }

    private static void WriteResult(Utf8JsonWriter json, ReportFinding finding, string artifact, int ruleIndex)
    {
        json.WriteStartObject();
        json.WriteString("ruleId", RuleId(finding));
        json.WriteNumber("ruleIndex", ruleIndex);
        json.WriteString("level", finding.Severity == ReportSeverity.Error ? "error" : "warning");
        json.WriteStartObject("message");
        json.WriteString("text", finding.Message);
        json.WriteEndObject();

        json.WriteStartArray("locations");
        json.WriteStartObject();
        json.WriteStartObject("physicalLocation");
        json.WriteStartObject("artifactLocation");
        json.WriteString("uri", artifact);
        json.WriteNumber("index", 0);
        json.WriteEndObject();
        if (finding.Line is { } line and > 0)
        {
            json.WriteStartObject("region");
            json.WriteNumber("startLine", line);
            json.WriteEndObject();
        }

        json.WriteEndObject();
        if (finding.Location.Length > 0)
        {
            json.WriteStartArray("logicalLocations");
            json.WriteStartObject();
            json.WriteString("fullyQualifiedName", finding.Location);
            json.WriteEndObject();
            json.WriteEndArray();
        }

        json.WriteEndObject();
        json.WriteEndArray();

        json.WriteStartObject("properties");
        json.WriteString("origin", JsonReportWriter.OriginName(finding));
        json.WriteEndObject();
        json.WriteEndObject();
    }

    private static string OriginDescription(FindingOrigin origin) => origin switch
    {
        FindingOrigin.Model => "model validation",
        FindingOrigin.Text => "file text",
        FindingOrigin.Profile => "device profile",
        _ => "reader diagnostic",
    };
}

using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace EdsDcfStudio.Core.Reports;

/// <summary>
/// Writes a <see cref="ValidationReport"/> in the application's own JSON shape, for scripts.
/// The shape is documented in docs/reports.md; <see cref="SchemaVersion"/> changes when a
/// property is removed or changes its meaning.
/// </summary>
public static class JsonReportWriter
{
    /// <summary>The version of the shape, written as <c>schemaVersion</c>.</summary>
    public const int SchemaVersion = 1;

    /// <summary>The options both JSON writers use: indented, <c>\n</c>, non-ASCII text as it is.</summary>
    internal static JsonWriterOptions Options { get; } = new()
    {
        Indented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Renders the report. The text uses <c>\n</c> line endings and ends with one.</summary>
    public static string Write(ValidationReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer, Options))
        {
            json.WriteStartObject();
            json.WriteNumber("schemaVersion", SchemaVersion);

            json.WriteStartObject("tool");
            json.WriteString("name", report.ToolName);
            json.WriteString("version", report.ToolVersion);
            json.WriteEndObject();

            json.WriteString("generatedAt", report.GeneratedAtText);

            WriteDocumentParts(json, report);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n";
    }

    /// <summary>
    /// Writes what a single report says about its document — <c>document</c>, <c>profile</c>,
    /// <c>checks</c>, <c>summary</c> and <c>findings</c> — into the object that is open. The
    /// folder report writes the same shape for every file.
    /// </summary>
    internal static void WriteDocumentParts(Utf8JsonWriter json, ValidationReport report)
    {
        json.WriteStartObject("document");
        json.WriteString("fileName", report.FileName);
        WriteNullable(json, "filePath", report.FilePath);
        json.WriteString("format", report.FormatName);
        json.WriteBoolean("unsavedChanges", report.IsUnsaved);
        json.WriteEndObject();

        json.WriteStartObject("profile");
        if (report.DeviceProfile is { } profile)
        {
            json.WriteNumber("declared", profile);
        }
        else
        {
            json.WriteNull("declared");
        }

        WriteNullable(json, "name", report.ProfileName);
        json.WriteBoolean("hasRules", report.ProfileHasRules);
        json.WriteBoolean("checked", report.ProfileCheckRan && report.DeviceProfile is not null && report.ProfileHasRules);
        json.WriteEndObject();

        json.WriteStartObject("checks");
        json.WriteBoolean("model", true);
        json.WriteBoolean("text", report.TextValidationRan);
        json.WriteBoolean("canIds", report.CanIdCheckRan);
        json.WriteBoolean("profile", report.ProfileCheckRan);
        json.WriteBoolean("readerDiagnostics", report.ReaderDiagnosticsRan);
        json.WriteBoolean("dataSheet", report.DataSheetPath is not null);
        json.WriteEndObject();

        WriteNullable(json, "dataSheetPath", report.DataSheetPath);

        WriteProjectRules(json, report.ProjectRules);

        json.WriteStartObject("summary");
        json.WriteNumber("errors", report.ErrorCount);
        json.WriteNumber("warnings", report.WarningCount);
        json.WriteNumber("total", report.Findings.Count);
        json.WriteEndObject();

        json.WriteStartArray("findings");
        foreach (ReportFinding finding in report.Findings)
        {
            json.WriteStartObject();
            json.WriteString("severity", SeverityName(finding.Severity));
            WriteNullable(json, "code", finding.HasCode ? finding.Code : null);
            json.WriteString("message", finding.Message);
            json.WriteString("location", finding.Location);
            if (finding.Line is { } line)
            {
                json.WriteNumber("line", line);
            }
            else
            {
                json.WriteNull("line");
            }

            json.WriteString("origin", OriginName(finding));
            WriteNullable(json, "ruleTitle", finding.RuleTitle);
            WriteNullable(json, "specReference", finding.SpecReference);
            json.WriteEndObject();
        }

        json.WriteEndArray();
    }

    /// <summary>
    /// Writes <c>projectConfiguration</c>: <c>status</c> (<c>none</c>, <c>applied</c>, <c>invalid</c>),
    /// the <c>path</c> of the file, why it is <c>error</c>, whether it <c>excludesFile</c> and the
    /// <c>ruleChanges</c> it makes for this file.
    /// </summary>
    internal static void WriteProjectRules(Utf8JsonWriter json, Validation.ProjectRules rules)
    {
        json.WriteStartObject("projectConfiguration");
        json.WriteString("status", ProjectRulesText.StatusName(rules.Status));
        WriteNullable(json, "path", rules.ConfigurationPath);
        WriteNullable(json, "error", rules.Error);
        json.WriteBoolean("excludesFile", rules.IsExcluded);
        json.WriteStartArray("ruleChanges");
        foreach (Validation.RuleChange change in rules.Changes)
        {
            json.WriteStartObject();
            json.WriteString("code", change.Code);
            json.WriteString("severity", change.SettingName);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    internal static string SeverityName(ReportSeverity severity) => severity == ReportSeverity.Error ? "error" : "warning";

    internal static string OriginName(ReportFinding finding) => finding.Origin.ToString().ToLowerInvariant();

    internal static void WriteNullable(Utf8JsonWriter json, string name, string? value)
    {
        if (value is null)
        {
            json.WriteNull(name);
        }
        else
        {
            json.WriteString(name, value);
        }
    }
}

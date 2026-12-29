using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Reports;

/// <summary>
/// Renders a <see cref="FolderReport"/> — one file for a whole folder — in one of the four report
/// formats. The writers reuse the building blocks of the single-file writers; the shapes are
/// documented in docs/reports.md.
/// </summary>
public static class FolderReportFormats
{
    /// <summary>Renders <paramref name="report"/> in <paramref name="format"/>: text with <c>\n</c> line endings.</summary>
    public static string Render(FolderReport report, ReportFormat format)
    {
        ArgumentNullException.ThrowIfNull(report);

        return format switch
        {
            ReportFormat.Html => FolderHtmlReportWriter.Write(report),
            ReportFormat.Markdown => FolderMarkdownReportWriter.Write(report),
            ReportFormat.Sarif => FolderSarifReportWriter.Write(report),
            ReportFormat.Json => FolderJsonReportWriter.Write(report),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
        };
    }

    /// <summary>The same report for the PDF, which is no text and has its writer in the application.</summary>
    public static ReportDocument Document(FolderReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return ReportDocuments.Of(report);
    }

    /// <summary>The state of a file as the reports word it.</summary>
    internal static string StatusText(FolderFileStatus status) => status switch
    {
        FolderFileStatus.Clean => "Clean",
        FolderFileStatus.WarningsOnly => "Warnings",
        FolderFileStatus.Errors => "Errors",
        FolderFileStatus.Excluded => "Excluded",
        _ => "Unreadable",
    };

    /// <summary>The state of a file as the JSON shape names it.</summary>
    internal static string StatusName(FolderFileStatus status) => status switch
    {
        FolderFileStatus.Clean => "clean",
        FolderFileStatus.WarningsOnly => "warnings",
        FolderFileStatus.Errors => "errors",
        FolderFileStatus.Excluded => "excluded",
        _ => "unreadable",
    };

    /// <summary>What is said of the device profile of a file: the report's status, or the reason there is none.</summary>
    internal static string ProfileText(FolderFileResult file)
        => file.Report?.ProfileStatus ?? (file.IsExcluded ? "unknown (file excluded)" : "unknown (file not read)");

    /// <summary>The configuration files of a run, one line each: the path, whether it was applied or invalid, and how many files it covered.</summary>
    internal static IEnumerable<string> ConfigurationLines(FolderReport report)
        => report.ConfigurationFiles.Select(use => use.Status == ProjectRulesStatus.Invalid
            ? string.Create(CultureInfo.InvariantCulture, $"{use.Path} (invalid, not applied to {Plural(use.Files, "file")}: {use.Error})")
            : string.Create(CultureInfo.InvariantCulture, $"{use.Path} (applied to {Plural(use.Files, "file")})"));

    /// <summary>The lines of the excluded files' section: their relative paths.</summary>
    internal static IEnumerable<string> ExcludedPaths(FolderReport report)
        => report.Files.Where(f => f.IsExcluded).Select(f => f.File.RelativePath);

    /// <summary>The kind of failure as the JSON shape names it: <c>unreadable</c> or <c>malformed</c>.</summary>
    internal static string FailureKind(FolderFileResult file) => (file.Failure ?? DeviceDocumentError.Malformed).ToString().ToLowerInvariant();

    /// <summary>The sentence of the reports for the totals line.</summary>
    /// <summary>The totals of the files, and the conflicts between them, which belong to none of the files.</summary>
    internal static string TotalsLine(FolderReport report)
        => report.Networks.Sum(n => n.Conflicts.Count) is > 0 and var conflicts
            ? $"{TotalsLine(report.Totals)} {Plural(conflicts, "network conflict")}."
            : TotalsLine(report.Totals);

    private static string TotalsLine(FolderTotals totals)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"{Plural(totals.Files, "file")}: {totals.FilesWithErrors} with errors, {totals.FilesWithWarningsOnly} with warnings only, {totals.CleanFiles} clean, {totals.UnreadableFiles} unreadable{(totals.ExcludedFiles > 0 ? $", {totals.ExcludedFiles} excluded" : string.Empty)}. {Plural(totals.Errors, "error")}, {Plural(totals.Warnings, "warning")}.");

    /// <summary>The networks of a run, one line each: the number and how many devices it has.</summary>
    internal static string NetworkLine(FolderNetwork network)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"{(network.NetNumber == 0 ? "No network number" : $"Network number {network.NetNumber}")}: {Plural(network.Nodes.Count, "device")}, {Plural(network.Conflicts.Count, "conflict")}");

    /// <summary>What is wrong, in a sentence.</summary>
    internal static string ConflictText(NetworkConflict conflict)
        => conflict.Kind switch
        {
            NetworkConflictKind.BitRate => $"Different bit rates: {conflict.Number} kbit/s",
            NetworkConflictKind.Variants => $"DCF and XDC of node {conflict.Number} contradict each other",
            NetworkConflictKind.NodeId => $"Node-ID {conflict.Number} is used by several devices",
            _ => $"CAN-ID {conflict.Number} is sent by several devices",
        };

    internal static string Plural(int count, string noun)
        => string.Create(CultureInfo.InvariantCulture, $"{count} {noun}{(count == 1 ? string.Empty : "s")}");
}

/// <summary>Writes a <see cref="FolderReport"/> as Markdown: the facts, a table with one row per file, and the findings of each file.</summary>
public static class FolderMarkdownReportWriter
{
    /// <summary>Renders the report. The text uses <c>\n</c> line endings and is English.</summary>
    public static string Write(FolderReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var text = new StringBuilder();
        text.Append("# Validation report: folder ").Append(MarkdownReportWriter.Escape(report.FolderName)).Append("\n\n");
        text.Append("- **Folder:** ").Append(MarkdownReportWriter.Escape(report.FolderPath)).Append('\n');
        text.Append("- **Checks:** ").Append(string.Join(", ", report.ChecksRun)).Append('\n');
        foreach (string line in FolderReportFormats.ConfigurationLines(report))
        {
            text.Append("- **Project configuration:** ").Append(MarkdownReportWriter.Escape(line)).Append('\n');
        }

        text.Append("- **Tool:** ").Append(MarkdownReportWriter.Escape(report.ToolName)).Append(' ').Append(MarkdownReportWriter.Escape(report.ToolVersion)).Append('\n');
        text.Append("- **Generated:** ").Append(report.GeneratedAtText).Append('\n');
        if (report.SkippedFolders > 0)
        {
            text.Append("- **Skipped folders:** ").Append(report.SkippedFolders.ToString(CultureInfo.InvariantCulture)).Append(" (links, or not readable)\n");
        }

        if (!report.IsComplete)
        {
            text.Append("- **Scan:** cancelled; the files below are those reached so far\n");
        }

        text.Append('\n');
        if (report.Files.Count == 0)
        {
            text.Append("**Summary:** No device descriptions found.\n");
            return text.ToString();
        }

        text.Append("**Summary:** ").Append(FolderReportFormats.TotalsLine(report)).Append("\n\n");
        text.Append("| File | Format | Device profile | Errors | Warnings | State |\n");
        text.Append("| --- | --- | --- | --- | --- | --- |\n");
        foreach (FolderFileResult file in report.Files)
        {
            text.Append("| ").Append(MarkdownReportWriter.Escape(file.File.RelativePath))
                .Append(" | ").Append(file.Format.ToString().ToUpperInvariant())
                .Append(" | ").Append(MarkdownReportWriter.Escape(FolderReportFormats.ProfileText(file)))
                .Append(" | ").Append(file.ErrorCount.ToString(CultureInfo.InvariantCulture))
                .Append(" | ").Append(file.WarningCount.ToString(CultureInfo.InvariantCulture))
                .Append(" | ").Append(FolderReportFormats.StatusText(file.Status))
                .Append(" |\n");
        }

        AppendNetworks(text, report.Networks);
        foreach (FolderFileResult file in report.Files.Where(f => f.Status != FolderFileStatus.Clean))
        {
            text.Append("\n## ").Append(MarkdownReportWriter.Escape(file.File.RelativePath)).Append("\n\n");
            if (file.IsExcluded)
            {
                text.Append("Excluded by the project configuration ").Append(MarkdownReportWriter.Escape(file.ProjectRules.ConfigurationPath ?? string.Empty))
                    .Append("; not checked.\n");
                continue;
            }

            if (file.Report is not { } single)
            {
                text.Append("Could not be read (").Append(FolderReportFormats.FailureKind(file)).Append("): ")
                    .Append(MarkdownReportWriter.Escape(file.FailureMessage ?? string.Empty)).Append('\n');
                continue;
            }

            text.Append("**Summary:** ")
                .Append(MarkdownReportWriter.Count(single.ErrorCount, "error")).Append(", ")
                .Append(MarkdownReportWriter.Count(single.WarningCount, "warning")).Append(".\n\n");
            MarkdownReportWriter.AppendFindingsTable(text, single.Findings);
        }

        return text.ToString();
    }

    private static void AppendNetworks(StringBuilder text, IReadOnlyList<FolderNetwork> networks)
    {
        if (networks.Count == 0)
        {
            return;
        }

        text.Append("\n## Devices in the same network\n\n");
        foreach (FolderNetwork network in networks)
        {
            text.Append("- ").Append(MarkdownReportWriter.Escape(FolderReportFormats.NetworkLine(network))).Append('\n');
        }

        NetworkConflict[] conflicts = [.. networks.SelectMany(n => n.Conflicts)];
        if (conflicts.Length == 0)
        {
            return;
        }

        text.Append("\n| Conflict | File | Object |\n| --- | --- | --- |\n");
        foreach (NetworkConflict conflict in conflicts)
        {
            foreach (NetworkPlace place in conflict.Places)
            {
                text.Append("| ").Append(FolderReportFormats.ConflictText(conflict))
                    .Append(" | ").Append(MarkdownReportWriter.Escape(place.Node.File.RelativePath))
                    .Append(" | ").Append(place.Detail(conflict.Kind)).Append(" |\n");
            }
        }
    }
}

/// <summary>Writes a <see cref="FolderReport"/> as one self-contained HTML page, in the style of the single-file report.</summary>
public static class FolderHtmlReportWriter
{
    /// <summary>Renders the report. The text uses <c>\n</c> line endings and is English.</summary>
    public static string Write(FolderReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var html = new StringBuilder();
        HtmlReportWriter.AppendStart(html, $"Validation report: folder {report.FolderName}");

        html.Append("<dl>\n");
        HtmlReportWriter.Fact(html, "Folder", report.FolderPath);
        HtmlReportWriter.Fact(html, "Checks", string.Join(", ", report.ChecksRun));
        foreach (string line in FolderReportFormats.ConfigurationLines(report))
        {
            HtmlReportWriter.Fact(html, "Project configuration", line);
        }

        HtmlReportWriter.Fact(html, "Tool", $"{report.ToolName} {report.ToolVersion}");
        HtmlReportWriter.Fact(html, "Generated", report.GeneratedAtText);
        if (report.SkippedFolders > 0)
        {
            HtmlReportWriter.Fact(html, "Skipped folders", string.Create(CultureInfo.InvariantCulture, $"{report.SkippedFolders} (links, or not readable)"));
        }

        if (!report.IsComplete)
        {
            HtmlReportWriter.Fact(html, "Scan", "cancelled; the files below are those reached so far");
        }

        html.Append("</dl>\n");

        if (report.Files.Count == 0)
        {
            html.Append("<p class=\"summary\">No device descriptions found.</p>\n</body>\n</html>\n");
            return html.ToString();
        }

        html.Append("<p class=\"summary\">").Append(HtmlReportWriter.Encode(FolderReportFormats.TotalsLine(report))).Append("</p>\n");
        html.Append("<table>\n<thead>\n<tr><th>File</th><th>Format</th><th>Device profile</th><th>Errors</th><th>Warnings</th><th>State</th></tr>\n</thead>\n<tbody>\n");
        foreach (FolderFileResult file in report.Files)
        {
            string cssClass = file.Status switch
            {
                FolderFileStatus.Errors or FolderFileStatus.Unreadable => "error",
                FolderFileStatus.WarningsOnly => "warning",
                FolderFileStatus.Excluded => "title",
                _ => string.Empty,
            };
            html.Append("<tr><td><code>").Append(HtmlReportWriter.Encode(file.File.RelativePath)).Append("</code></td>")
                .Append("<td>").Append(file.Format.ToString().ToUpperInvariant()).Append("</td>")
                .Append("<td>").Append(HtmlReportWriter.Encode(FolderReportFormats.ProfileText(file))).Append("</td>")
                .Append("<td class=\"num\">").Append(file.ErrorCount.ToString(CultureInfo.InvariantCulture)).Append("</td>")
                .Append("<td class=\"num\">").Append(file.WarningCount.ToString(CultureInfo.InvariantCulture)).Append("</td>")
                .Append("<td class=\"").Append(cssClass).Append("\">").Append(FolderReportFormats.StatusText(file.Status)).Append("</td></tr>\n");
        }

        html.Append("</tbody>\n</table>\n");
        AppendNetworks(html, report.Networks);

        foreach (FolderFileResult file in report.Files.Where(f => f.Status != FolderFileStatus.Clean))
        {
            html.Append("<h2>").Append(HtmlReportWriter.Encode(file.File.RelativePath)).Append("</h2>\n");
            if (file.IsExcluded)
            {
                html.Append("<p>Excluded by the project configuration <code>").Append(HtmlReportWriter.Encode(file.ProjectRules.ConfigurationPath ?? string.Empty))
                    .Append("</code>; not checked.</p>\n");
                continue;
            }

            if (file.Report is not { } single)
            {
                html.Append("<p class=\"error\">Could not be read (").Append(FolderReportFormats.FailureKind(file)).Append("): ")
                    .Append(HtmlReportWriter.Encode(file.FailureMessage ?? string.Empty)).Append("</p>\n");
                continue;
            }

            html.Append("<p class=\"summary\">").Append(HtmlReportWriter.Count(single.ErrorCount, "error")).Append(", ")
                .Append(HtmlReportWriter.Count(single.WarningCount, "warning")).Append(".</p>\n");
            HtmlReportWriter.AppendFindingsTable(html, single.Findings);
        }

        html.Append("</body>\n</html>\n");
        return html.ToString();
    }

    private static void AppendNetworks(StringBuilder html, IReadOnlyList<FolderNetwork> networks)
    {
        if (networks.Count == 0)
        {
            return;
        }

        html.Append("<h2>Devices in the same network</h2>\n<ul>\n");
        foreach (FolderNetwork network in networks)
        {
            html.Append("<li>").Append(HtmlReportWriter.Encode(FolderReportFormats.NetworkLine(network))).Append("</li>\n");
        }

        html.Append("</ul>\n");
        NetworkConflict[] conflicts = [.. networks.SelectMany(n => n.Conflicts)];
        if (conflicts.Length == 0)
        {
            return;
        }

        html.Append("<table>\n<thead>\n<tr><th>Conflict</th><th>File</th><th>Object</th></tr>\n</thead>\n<tbody>\n");
        foreach (NetworkConflict conflict in conflicts)
        {
            foreach (NetworkPlace place in conflict.Places)
            {
                html.Append("<tr><td class=\"error\">").Append(FolderReportFormats.ConflictText(conflict))
                    .Append("</td><td><code>").Append(HtmlReportWriter.Encode(place.Node.File.RelativePath))
                    .Append("</code></td><td>").Append(place.Detail(conflict.Kind)).Append("</td></tr>\n");
            }
        }

        html.Append("</tbody>\n</table>\n");
    }
}

/// <summary>
/// Writes a <see cref="FolderReport"/> in the application's own JSON shape: the totals, and for
/// every file the shape of a single report (<see cref="JsonReportWriter"/>) under its relative path.
/// </summary>
public static class FolderJsonReportWriter
{
    /// <summary>The version of the shape, written as <c>schemaVersion</c>.</summary>
    public const int SchemaVersion = 1;

    /// <summary>Renders the report. The text uses <c>\n</c> line endings and ends with one.</summary>
    public static string Write(FolderReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer, JsonReportWriter.Options))
        {
            json.WriteStartObject();
            json.WriteNumber("schemaVersion", SchemaVersion);
            json.WriteString("kind", "folder");

            json.WriteStartObject("tool");
            json.WriteString("name", report.ToolName);
            json.WriteString("version", report.ToolVersion);
            json.WriteEndObject();

            json.WriteString("generatedAt", report.GeneratedAtText);

            json.WriteStartObject("folder");
            json.WriteString("path", report.FolderPath);
            json.WriteBoolean("complete", report.IsComplete);
            json.WriteNumber("skippedFolders", report.SkippedFolders);
            json.WriteEndObject();

            json.WriteStartObject("checks");
            json.WriteBoolean("model", true);
            json.WriteBoolean("text", true);
            json.WriteBoolean("canIds", true);
            json.WriteBoolean("profile", report.ProfileCheckRan);
            json.WriteBoolean("readerDiagnostics", report.ReaderDiagnosticsRan);
            json.WriteBoolean("dataSheet", report.DataSheetCheckRan);
            json.WriteEndObject();

            FolderTotals totals = report.Totals;
            json.WriteStartObject("summary");
            json.WriteNumber("files", totals.Files);
            json.WriteNumber("filesWithErrors", totals.FilesWithErrors);
            json.WriteNumber("filesWithWarningsOnly", totals.FilesWithWarningsOnly);
            json.WriteNumber("cleanFiles", totals.CleanFiles);
            json.WriteNumber("unreadableFiles", totals.UnreadableFiles);
            json.WriteNumber("excludedFiles", totals.ExcludedFiles);
            json.WriteNumber("errors", totals.Errors);
            json.WriteNumber("warnings", totals.Warnings);
            json.WriteNumber("networkConflicts", report.Networks.Sum(n => n.Conflicts.Count));
            json.WriteEndObject();

            json.WriteStartArray("projectConfigurations");
            foreach (ProjectConfigurationUse use in report.ConfigurationFiles)
            {
                json.WriteStartObject();
                json.WriteString("path", use.Path);
                json.WriteString("status", ProjectRulesText.StatusName(use.Status));
                JsonReportWriter.WriteNullable(json, "error", use.Error);
                json.WriteNumber("files", use.Files);
                json.WriteEndObject();
            }

            json.WriteEndArray();

            json.WriteStartArray("networks");
            foreach (FolderNetwork network in report.Networks)
            {
                WriteNetwork(json, network);
            }

            json.WriteEndArray();

            json.WriteStartArray("files");
            foreach (FolderFileResult file in report.Files)
            {
                json.WriteStartObject();
                json.WriteString("path", file.File.RelativePath);
                json.WriteString("status", FolderReportFormats.StatusName(file.Status));
                if (file.Report is { } single)
                {
                    JsonReportWriter.WriteDocumentParts(json, single);
                }
                else
                {
                    json.WriteStartObject("document");
                    json.WriteString("fileName", Path.GetFileName(file.File.FullPath));
                    json.WriteString("filePath", file.File.FullPath);
                    json.WriteString("format", file.Format.ToString().ToUpperInvariant());
                    json.WriteEndObject();
                    JsonReportWriter.WriteProjectRules(json, file.ProjectRules);
                    if (!file.IsExcluded)
                    {
                        json.WriteStartObject("error");
                        json.WriteString("kind", FolderReportFormats.FailureKind(file));
                        json.WriteString("message", file.FailureMessage ?? string.Empty);
                        json.WriteEndObject();
                    }
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n";
    }

    private static void WriteNetwork(Utf8JsonWriter json, FolderNetwork network)
    {
        json.WriteStartObject();
        json.WriteNumber("netNumber", network.NetNumber);
        json.WriteStartArray("devices");
        foreach (NetworkDevice node in network.Nodes)
        {
            json.WriteStartObject();
            json.WriteString("path", node.File.RelativePath);
            json.WriteNumber("nodeId", node.NodeId);
            if (node.BitRate is { } rate)
            {
                json.WriteNumber("bitRate", rate);
            }

            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteStartArray("conflicts");
        foreach (NetworkConflict conflict in network.Conflicts)
        {
            json.WriteStartObject();
            json.WriteString("kind", conflict.Kind switch { NetworkConflictKind.NodeId => "nodeId", NetworkConflictKind.BitRate => "bitRate", NetworkConflictKind.Variants => "variants", _ => "canId" });
            json.WriteString("value", conflict.Number);
            json.WriteStartArray("places");
            foreach (NetworkPlace place in conflict.Places)
            {
                json.WriteStartObject();
                json.WriteString("path", place.Node.File.RelativePath);
                JsonReportWriter.WriteNullable(json, "location", place.Detail(conflict.Kind));
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }
}

/// <summary>
/// Writes a <see cref="FolderReport"/> as one SARIF 2.1.0 run. Results point to the individual
/// files by URIs relative to the folder, which the run names in <c>originalUriBaseIds</c>.
/// </summary>
public static class FolderSarifReportWriter
{
    /// <summary>The symbolic name of the scanned folder in <c>originalUriBaseIds</c> and <c>uriBaseId</c>.</summary>
    public const string BaseId = "SCANROOT";

    /// <summary>The rule id of a file that is not a valid device description.</summary>
    public const string MalformedRuleId = "FOLDER-MALFORMED";

    /// <summary>The rule id of a file that could not be read.</summary>
    public const string UnreadableRuleId = "FOLDER-UNREADABLE";

    /// <summary>The rule id of a node-ID that several devices of a network use.</summary>
    public const string NodeIdRuleId = "NETWORK-NODE-ID";

    /// <summary>The rule id of a CAN-ID that several devices of a network send with.</summary>
    public const string CanIdRuleId = "NETWORK-CAN-ID";

    /// <summary>
    /// The URI of the folder for <c>originalUriBaseIds</c>: a file URI that ends with a slash, every
    /// part percent-encoded as UTF-8. <see langword="null"/> when the path cannot be written as one.
    /// </summary>
    public static string? BaseUri(string folderPath)
    {
        ArgumentNullException.ThrowIfNull(folderPath);

        string withSeparator = Path.EndsInDirectorySeparator(folderPath) ? folderPath : folderPath + Path.DirectorySeparatorChar;
        return Path.IsPathRooted(withSeparator) && Uri.TryCreate(withSeparator, UriKind.Absolute, out Uri? uri) && uri.IsFile
            ? uri.AbsoluteUri
            : null;
    }

    /// <summary>
    /// The URI of a file relative to the folder: the segments of <paramref name="relativePath"/>
    /// (separated by <c>/</c>), each percent-encoded as UTF-8, so that spaces, <c>#</c>, <c>%</c> and
    /// non-ASCII letters survive.
    /// </summary>
    public static string RelativeUri(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);

        return string.Join('/', relativePath.Split('/').Select(Uri.EscapeDataString));
    }

    /// <summary>Renders the report. The text uses <c>\n</c> line endings and ends with one.</summary>
    public static string Write(FolderReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        string? baseUri = BaseUri(report.FolderPath);
        string? baseId = baseUri is null ? null : BaseId;
        IReadOnlyList<ReportFinding> findings = [.. report.Files.Where(f => f.Report is not null).SelectMany(f => f.Report!.Findings)];
        FolderFileResult[] failed = [.. report.Files.Where(f => f.Report is null && !f.IsExcluded)];
        List<string> ruleIds = SarifReportWriter.RuleIdsOf(findings);
        NetworkConflict[] conflicts = [.. report.Networks.SelectMany(n => n.Conflicts)];
        Dictionary<string, int> indexes = report.Files.Select((f, i) => (f.File.RelativePath, Index: i)).ToDictionary(f => f.RelativePath, f => f.Index, StringComparer.Ordinal);
        string[] folderRules = [.. failed.Select(FailureRuleId).Concat(conflicts.Select(ConflictRuleId)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer, JsonReportWriter.Options))
        {
            json.WriteStartObject();
            json.WriteString("$schema", SarifReportWriter.SchemaUri);
            json.WriteString("version", "2.1.0");
            json.WriteStartArray("runs");
            json.WriteStartObject();

            SarifReportWriter.WriteDriver(json, report.ToolName, report.ToolVersion, ruleIds, findings, w => WriteFolderRules(w, folderRules));

            if (baseUri is not null)
            {
                json.WriteStartObject("originalUriBaseIds");
                json.WriteStartObject(BaseId);
                json.WriteString("uri", baseUri);
                json.WriteEndObject();
                json.WriteEndObject();
            }

            json.WriteStartArray("artifacts");
            foreach (FolderFileResult file in report.Files)
            {
                json.WriteStartObject();
                json.WriteStartObject("location");
                json.WriteString("uri", ArtifactUri(file, baseUri));
                if (baseId is not null)
                {
                    json.WriteString("uriBaseId", baseId);
                }

                json.WriteEndObject();
                json.WriteStartObject("properties");
                json.WriteString("format", file.Format.ToString().ToUpperInvariant());
                if (file.Report?.ProfileName is { } profile)
                {
                    json.WriteString("deviceProfile", profile);
                }

                if (file.IsExcluded)
                {
                    json.WriteBoolean("excludedByProjectConfiguration", true);
                }

                json.WriteEndObject();
                json.WriteEndObject();
            }

            json.WriteEndArray();

            json.WriteStartArray("invocations");
            json.WriteStartObject();
            json.WriteBoolean("executionSuccessful", report.IsComplete);
            json.WriteString("endTimeUtc", report.GeneratedAtText);
            json.WriteEndObject();
            json.WriteEndArray();

            json.WriteStartArray("results");
            for (int index = 0; index < report.Files.Count; index++)
            {
                FolderFileResult file = report.Files[index];
                var artifact = new SarifReportWriter.ArtifactReference(ArtifactUri(file, baseUri), baseId, index);
                if (file.Report is { } single)
                {
                    foreach (ReportFinding finding in single.Findings)
                    {
                        SarifReportWriter.WriteResult(json, finding, artifact, ruleIds.IndexOf(SarifReportWriter.RuleId(finding)));
                    }
                }
                else if (!file.IsExcluded)
                {
                    WriteFailureResult(json, file, artifact, ruleIds.Count + Array.IndexOf(folderRules, FailureRuleId(file)));
                }
            }

            foreach (NetworkConflict conflict in conflicts)
            {
                WriteConflictResults(json, conflict, report, indexes, baseUri, baseId, ruleIds.Count + Array.IndexOf(folderRules, ConflictRuleId(conflict)));
            }

            json.WriteEndArray();

            json.WriteStartObject("properties");
            json.WriteBoolean("scanComplete", report.IsComplete);
            json.WriteNumber("skippedFolders", report.SkippedFolders);
            json.WriteNumber("excludedFiles", report.Totals.ExcludedFiles);
            json.WriteStartArray("projectConfigurations");
            foreach (ProjectConfigurationUse use in report.ConfigurationFiles)
            {
                json.WriteStartObject();
                json.WriteString("path", use.Path);
                json.WriteString("status", ProjectRulesText.StatusName(use.Status));
                if (use.Error is { } error)
                {
                    json.WriteString("error", error);
                }

                json.WriteNumber("files", use.Files);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();

            json.WriteEndObject();
            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n";
    }

    // Relative to the base when there is one; otherwise the file's own URI, which every consumer can resolve.
    private static string ArtifactUri(FolderFileResult file, string? baseUri)
        => baseUri is not null
            ? RelativeUri(file.File.RelativePath)
            : Uri.TryCreate(file.File.FullPath, UriKind.Absolute, out Uri? uri) && uri.IsFile ? uri.AbsoluteUri : RelativeUri(file.File.RelativePath);

    private static string FailureRuleId(FolderFileResult file)
        => file.Failure == DeviceDocumentError.Malformed ? MalformedRuleId : UnreadableRuleId;

    // Every file has a result of its own, so a few names are enough.
    private static string OtherFiles(NetworkConflict conflict, NetworkPlace place)
    {
        const int Named = 5;
        int more = conflict.Places.Count - 1 - Named;
        string names = string.Join(", ", conflict.Places.Where(p => p != place).Take(Named).Select(p => p.Node.File.RelativePath));
        return more > 0 ? string.Create(CultureInfo.InvariantCulture, $"{names} and {FolderReportFormats.Plural(more, "more file")}") : names;
    }

    private static string ConflictRuleId(NetworkConflict conflict)
        => conflict.Kind switch
        {
            NetworkConflictKind.NodeId => NodeIdRuleId,
            NetworkConflictKind.BitRate => "NETWORK-BIT-RATE",
            NetworkConflictKind.Variants => "NETWORK-VARIANTS",
            _ => CanIdRuleId,
        };

    // One result for each file, so that every file of a conflict is marked.
    private static void WriteConflictResults(Utf8JsonWriter json, NetworkConflict conflict, FolderReport report, Dictionary<string, int> indexes, string? baseUri, string? baseId, int ruleIndex)
    {
        foreach (NetworkPlace place in conflict.Places)
        {
            int index = indexes[place.Node.File.RelativePath];
            json.WriteStartObject();
            json.WriteString("ruleId", ConflictRuleId(conflict));
            json.WriteNumber("ruleIndex", ruleIndex);
            json.WriteString("level", "error");
            json.WriteStartObject("message");
            string difference = place.Difference is { } own ? $" ({own})" : string.Empty;
            json.WriteString("text", $"{FolderReportFormats.ConflictText(conflict)}{difference}; also in {OtherFiles(conflict, place)}");
            json.WriteEndObject();
            json.WriteStartArray("locations");
            json.WriteStartObject();
            json.WriteStartObject("physicalLocation");
            SarifReportWriter.WriteArtifactLocation(json, new SarifReportWriter.ArtifactReference(ArtifactUri(report.Files[index], baseUri), baseId, index));
            json.WriteEndObject();
            if (place.Sent is { } sent)
            {
                json.WriteStartArray("logicalLocations");
                json.WriteStartObject();
                json.WriteString("fullyQualifiedName", sent.Location);
                json.WriteEndObject();
                json.WriteEndArray();
            }

            json.WriteEndObject();
            json.WriteEndArray();
            json.WriteEndObject();
        }
    }

    private static void WriteFolderRules(Utf8JsonWriter json, IEnumerable<string> ids)
    {
        foreach (string id in ids)
        {
            json.WriteStartObject();
            json.WriteString("id", id);
            json.WriteStartObject("shortDescription");
            json.WriteString("text", id switch
            {
                MalformedRuleId => "The file is not a valid device description",
                UnreadableRuleId => "The file could not be read",
                "NETWORK-BIT-RATE" => "Devices of a network specify different bit rates",
                "NETWORK-VARIANTS" => "A DCF and an XDC of one device contradict each other",
                NodeIdRuleId => "Several devices of a network use the same node-ID",
                _ => "Several devices of a network send with the same CAN-ID",
            });
            json.WriteEndObject();
            json.WriteEndObject();
        }
    }

    private static void WriteFailureResult(Utf8JsonWriter json, FolderFileResult file, SarifReportWriter.ArtifactReference artifact, int ruleIndex)
    {
        json.WriteStartObject();
        json.WriteString("ruleId", FailureRuleId(file));
        json.WriteNumber("ruleIndex", ruleIndex);
        json.WriteString("level", "error");
        json.WriteStartObject("message");
        json.WriteString("text", file.FailureMessage ?? string.Empty);
        json.WriteEndObject();
        json.WriteStartArray("locations");
        json.WriteStartObject();
        json.WriteStartObject("physicalLocation");
        SarifReportWriter.WriteArtifactLocation(json, artifact);
        json.WriteEndObject();
        json.WriteEndObject();
        json.WriteEndArray();
        json.WriteEndObject();
    }
}

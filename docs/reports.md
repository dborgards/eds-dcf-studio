# Reports

*Export report* writes the findings of the document in front to a file. The file format follows the
extension the user chooses:

| Extension | Format | For |
| --- | --- | --- |
| `.html` | One self-contained page: inline style, no script, nothing loaded from elsewhere; light and dark; prints black on white | people |
| `.md` | Markdown: heading, facts, summary, one table | people, bug trackers, pull requests |
| `.sarif` | [SARIF 2.1.0](https://docs.oasis-open.org/sarif/sarif/v2.1.0/sarif-v2.1.0.html) | code-scanning pipelines |
| `.json` | The application's own shape, below | scripts |

What all four have in common:

- **All findings** of the document are in the report, whatever the problems panel's filter shows.
- **English, not localized.** A report is an artefact for pipelines and bug trackers; the messages
  of EdsDcfNet are English, and a report must read the same on every machine. Only the dialog and
  the status line follow the interface language.
- **UTF-8 without a byte order mark, `\n` line endings**, and a final line feed.
- The **time** is UTC, ISO 8601 (`2026-12-21T09:30:15Z`). The writers take it from the report
  model, they do not read the clock, so a report is reproducible.
- A report is never written over an open device description.

The code is in `EdsDcfStudio.Core/Reports`: `ValidationReport` and `ReportFinding` are the model,
`ReportFormats.Render(report, format)` picks the writer.

## What the model holds

| Fact | Meaning |
| --- | --- |
| file name, full path | The path is absent for a new document that has no file yet |
| format | `EDS`, `DCF`, `XDD` or `XDC` |
| device profile | The profile the file declares (`CiA 401`), whether EdsDcfNet has rules for it, and whether the profile check ran |
| checks | `model validation` always; `text validation` for EDS and DCF; `device profile` and `reader diagnostics` when the options are on (EDS and DCF only) |
| tool, version, time | `EdsDcf Studio`, the application's version, when the report was made |
| findings | Severity, rule code (may be empty), message, location, line (may be absent), origin, rule title and reference |

A finding's **location** is the object's address (`0x1018`, `0x1018:01`) when it belongs to an
object, otherwise the path in the model or `[Section] key`. Its **origin** is `model` (the model
validation), `text` (the base rules of the raw-text validator), `profile` (the `PRFnnn` rules) or
`reader` (a diagnostic of the EdsDcfNet reader). Rule title and reference come from EdsDcfNet's
rule catalogue and are absent for a code the catalogue does not know.

## JSON

`JsonReportWriter`, `schemaVersion` 1. Property names are camelCase and stable; the version changes
when one is removed or changes its meaning, not when one is added. `null` marks a fact that is
not there.

```json
{
  "schemaVersion": 1,
  "tool": { "name": "EdsDcf Studio", "version": "0.4.0" },
  "generatedAt": "2026-12-21T09:30:15Z",
  "document": { "fileName": "node.dcf", "filePath": "/home/me/node.dcf", "format": "DCF" },
  "profile": { "declared": 401, "name": "CiA 401", "hasRules": true, "checked": true },
  "checks": { "model": true, "text": true, "profile": true, "readerDiagnostics": false },
  "summary": { "errors": 1, "warnings": 1, "total": 2 },
  "findings": [
    {
      "severity": "error",
      "code": "OBJ005",
      "message": "…",
      "location": "0x1018",
      "line": 42,
      "origin": "text",
      "ruleTitle": "…",
      "specReference": "CiA 306-1 …"
    }
  ]
}
```

| Property | Type | Notes |
| --- | --- | --- |
| `profile.declared` | number or null | The lower 16 bits of the device type (object 1000h): `401` for CiA 401; null for none |
| `profile.hasRules` | bool | EdsDcfNet has a rule set for the declared profile |
| `profile.checked` | bool | The profile check ran and there were rules for the profile |
| `checks.*` | bool | Which checks ran; `model` is always true |
| `findings[].severity` | `"error"` or `"warning"` | |
| `findings[].code` | string or null | |
| `findings[].location` | string | May be empty |
| `findings[].line` | number or null | 1-based, in the file's text |
| `findings[].origin` | `"model"`, `"text"`, `"profile"`, `"reader"` | |
| `findings[].ruleTitle`, `specReference` | string or null | From the rule catalogue |

Findings are ordered as in the problems panel: errors first, then by location.

## SARIF

`SarifReportWriter` writes a SARIF 2.1.0 log with one run, written with `Utf8JsonWriter` (no
reflection).

| SARIF | From |
| --- | --- |
| `$schema` | the OASIS schema of 2.1.0 (errata 01) |
| `runs[0].tool.driver` | `name`, `version`, `informationUri` (the project's repository) |
| `driver.rules[]` | one entry for each rule that occurs, in order of first appearance: `id` = rule code; `shortDescription.text` = the rule's title; `help.text` and `properties.specReference` = the reference (`CiA 306-1 …`); `helpUri` when the rule has one |
| `results[].ruleId`, `ruleIndex` | the finding's code, and the index of its rule in `driver.rules` |
| `results[].level` | `error` for an error, `warning` for a warning. `note` is not used: the application knows no lesser severity |
| `results[].message.text` | the finding's message |
| `results[].locations[0].physicalLocation.artifactLocation` | `uri` and `index` 0 (into `artifacts`) |
| `…physicalLocation.region.startLine` | the line, when the finding has one; otherwise there is no `region` |
| `…locations[0].logicalLocations[0].fullyQualifiedName` | the finding's location text (`0x1018:01`), when not empty |
| `results[].properties.origin` | `model`, `text`, `profile` or `reader` |
| `artifacts[0].location.uri` | the same URI |
| `invocations[0]` | `executionSuccessful: true` and `endTimeUtc` = the report's time |
| `properties` of the run | `format` and, when declared, `deviceProfile` |

**The URI.** A document with a file gets the file URI of its full path, escaped by .NET's `Uri`:
`/home/me/Meine Geräte/node #1.dcf` becomes `file:///home/me/Meine%20Ger%C3%A4te/node%20%231.dcf`
(UTF-8, percent-encoded; `#` and `%` too), on Windows `file:///C:/…`. A document that has no file
yet gets its name as a relative reference, escaped the same way. A pipeline that wants paths
relative to the repository can rewrite the URI; the application does not know the repository.

**Findings without a code** get one placeholder rule for each origin, so that they stay groupable and
the ids are the same from run to run: `NOCODE-MODEL`, `NOCODE-TEXT`, `NOCODE-PROFILE`,
`NOCODE-READER`. Their rule has the short description "Finding without a rule code (…)". A code the
rule catalogue does not know (the reader's `INVALID_NODE_ID` and the like) still becomes a rule,
with its `id` only.

## Markdown and HTML

Both show the same: heading, the facts (file, format, device profile, checks, tool, time), a
summary line (`2 errors, 1 warning.`, or `No findings.`) and a table with severity, rule (code and
title), location, line, message and reference. Everything that comes from the file is made safe:
in Markdown `\`, `` ` ``, `*`, `_` and `|` are escaped, `&`, `<` and `>` become entities and line
breaks become `<br>` so that a cell stays on one line; in HTML every text is encoded with
`WebUtility.HtmlEncode`. The HTML declares a Content-Security-Policy that allows inline style and
nothing else.

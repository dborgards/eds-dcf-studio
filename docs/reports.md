# Reports

For the device archive, CAN-ID table and Supplier Acceptance Report, see
[Device analysis and supplier review](decisions/0052-device-analysis.md).
The archive and both review reports distinguish reader repairs in the last
saved source from validation findings on the current model.

*Export report* writes the findings of the document in front to a file. The file format follows the
extension the user chooses:

| Extension | Format | For |
| --- | --- | --- |
| `.html` | One self-contained page: inline style, no script, nothing loaded from elsewhere; light and dark; prints black on white | people |
| `.md` | Markdown: heading, facts, summary, one table | people, bug trackers, pull requests |
| `.pdf` | A4 pages with the content of the Markdown, searchable; see [PDF](#pdf) | people, to print and to pass on |
| `.sarif` | [SARIF 2.1.0](https://docs.oasis-open.org/sarif/sarif/v2.1.0/sarif-v2.1.0.html) | code-scanning pipelines |
| `.json` | The application's own shape, below | scripts |

What all of them have in common:

- **All findings** of the document are in the report, whatever the problems panel's filter shows.
- **English, not localized.** A report is an artefact for pipelines and bug trackers; the messages
  of EdsDcfNet are English, and a report must read the same on every machine. Only the dialog and
  the status line follow the interface language.
- **UTF-8 without a byte order mark, `\n` line endings**, and a final line feed, in the text formats.
- The **time** is UTC, ISO 8601 (`2026-12-21T09:30:15Z`). The writers take it from the report
  model, they do not read the clock, so a report is reproducible.
- A report is never written over an open device description.
- Text that is typed but not applied yet is applied before the export. When it is invalid, nothing is exported and the
  field says why.

The code is in `EdsDcfStudio.Core/Reports`: `ValidationReport` and `ReportFinding` are the model,
`ReportFormats.Render(report, format)` picks the writer of a text format.

## What the model holds

| Fact | Meaning |
| --- | --- |
| file name, full path | The path is absent for a new document that has no file yet |
| draft | Whether the document has changes that are not in its file, or has no file: the findings are then not those of the file. HTML, Markdown and PDF say it as *State*, right below the file, and only then |
| format | `EDS`, `DCF`, `XDD` or `XDC` |
| device profile | The profile the file declares (`CiA 401`), whether EdsDcfNet has rules for it, and whether the profile check ran |
| checks | `model validation` always; `text validation` for EDS and DCF; `CAN-IDs` for XDD and XDC, where it is not part of the text validation; `device profile` when the option is on; `reader diagnostics` when the option is on (EDS and DCF only); `EDS (device.eds)` or `XDD (device.xdd)` when a DCF or XDC was checked against the file it is based on |
| project configuration | The `edsdcf-check.json` that judged the file: its path, whether it was applied or found invalid (and why), whether it excludes the file, and the rules it changes for this file. Absent when none was found ([rule configuration](#project-configuration)) |
| tool, version, time | `EdsDcf Studio`, the application's version, when the report was made |
| findings | Severity, rule code (may be empty), message, location, line (may be absent), origin, rule title and reference |

A finding's **location** is the object's address (`0x1018`, `0x1018:01`) when it belongs to an
object, otherwise the path in the model or `[Section] key`. Its **origin** is `model` (the model
validation), `text` (the base rules of the raw-text validator), `profile` (the `PRFnnn` rules),
`reader` (a diagnostic of the EdsDcfNet reader) or `datasheet` (the check of a DCF against its EDS or an XDC against its XDD, the
`REFnnn` rules of [ADR 0036](decisions/0036-dcf-checked-against-its-eds.md)). Rule title and reference
come from EdsDcfNet's rule catalogue and are absent for a code
the catalogue does not know.

## JSON

`JsonReportWriter`, `schemaVersion` 1. Property names are camelCase and stable; the version changes
when one is removed or changes its meaning, not when one is added. `null` marks a fact that is
not there.

```json
{
  "schemaVersion": 1,
  "tool": { "name": "EdsDcf Studio", "version": "0.4.0" },
  "generatedAt": "2026-12-21T09:30:15Z",
  "document": { "fileName": "node.dcf", "filePath": "/home/me/node.dcf", "format": "DCF", "unsavedChanges": false },
  "profile": { "declared": 401, "name": "CiA 401", "hasRules": true, "checked": true },
  "checks": { "model": true, "text": true, "canIds": true, "profile": true, "readerDiagnostics": false, "dataSheet": true },
  "dataSheetPath": "/home/me/device.eds",
  "projectConfiguration": {
    "status": "applied",
    "path": "/home/me/edsdcf-check.json",
    "error": null,
    "excludesFile": false,
    "ruleChanges": [ { "code": "MND002", "severity": "none" } ]
  },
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
| `document.unsavedChanges` | bool | The findings are those of the document as edited, not of the file; always true without a file, always false in a folder report |
| `profile.declared` | number or null | The lower 16 bits of the device type (object 1000h): `401` for CiA 401; null for none |
| `profile.hasRules` | bool | EdsDcfNet has a rule set for the declared profile |
| `profile.checked` | bool | The profile check ran and there were rules for the profile |
| `checks.*` | bool | Which checks ran; `model` is always true; `canIds`: the CAN-IDs were checked, which for EDS and DCF is part of `text`; `dataSheet`: a DCF was checked against its EDS, or an XDC against its XDD |
| `dataSheetPath` | string or null | The full path of that EDS or XDD; null when there was no such check |
| `projectConfiguration.status` | `"none"`, `"applied"` or `"invalid"` | `none`: no configuration found (`path` and `error` are null); `invalid`: found but not usable, the file was checked without it |
| `projectConfiguration.path` | string or null | The full path of the configuration file |
| `projectConfiguration.error` | string or null | For `invalid`: the reason, in the library's or the system's English |
| `projectConfiguration.excludesFile` | bool | The configuration excludes this file (`edsdcf-check` would not check it) |
| `projectConfiguration.ruleChanges[]` | `{ code, severity }` | The rules it turns off (`"none"`) or sets to `"error"` or `"warning"` for this file, ordered by code |
| `findings[].severity` | `"error"` or `"warning"` | |
| `findings[].code` | string or null | |
| `findings[].location` | string | May be empty |
| `findings[].line` | number or null | 1-based, in the file's text |
| `findings[].origin` | `"model"`, `"text"`, `"profile"`, `"reader"`, `"datasheet"` | |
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
| `results[].properties.origin` | `model`, `text`, `profile`, `reader` or `datasheet` |
| `artifacts[0].location.uri` | the same URI |
| `invocations[0]` | `executionSuccessful: true` and `endTimeUtc` = the report's time |
| `properties` of the run | `format`, `unsavedChanges`, when declared `deviceProfile`, when a DCF or XDC was checked against its EDS or XDD `dataSheetPath`, and when a configuration was found `projectConfiguration`: `path`, `status` (`applied` or `invalid`), `error` (invalid only), `excludesFile`, and `ruleChanges` as an object of rule code to `none`, `error` or `warning` |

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

Both show the same: heading, the facts (file, format, device profile, checks, the project configuration and its rule changes when one was found, tool, time), a
summary line (`2 errors, 1 warning.`, or `No findings.`) and a table with severity, rule (code and
title), location, line, message and reference. Everything that comes from the file is made safe:
in Markdown `\`, `` ` ``, `*`, `_`, `|` and the `]` of a link are escaped, `&`, `<` and `>` become entities and line
breaks become `<br>` so that a cell stays on one line; in HTML every text is encoded with
`WebUtility.HtmlEncode`. The HTML declares a Content-Security-Policy that allows inline style and
nothing else.

## PDF

Every report for people can be written as PDF: the validation and folder reports, comparison,
conversion, migration, PDO tables, safety parameters, object dictionary and the target matrix
([ADR 0048](decisions/0048-pdf-for-every-report.md)). It says what the Markdown says: `Document(report)`
of each format class gives a `ReportDocument` of facts, headings, texts and tables, and the application
sets it on A4 landscape pages. A table repeats its heads on every page, a row stays together unless it
is longer than a page, and long texts break inside their column. Characters the font lacks come from
another installed font.

## Folder reports

*Validate folder* (see [the design](design/README.md)) can write its summary as **one file for the
whole folder**, in the same formats and with the same rules: the file extension chooses the
format, everything is English, UTF-8 without a byte order mark, `\n` line endings, a final line feed,
UTC time from the report model. The model is `FolderReport` (folder, checks, time, whether the scan
was complete, skipped folders, one `FolderFileResult` per file) in `EdsDcfStudio.Core/Folders`;
`FolderReportFormats.Render(report, format)` picks the writer. The writers reuse the building
blocks of the single-file ones (the findings table, the per-file JSON parts, the SARIF rule and
result writers).

What a folder report holds:

- **Every file the scan reached**, in ordinal order of the path relative to the folder (`/` as the
  separator on every platform), whatever filter the page shows. A scan that was cancelled says so
  (`complete: false`) and holds the files reached by then.
- For each file what a single report says — findings, device profile, checks — because each file was
  checked exactly like an opened document with the options of the run. The `checks` of the folder
  are those of EDS and DCF files; XDD and XDC files get the model validation, the rules about CAN-IDs, the
  device profile and the check against the XDD.
- A file that cannot be read (malformed, I/O error) as an entry of its own with the reason, in
  every format. It counts as *unreadable* in the totals, not as an error.
- A file the project configuration **excludes** as an entry of its own (state *Excluded*): it is
  neither opened nor checked, like `edsdcf-check` does it, and it is counted in `files` and in
  `excludedFiles`, not as an error and not as unreadable.
- The **configuration files** that judged the files, each with the number of files it covered;
  different files of one scan can have different ones (the nearest wins for each file). One that
  was found invalid is named with the reason; the files below it were checked without it.
- The **networks** among the files ([ADR 0045](decisions/0045-devices-of-a-folder-as-a-network.md)): which
  configurations were compared with each other, and the node-IDs and CAN-IDs that several of them use. A
  conflict belongs to no single file. It is not among the errors and warnings and not in the state of a file; the
  summary counts the conflicts by themselves.
- The target is never an open document and never one of the device files the scan read.

**Markdown and HTML** show the facts (folder, checks, tool, time, skipped folders, "cancelled" when
it was), a summary line (`5 files: 1 with errors, 1 with warnings only, 1 clean, 2 unreadable. 3
errors, 4 warnings.`; `, 1 excluded` follows the unreadable count when files were excluded, ` 1 network conflict.` the whole line when there are any), one
"Project configuration" fact for each configuration file that was used, a table with one row per file (file, format, device profile, errors,
warnings, state) and then one section for every file that has findings or could not be read, with
the findings table of the single report. Between the two, *Devices in the same network* lists the
networks and a table of their conflicts; it is missing when no two configurations belong together. Clean files appear in the table only. File names and
messages are escaped as in the single report.

### Folder JSON

`FolderJsonReportWriter`, `schemaVersion` 1, `kind` `"folder"`. A file's entry reuses the per-file
shape above (`document`, `profile`, `checks`, `summary`, `findings`) next to its path and status.

```json
{
  "schemaVersion": 1,
  "kind": "folder",
  "tool": { "name": "EdsDcf Studio", "version": "0.4.0" },
  "generatedAt": "2026-12-21T09:30:15Z",
  "folder": { "path": "/home/me/devices", "complete": true, "skippedFolders": 0 },
  "checks": { "model": true, "text": true, "canIds": true, "profile": true, "readerDiagnostics": false },
  "summary": {
    "files": 5, "filesWithErrors": 1, "filesWithWarningsOnly": 1, "cleanFiles": 1,
    "unreadableFiles": 2, "excludedFiles": 0, "errors": 3, "warnings": 4, "networkConflicts": 1
  },
  "projectConfigurations": [
    { "path": "/home/me/devices/edsdcf-check.json", "status": "applied", "error": null, "files": 5 }
  ],
  "networks": [
    {
      "netNumber": 1,
      "devices": [ { "path": "sub dir/node.dcf", "nodeId": 1 }, { "path": "sub dir/pump.dcf", "nodeId": 2 } ],
      "conflicts": [
        {
          "kind": "canId",
          "value": "0x205",
          "places": [ { "path": "sub dir/node.dcf", "location": "0x1800:01" }, { "path": "sub dir/pump.dcf", "location": "0x1801:01" } ]
        }
      ]
    }
  ],
  "files": [
    {
      "path": "sub dir/node.dcf",
      "status": "errors",
      "document": { "fileName": "node.dcf", "filePath": "/home/me/devices/sub dir/node.dcf", "format": "DCF" },
      "profile": { "declared": 401, "name": "CiA 401", "hasRules": true, "checked": true },
      "checks": { "model": true, "text": true, "canIds": true, "profile": true, "readerDiagnostics": false },
      "summary": { "errors": 1, "warnings": 1, "total": 2 },
      "findings": [ { "severity": "error", "code": "OBJ005", "message": "…", "location": "0x1018", "line": 42, "origin": "text", "ruleTitle": "…", "specReference": "…" } ]
    },
    {
      "path": "broken.xdd",
      "status": "unreadable",
      "document": { "fileName": "broken.xdd", "filePath": "/home/me/devices/broken.xdd", "format": "XDD" },
      "error": { "kind": "malformed", "message": "…" }
    }
  ]
}
```

| Property | Type | Notes |
| --- | --- | --- |
| `folder.path` | string | The full path of the scanned folder |
| `folder.complete` | bool | `false` when the scan was cancelled |
| `folder.skippedFolders` | number | Subfolders that were not entered: links (never followed) and folders that may not be read |
| `checks.*` | bool | What ran on EDS and DCF files; `profile`, `readerDiagnostics` and `dataSheet` follow the options of the run |
| `summary.*` | number | `files` = `filesWithErrors` + `filesWithWarningsOnly` + `cleanFiles` + `unreadableFiles` + `excludedFiles`; `errors` and `warnings` add up the findings of the files that were read; `networkConflicts` counts the conflicts between files, which are in none of the other numbers |
| `projectConfigurations[]` | `{ path, status, error, files }` | The configuration files that judged files of the scan, ordered by path; `status` is `"applied"` or `"invalid"`, `files` the number of files it covered |
| `networks[]` | `{ netNumber, devices, conflicts }` | The configurations taken for one network, two or more or one whose DCF and XDC contradict each other, whatever subfolders they are in; `netNumber` is 0 when the files state none |
| `networks[].conflicts[]` | `{ kind, value, places }` | `kind` is `"nodeId"` (`value` decimal) or `"canId"` (`value` hexadecimal) or `"bitRate"` (distinct kbit/s values, per-file rates in `location`) or `"variants"` (a DCF and an XDC of one device that contradict each other: `value` is the node-ID, `location` what that file says and at least one of the others does not); each place has the `path` of the file and the `location` of the COB-ID, `null` for a node-ID |
| `files[].path` | string | Relative to the folder, `/` separated, ordinal order |
| `files[].status` | `"clean"`, `"warnings"`, `"errors"`, `"unreadable"`, `"excluded"` | |
| `files[]` (read) | | `document`, `profile`, `checks`, `summary`, `findings` as in the single-file shape |
| `files[]` (excluded) | | `document` and `projectConfiguration` (as in the single-file shape, with `excludesFile: true`); no `error`, no findings |
| `files[].error` | object | Only for `"unreadable"`: `kind` is `"malformed"` or `"unreadable"` (I/O), `message` the reason in the library's or the system's English |

### Folder SARIF

`FolderSarifReportWriter` writes **one run** for the whole folder.

| SARIF | From |
| --- | --- |
| `runs[0].originalUriBaseIds.SCANROOT.uri` | The folder as a file URI that ends with a slash (`file:///home/me/my%20devices/`); omitted when the path cannot be written as one |
| `runs[0].artifacts[i]` | One for each file, in the order of the report: `location.uri` is the path relative to the folder with `location.uriBaseId` `SCANROOT`; `properties.format` and, when declared, `properties.deviceProfile` |
| `results[].locations[0].physicalLocation.artifactLocation` | The same relative `uri`, `uriBaseId` `SCANROOT`, and `index` into `artifacts` |
| `results[]` of a finding | As in the single-file mapping: `ruleId`, `ruleIndex`, `level`, `message`, `region.startLine`, `logicalLocations`, `properties.origin` |
| `results[]` of an unreadable file | `ruleId` `FOLDER-MALFORMED` (not a valid device description) or `FOLDER-UNREADABLE` (I/O error), level `error`, the reason as the message, no region. Such rules come after the rules of the findings in `driver.rules` |
| `results[]` of a conflict in a network | `ruleId` `NETWORK-NODE-ID`, `NETWORK-CAN-ID`, `NETWORK-BIT-RATE` or `NETWORK-VARIANTS`, level `error`, one result for each file that takes part; the message names up to five of the others |
| `invocations[0].executionSuccessful` | `false` when the scan was cancelled |
| `artifacts[i].properties` of an excluded file | `excludedByProjectConfiguration: true`; the file has no result |
| `properties` of the run | `scanComplete`, `skippedFolders`, `excludedFiles` and `projectConfigurations`: an array of `path`, `status` (`applied` or `invalid`), `error` (invalid only) and `files` |

**The URIs.** Each segment of the relative path is percent-encoded as UTF-8 and the segments are
joined with `/`: `sub dir/nöde #1.dcf` becomes `sub%20dir/n%C3%B6de%20%231.dcf` (a space, `#`, `%`,
`+`, `&` and every non-ASCII letter are encoded). A consumer resolves a result's URI against
`originalUriBaseIds.SCANROOT`. Rules without a code are grouped as `NOCODE-…` exactly as in the
single-file mapping.

## Comparison reports

The comparison ([ADR 0023](decisions/0023-comparison-by-meaning.md)) can write what it shows as
**HTML, Markdown or PDF**, with the same rules as above: the file extension chooses the format,
everything is English, UTF-8 without a byte order mark, `\n` line endings, UTC time from the report
model. There is no SARIF or JSON: a difference is not a finding. The model is `ComparisonReport`;
`ComparisonReportFormats.Render(report, format)` picks the writer.

- The facts name both files with path and format. A document that was compared with changes that are
  not in its file is marked *with unsaved changes*.
- Unlike the validation reports, the report **follows the filter** of the view, because the filter
  is what asks the question ("which values changed?"). *Not shown* names the kinds of difference
  that were left out.
- A pair of two formats carries the same notes as the view: what was not compared, and why.
- One table: difference (*Only left*, *Only right*, *Changed*), index, name, attribute, left, right.
  Every attribute has a row of its own; in Markdown each row repeats its object. `–` stands for a
  value the file does not state.
- When the view rates the compatibility ([ADR 0038](decisions/0038-compatibility-rates-the-comparison.md)),
  the report does too: the verdict with the number of differences of each rating, whatever the filter
  leaves out, the most severe rows first, and two more columns, *Rating* and *Why*. For a build,
  `edsdcf-check compatibility` of EdsDcfNet writes JSON and SARIF.
- With machines added ([ADR 0042](decisions/0042-compatibility-for-machines.md)), a second table has the
  verdict of each configuration, and the rows are rated for the one that is chosen in the view. The table
  also says when a file could not be rated and why, when it is of another vendor or product, and when
  the rating saw unsaved changes.

## Conversion reports

A document that was converted between EDS and XDD or DCF and XDC
([ADR 0022](decisions/0022-conversion-reports-its-losses.md)) can have its differences from the source
written as **HTML, Markdown or PDF**, with the rules of the comparison reports. The model is
`ConversionReport`; `ConversionReportFormats.Render(report, format)` picks the writer.

- The facts name both files with path and format. A source that was converted with changes that are not
  in its file is marked *with unsaved changes*.
- *Result* counts the differences. A table for each kind follows: *Not carried over*, *Changed* and
  *Added*, each with the object and its name, the place as the source format spells it (a section or an
  element path), the entry, and the values in full. *(all of it)* stands for a whole section or element.
- The comments of the source file are counted, not listed.
- The report tells the state at the conversion; later changes to either file are not in it.
- Without differences it says *Everything was carried over.*

## Migration reports

The migration of a DCF or XDC ([ADR 0039](decisions/0039-dcf-migration.md)) can be written as **HTML,
Markdown or PDF**, with the rules of the comparison reports. The model is `MigrationReport`;
`MigrationReportFormats.Render(report, format)` picks the writer.

- The facts name the three files and the file with the rules, and repeat the notes of the view, such as
  a missing old EDS or a bit rate the new version does not support.
- *Result* counts the parameters for each outcome. The tables after it hold the decisions with their
  reason and what was decided, what a rule changed with its note, the signatures of SRDOs that are
  calculated anew and those that cannot be, with the parameters without a usable value, the values that are lost, the new
  parameters, and what was taken over.
- Unlike the comparison report it does **not** follow the filter: it is the record of the whole step. A
  report that is written before everything is decided says *open* for what is missing.
- For several configurations ([ADR 0043](decisions/0043-migration-of-several-configurations.md)) there is an
  overview, `MigrationBatchReport`, in the same formats: one row for each file with its node-ID, its state
  and the sums, then the notes, the decisions, the signatures that cannot be calculated and the lost values of all of them.

## PDO tables

The PDO view can write the mapping of a document for its documentation, as **HTML, Markdown or PDF** and
with the rules of the comparison reports. The model is `PdoReport`; `PdoReportFormats.Render(report,
format)` picks the writer. It holds what the view shows, as two tables:

- **PDOs:** name, the indices of the two parameters, COB-ID as the file writes it (with the plain
  identifier and *switched off*), transmission type with its meaning, the two times in milliseconds,
  and how many bits are mapped or why none are.
- **Mapped objects:** PDO, entry, bits and bytes counted from 0, object, name, data type and access.
  A name of a sub-object follows the one of its object. *gap* is a dummy entry; an object the file
  lacks says so. Entries that sub-index 0 does not count are left out.

Findings are not part of it; they are in the validation report.

## CAN database (DBC)

The PDO view, the export menu and the search write the PDOs of a document as a **DBC file**, with which a
bus analyser shows the values of a trace by name. The model is `DbcFile`
([ADR 0060](decisions/0060-dbc-export.md)):

- **Messages:** every PDO that is switched on and has a CAN identifier that fits its frame and a complete mapping of up to
  64 bits, as `<device>_<node-ID>_TPDO1`. The comment of the file names the others with the reason.
- **Signals:** every mapped object as `<name>_<index>_<sub-index>`, up to 32 characters, with sign or REAL,
  and with factor, offset, unit and value range (`LowLimit`, `HighLimit`) where the file states them. The comment has the full name.
- **Node-ID:** that of the DCF or XDC. For an EDS or XDD the application asks for one.

The folder view writes one file for all configured devices of a network
([ADR 0061](decisions/0061-dbc-of-a-network.md)). A frame that one device sends and others receive is one
message of the sender, and the others are the receivers of its signals. A network with a DCF and an XDC of one
device that contradict each other is not exported until one of them is out of the folder, and one whose files
have other network numbers, node-IDs, bit rates, CAN-IDs or PDO mappings than at the validation not until the folder is validated again.

The file is in Windows-1252, as the tools expect.

"Compare PDOs with DBC file…" (File menu, "Reuse" menu of a document, search) sets the PDOs of a document beside a DBC file that is
there already, by CAN identifier and bits ([ADR 0064](decisions/0064-compare-with-a-dbc-file.md)). A
difference means that the two read a frame in different ways; a note changes no value.

## Safety parameters

The SRDO view can write the safety-relevant parameters of a document for its documentation, as **HTML,
Markdown or PDF** and with the rules of the comparison reports. The model is `SrdoReport`;
`SrdoReportFormats.Render(report, format)` picks the writer. The head says that the report is a static
check of the file and no assessment of functional safety. Below stand:

- **SRDOs:** the indices of the two parameters, direction, both COB-IDs, refresh time or SCT, SRVT, how
  many bits are mapped, the signature stored in 0x13FF, the calculated one, and whether they match.
  Where the file has no node-ID and the COB-IDs depend on it, the result names the node-ID the stored
  signature is right for.
- **Mapped objects:** SRDO, pair, plain or inverted data, bits counted from 0, object, name, data type
  and access.
- **Findings:** what does not fit, as the view says it, and signatures without their SRDO.

A configured value counts before the default. Texts are English, like those of the other reports.

## Object dictionary

"Export object dictionary…" writes every object and sub-object of a document for its documentation,
as **HTML, Markdown, PDF or CSV**. The model is `DictionaryReport`; `DictionaryReportFormats.Render(report,
format)` picks the writer. All objects are in it, whatever search and filter show, and unsaved changes
are, with a note in the facts.

- **HTML, Markdown and PDF** follow the rules of the comparison reports: facts (file, product, vendor,
  order code, identity, node-ID of a DCF), then one table per area of CiA 301. The configured value
  has a column for a DCF or XDC only.
- **CSV** is one table without the facts: index, sub-index (empty for the object itself), name, object
  type, data type, access, default value, configured value, low limit, high limit, PDO mapping. The
  columns are the same for every format. It is comma-separated with CR LF (RFC 4180) and, unlike the
  other reports, starts with a UTF-8 byte-order mark, because spreadsheets take a file without one
  for the character set of the system.
- Values stand as the file writes them, `$NODEID` expressions included. In the CSV, text that a spreadsheet would
  take for a formula (`=`, `+`, `-` or `@` in front, unless it is a number) gets an apostrophe before it.

## Project configuration

The application reads the same `edsdcf-check.json` as the command-line tool `edsdcf-check --config`
([how the rules are configured](../README.md#project-rules-edsdcf-checkjson)), through EdsDcfNet's
`CanOpenValidationConfiguration`, so a report from the application and a CI run judge a file the
same way. The reports say which configuration was in force, because without it a report cannot be
compared with a CI run:

- **Applied:** the path of the file, and the rules it turns off or changes for this file.
- **Found, but invalid or unreadable:** the path and the library's message. The file was checked
  *without* the configuration; a report never suggests that rules were applied which were not.
- **None found:** nothing extra in Markdown, HTML and SARIF; `projectConfiguration.status` is
  `"none"` in JSON.

Severity changes reach only the findings of the raw-text validator that have a rule code (EDS and
DCF). The findings of the model validation have no rule code and XDD and XDC files have no
raw-text pass, so the configuration does not change them.

## Supplier review of data types and ranges

The summary separates structure and syntax from data types and value ranges.
The latter groups OBJ002–OBJ004, VAL rules and model findings on types, limits,
defaults and configured values. A finding keeps its location and severity.
Without text checks, or with a related rule disabled, an empty result is
marked unassessed. A reported error or warning remains visible in either case.

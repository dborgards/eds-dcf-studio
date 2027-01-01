# EdsDcf Studio — Architecture Documentation

Structured after [arc42](https://arc42.org/), version 8. It describes the architecture
**as built** on `main`; statements about the future are marked as such. Version 1.0.0 was the
state after milestone M2, a viewer and validator; version 1.1.0 is the state after milestone M6;
version 1.2.0 adds parts of M7 (accessibility, speed with large files, macOS signature, AppImage);
version 1.3.0 adds the compatibility check, migration, the PDO simulator, SRDOs and checks across
several files (ADR 0034 to 0049);
version 1.4.0 adds named views and one search, the CAN-IDs of a device and of a network, and files opened
for review only (ADR 0051 to 0057);
version 1.5.0 adds the macOS disk image and the variant for the Mac App Store (ADR 0058 and 0059).

| | |
| --- | --- |
| Status | Living document; changed in the pull request that changes the architecture |
| As of | December 2026: milestones M0 to [M6](../ROADMAP.md#m6--create) but for the open points in the roadmap |
| Decisions | [docs/decisions/](../decisions/) — referenced below as ADR *n* |

---

## 1. Introduction and goals

### 1.1 Requirements overview

EdsDcf Studio is a desktop application for CANopen device descriptions: Electronic Data Sheets
(EDS) and Device Configuration Files (DCF) per CiA 306, and their XML counterparts XDD and XDC per
CiA 311. It lets people **view**, **validate**, **edit**, **compare** and **create** these files.

The essential features, in the order they are built ([roadmap](../ROADMAP.md)):

| | Feature | Milestone |
| --- | --- | --- |
| F1 | Open all four formats; show the object dictionary, device information and commissioning data | M0 ✔ |
| F1a | Create a new device from a device specification (CiA 301 and device profiles) and save it | M0 ✔ (templates), M6 ✔ (guided) |
| F2 | Validate against CiA 306 / 311 / 301 rules and explain the findings; export a report; validate a whole folder | M0 ✔ (basic), M2 ✔ |
| F3 | Operate in the user's language and theme, switchable at run time | M0 ✔ |
| F4 | Show every part of a file, including what the tool does not interpret | M1 ✔ |
| F5 | Edit with undo/redo and save without losing anything that was in the file | M3 ✔ (open points in the roadmap) |
| F6 | Compare two device descriptions semantically; take differences over | M4 ✔ |
| F7 | Visualize and edit PDO mappings | M5 ✔ |
| F8 | Derive a DCF from an EDS; convert between the INI and XML formats | M3 ✔ |
| F9 | Migrate DCF and XDC files to another version of their device, one or several, with decisions, rules and a report | M4 ✔ |

Scope boundaries — at present no code generation for third-party stacks, no bus access — are set out in
[COMPARISON.md](../COMPARISON.md#what-edsdcf-studio-is-not).

### 1.2 Quality goals

The top five, most important first. Section 10 makes them measurable.

| # | Quality | What it means here |
| --- | --- | --- |
| Q1 | **Usability** | Someone who has never used a CANopen tool gets a useful answer from a file within a minute, without documentation. |
| Q2 | **Correctness and losslessness** | The application shows what the file says and, when it saves, changes only what the user changed. |
| Q3 | **Portability** | One code base; the same behaviour on Windows, Linux and macOS, x64 and arm64. |
| Q4 | **Internationalization** | Eight UI languages, switchable at run time; adding a ninth is a translation task, not a programming task. |
| Q5 | **Maintainability by one person** | Rules that matter are enforced by the build, not by review; the project stays workable with AI-assisted development. |

### 1.3 Stakeholders

| Who | Expectation |
| --- | --- |
| Device developers | Maintain a correct EDS for their product; catch mistakes before a customer does |
| System integrators | Understand and check EDS files from many vendors; derive DCFs |
| Test and quality engineers | Review a device description; compare revisions; attach a report |
| Translators and native-speaking users | Text that is correct in their language; a simple way to fix it |
| Contributors, including coding agents | A structure that says where a change goes and tests that say when it is wrong |
| Maintainer | Low running cost: automated releases, few dependencies, no infrastructure |
| Users of EdsDcfNet | An application that exercises the library and surfaces its gaps |
| Security and compliance reviewers in user companies | A permissive licence, an SBOM, verifiable builds, no network access |

---

## 2. Constraints

### Technical

| Constraint | Background |
| --- | --- |
| **.NET 10 (LTS), C# 14** | The maintainer's platform and the one EdsDcfNet targets. |
| **EdsDcfNet for all format handling** | The application contains no parser or writer of its own (ADR 3). |
| **Desktop operating systems only** | Windows 10+, glibc-based Linux, macOS; x64 and arm64. No mobile, no browser in 1.x. |
| **Offline** | No network access at run time. Company networks in the target industry are restrictive, and the files may be confidential. |
| **Self-contained distribution** | Users cannot be expected to install a .NET runtime. |
| **Permissive licences only** | The application is MIT; dependencies must not impose copyleft or a commercial licence. This rules out commercially licensed UI components. |

### Organizational

| Constraint | Background |
| --- | --- |
| **One maintainer, spare time** | Shapes every "build or leave out" decision; favours automation and small scope. |
| **AI-assisted development** | Most code is written with coding agents. Guard rails therefore have to be executable (tests, analyzers, CI), not prose. |
| **GitHub** | Source, issues, CI (Actions) and releases. No other infrastructure. |
| **Conventional Commits, semantic versioning** | The release process depends on them (ADR 2). |
| **English** | Code, comments, commits and documentation. |

### Conventions

Coding style is in `.editorconfig` and checked in CI with `dotnet format`. Warnings are errors in
CI. The analyzer level is pinned (`AnalysisLevel` 10.0) so that an SDK update cannot break the
build by itself.

---

## 3. Context and scope

### 3.1 Business context

```mermaid
flowchart LR
    user(["User<br/>device developer · integrator · tester"])
    studio["EdsDcf Studio"]
    files[("Device descriptions<br/>EDS · DCF · XDD · XDC")]
    vendor(["Device vendors"])
    tools["Tools that consume the files<br/>PLC IDEs · configurators · stacks · CI checks"]

    vendor -- "publish" --> files
    user -- "opens, inspects, validates<br/>edits, compares, creates" --> studio
    studio -- "reads · writes" --> files
    files -- "imported by" --> tools
```

| Neighbour | Exchange |
| --- | --- |
| User | Operates the application with keyboard, mouse and drag and drop. |
| Device description files | Read from the local file system. Written when the user saves: new documents by the library's writer, opened files by changing only what was edited (section 8.8). Reports and tables are exported as files too. Files are the only business interface the application has. |
| Device vendors | Indirect: the origin of most files a user opens — which is why file content is treated as untrusted ([SECURITY.md](../../SECURITY.md)). |
| Consuming tools | Indirect: what the application writes must be accepted by them, which is the practical meaning of Q2. |

The application has **no** interface to a CAN bus, a device, a server or another program; git can
start it as a difftool with two files.

### 3.2 Technical context

```mermaid
flowchart TB
    subgraph process["EdsDcf Studio process"]
        app["Application code"]
        eds["EdsDcfNet"]
        ava["Avalonia · Skia"]
        rt[".NET runtime"]
    end
    fs[("File system<br/>device descriptions")]
    cfg[("Per-user configuration directory<br/>settings.json")]
    os["Operating system<br/>windowing · file dialogs · theme · UI language"]

    app --> eds --> fs
    app --> cfg
    app --> ava --> os
```

| Channel | Technology | Notes |
| --- | --- | --- |
| Device description files | `System.IO`; read and written by EdsDcfNet from text the application decodes | Format chosen by file extension. XML read with DTD processing and external entities disabled. |
| Settings | JSON file, `System.Text.Json` source generation | `%AppData%\EdsDcfStudio` · `~/.config/EdsDcfStudio` · `~/Library/Application Support/EdsDcfStudio` |
| Windowing and input | Avalonia platform back ends (Win32, X11, macOS native) | Rendering through Skia. |
| System preferences | Avalonia platform settings; `CultureInfo.CurrentUICulture` | Source of the "System" theme and "System default" language. |
| Command line | Process arguments | Files to open, or `--diff LEFT RIGHT` to compare two files. |

---

## 4. Solution strategy

| Goal | Approach | Details |
| --- | --- | --- |
| Q3 Portability | **Avalonia** draws its own controls with Skia, so the UI is the same on every platform. | ADR 1 |
| Q2 Correctness | **No second model.** EdsDcfNet's model types are the application's domain model; nothing is lost or reinterpreted in a mapping layer. Format knowledge has one home. | ADR 3 |
| Q5 Maintainability | **Three layers with one direction of dependency**, MVVM, and behaviour concentrated in the layer that needs no UI framework to test. | ADR 5, section 5 |
| Q5 Maintainability | **Rules as tests**: layering, translation completeness and XAML text keys fail the build when broken. | section 8 |
| Q4 Internationalization | **Text as observable resources**: every UI string is looked up through a localizer that announces language changes; views and view models re-render. | ADR 4, section 8.2 |
| Q1 Usability | **Design before code**: a target design with stated principles; each milestone implements a part of it. Familiar desktop patterns over novelty. | [design/](../design/README.md) |
| Low running cost | **Releases computed from commits**, built and published by one workflow. | ADR 2 |
| Trust | **Supply-chain transparency**: pinned actions, SBOM, checksums, build provenance, no secrets near project code. | section 8.6 |

---

## 5. Building block view

### 5.1 Level 1 — the solution

```mermaid
flowchart TB
    subgraph solution["EdsDcf Studio"]
        App["<b>EdsDcfStudio.App</b><br/>Avalonia views · platform services<br/>composition root"]
        Pres["<b>EdsDcfStudio.Presentation</b><br/>view models · UI text · service interfaces"]
        Core["<b>EdsDcfStudio.Core</b><br/>documents · file I/O · editing rules<br/>validation · comparison · PDOs · reports"]
    end
    Ava["Avalonia"]
    Mvvm["CommunityToolkit.Mvvm"]
    Eds["EdsDcfNet"]

    App --> Pres --> Core --> Eds
    App --> Ava
    Pres --> Mvvm
```

Dependencies point downwards only. Two of the arrows that are *absent* are enforced by
`ArchitectureTests`: Core references neither a UI framework nor an MVVM library, and Presentation
does not reference Avalonia.

| Building block | Responsibility | Depends on |
| --- | --- | --- |
| **EdsDcfStudio.Core** | What a document is; opening, validating, saving and converting files; what an edit may do; comparison, PDO mapping, reports; user settings. The only code that touches the file system. | EdsDcfNet |
| **EdsDcfStudio.Presentation** | Everything the UI does, expressed without a UI framework: state, commands, filtering, text. Declares the interfaces for what only a platform can do (file dialogs, theme). | Core, CommunityToolkit.Mvvm |
| **EdsDcfStudio.App** | What the UI looks like: XAML views and styles. Implements the platform interfaces. Wires everything together. | Presentation, Avalonia, Microsoft.Extensions.DependencyInjection |

Why three and not two: keeping view models out of the Avalonia project means the bulk of the
behaviour compiles and is tested without a UI framework, and a view cannot reach around its view
model into Avalonia types "just this once". The same split had already proved itself in the
predecessor project, where it kept the view models buildable on machines without WPF.

### 5.2 Level 2 — EdsDcfStudio.Core

| Element | Responsibility |
| --- | --- |
| `Documents.DeviceDocument` | An open device description: the EdsDcfNet model (`ElectronicDataSheet` *or* `DeviceConfigurationFile`), its path and its format, with uniform access to the parts both kinds share. |
| `Documents.DeviceDescriptionFormat(s)` | The four formats; format from file extension. |
| `Documents.IDeviceDocumentService` / `DeviceDocumentService` | Opens (reading the file once: text and model from the same bytes), creates from a template, saves documents (new ones with the library writer, opened files losslessly through `UpdateString`, ADR 15), validates the model, renders the text of a new document and validates raw EDS/DCF text (`CanOpenIniValidator`, findings with line numbers). Translates every I/O, parser and writer failure into one exception type with a reason code, so callers never depend on EdsDcfNet's exception types. |
| `Documents.SourceMap` | Scans EDS/DCF text once into sections with their line ranges and maps them to objects and sub-objects (`[1018]`, `[1018sub1]`, `[1018Name]`, `[1018Value]` …) and back: lines of an object, object of a line. Pure and tolerant of comments, blank lines, line endings and case. For an XDD or XDC (`ParseXml`, `XmlSourceLines`) it knows the lines of the elements instead, and in either case the line a path of the model leads to (`LineOf`). |
| `Documents.SourceTextDecoder` | Decodes the bytes of a file and remembers the encoding as a `SourceEncoding`, so the text kept in `DeviceDocument.SourceText` and the model come from the same bytes. |
| `Documents.PendingText`, `XmlSaveCheck` | The text a save would write now, or why it cannot be written ([ADR 0018](../decisions/0018-findings-follow-unsaved-changes.md)); the comparison of an updated XDD or XDC, read back, with the model ([ADR 0015](../decisions/0015-lossless-save-through-updatestring.md)). |
| `Documents.DcfFromEds`, `DcfOptions` | Derives the configuration of one node from an EDS with EdsDcfNet's converter, fills `ParameterValue` for `$NODEID` expressions and keeps the converter from inventing commissioning data ([ADR 0021](../decisions/0021-dcf-derived-as-a-new-document.md)). |
| `Documents.FormatConversion` | Converts between EDS and XDD or DCF and XDC by writing the model in the other format and reading it back; `ConversionComparison` compares both written in the source format to report the losses ([ADR 0022](../decisions/0022-conversion-reports-its-losses.md)). |
| `Templates.DeviceTemplate(s)` | The device specifications "New" starts from: complete EDS files embedded in the assembly — a generic CiA 301 device and one or more each for CiA 401, 402, 404, 406 and 408; an EDS of the user's can take their place ([ADR 0026](../decisions/0026-guided-setup-on-one-page.md)). `NewDeviceOptions` is what the user states, `NewDeviceSetup` writes it to every place of the file that repeats it. |
| `Diagnostics.AppInfo`, `CrashReportFile`, `ProjectLinks` | Version, commit, runtime and platform of the running build; the report an unexpected error leaves (section 8.5); where the project lives. |
| `Objects.ObjectArea(s)` | The CiA 301 index ranges. |
| `Objects.ValueInput` | Checks a value the user typed (default value, limit, configured value) against the data type of its object: integers in decimal, `0x` or octal, `$NODEID` expressions, the range of the type, REAL literals, any text for strings; empty means "no value". Pure; the text is stored as typed, trimmed ([ADR 0016](../decisions/0016-edit-history.md)). |
| `Objects.ObjectStructure`, `StructureChange`, `ObjectCopy`, `StructureInput` | Adds, duplicates, moves and removes objects and sub-objects, expands compact objects, and keeps the object lists, `SubNumber` and sub-index 0 in step, each as a change that can be reverted; checks the index and name the user types ([ADR 0017](../decisions/0017-object-lists-and-structure-changes.md)). |
| `Objects.ObjectRetyping`, `MoveReferences` | Change the object type or data type with what follows from it; let mapping entries, MPDO lists and object links follow a moved object ([ADR 0017](../decisions/0017-object-lists-and-structure-changes.md)). |
| `Objects.ObjectClipboard`, `TextReplacement` | Write objects as the text the clipboard carries, read it and find free indexes for them; find a text in names and values and say what each would become ([ADR 0047](../decisions/0047-copied-objects-and-replaced-texts.md)). |
| `Objects.StructureDefinition` | The members of a DEFSTRUCT and the data types they name. |
| `Objects.ObjectReferences` | Finds every place of a file that names an object, and which of them would keep the old address after a move ([ADR 0035](../decisions/0035-where-used-and-references-left-behind.md)). |
| `Objects.EditRules`, `ObjectAttributes` | Which attributes a save writes, by format and object type; an editor is offered only there ([ADR 0015](../decisions/0015-lossless-save-through-updatestring.md), [ADR 0016](../decisions/0016-edit-history.md)). |
| `Objects.ObjectGroup` | Saves chosen objects as an EDS of their own and lists what another document can give ([ADR 0027](../decisions/0027-object-groups-are-eds-files.md)). |
| `Objects.ValueNotation`, `DataTypeLimits`, `ValueLimits`, `ObjectQuery` | Values in context (other notation, `$NODEID`), the range of a data type, the range the limits leave to a configured value; what a typed address or name means. |
| `Vendors.VendorDirectory` | The bundled copy of CiA's list of CANopen vendor-IDs: who holds a number. Never fetched at run time. |
| `Objects.ObjectDescriptions` | Renders protocol terms (`0x1018`, `RECORD`, `UNSIGNED32`, `rww`). These are deliberately not localized. |
| `Reports.ValidationReport`, `ReportFinding`, `ReportFormats`, `HtmlReportWriter`, `MarkdownReportWriter`, `SarifReportWriter`, `JsonReportWriter` | A plain, culture-free model of the findings of one document and four pure writers that turn it into a string: HTML and Markdown for people, SARIF 2.1.0 and an own JSON shape for pipelines ([ADR 0009](../decisions/0009-reports-as-plain-model-and-four-writers.md), [reports](../reports.md)). |
| `Reports.DeviceAnalysis`, `DeviceReview` | The CAN-ID view, the identity card, device archive and supplier report share one analysis of the current device ([ADR 0052](../decisions/0052-device-analysis.md)). |
| `Reports.ReportDocument`, `ReportSection` | Any report for people as facts, headings, texts and tables, from which `ReportPdf` of the App layer writes the PDF ([ADR 0048](../decisions/0048-pdf-for-every-report.md)). |
| `TargetCompatibility`, `TargetDiagnostics`, `Reports.TargetMatrix`, `TargetReportWriter` | What the embedded import profiles say about an EDS or DCF ([ADR 0046](../decisions/0046-offline-import-profiles.md)), and the matrix of all targets with its report ([ADR 0049](../decisions/0049-target-matrix-and-reports.md)) |
| `Validation.DocumentFinding`, `DocumentFindings`, `DocumentAnalysis`, `DocumentChecker` | The one path from an opened document to its findings: the model validation, the analysis of the text and the raw-text validation, merged by one rule. The document tab and the folder summary both use it ([ADR 0010](../decisions/0010-shared-validation-path-and-folder-summary.md)). |
| `Objects.NodeIdAnalysis`, `NodeIdFormula` | Finds the `$NODEID` formulas and evaluates them for the node-IDs 1 to 127: data type, limits, and for COB-IDs the CAN-ID ([ADR 0034](../decisions/0034-node-id-formulas-for-every-node.md)). |
| `Validation.RuleCatalog`, `DeviceProfiles` | The rule behind a finding's code, from the library's catalogue; the profile a document declares and whether it can be checked. |
| `Validation.ProfileCheck` | Writes an XDD as an EDS and an XDC as a DCF, in memory, so that the rules about CAN-IDs and profiles, and for an XDC those of its data sheet, can read it ([ADR 0028](../decisions/0028-profile-objects-from-the-validation-rules.md)). |
| `Validation.DataSheetResolver`, `DataSheetReference` | Finds the EDS a DCF is based on (`LastEDS`, or the user's choice), or the XDD of an XDC (the same name, or the user's choice), for the rules `REF001` to `REF009` of EdsDcfNet, which report what in the configuration contradicts it ([ADR 0036](../decisions/0036-dcf-checked-against-its-eds.md)). |
| `Validation.QuickFixes`, `FindingChanges` | The one obvious repair of a finding, offered only after it was tried ([ADR 0020](../decisions/0020-quick-fixes.md)); which findings are new since the last save ([ADR 0018](../decisions/0018-findings-follow-unsaved-changes.md)). |
| `Validation.IProjectRulesLoader`, `LibraryProjectRulesLoader`, `ProjectRulesResolver`, `ProjectRules` | The per-project rule configuration (`edsdcf-check.json`): the loader is the seam to the file system and wraps EdsDcfNet's `CanOpenValidationConfiguration`; the resolver finds the nearest file for a document (read again at every validation, or cached for one folder run) and turns a missing, usable or invalid file into a `ProjectRules` value with the rule changes and the exclusion for that file. `DocumentChecker` passes it to the raw-text validation through `SourceValidationOptions.Rules`. The application adds no reader and no glob matcher ([ADR 0012](../decisions/0012-rule-configuration-from-the-library.md)). |
| `Folders.FolderValidator`, `FolderListing`, `FolderFileResult`, `FolderTotals`, `FolderReport` | Validates a folder: lazy, link-safe listing in ordinal order; each file read and checked off the caller's thread with `DocumentChecker`, results delivered one by one and cancellable; a file that cannot be read is a result with its reason. `Reports.FolderReportFormats` and the four `Folder…ReportWriter`s write the result as one report file, reusing the building blocks of the single-file writers. |
| `Folders.FolderNetwork`, `NetworkDevice`, `NetworkConflict` | Takes the DCF and XDC files of a folder and its subfolders with the same network number for one network and finds the node-IDs and sent CAN-IDs that several of them use ([ADR 0045](../decisions/0045-devices-of-a-folder-as-a-network.md)). |
| `Comparison.DocumentComparison`, `ComparisonEntry`, `ComparisonFilter` | Compares two documents of any format by meaning: objects attribute by attribute on the model, every other section in the canonical text of the library's writers; the filter keeps differences of values, structure or descriptive text ([ADR 0023](../decisions/0023-comparison-by-meaning.md)). |
| `Comparison.TakeOver` | Prepares the change that makes one document say what the other says about one or several differences, and keeps only those about which the text a save would write says the same ([ADR 0024](../decisions/0024-differences-taken-over-and-checked.md)). |
| `Compatibility.CompatibilityAssessment` | Rates the differences of a comparison for the case that the right document replaces the left one: breaking, to review, extension or editorial, with the reason and who is affected. The rules are those of EdsDcfNet ([ADR 0038](../decisions/0038-compatibility-rates-the-comparison.md)). With a configuration it rates them for that machine ([ADR 0042](../decisions/0042-compatibility-for-machines.md)). |
| `Migration.DcfMigration`, `MigrationItem`, `MigrationDecision` | What becomes of each parameter of a DCF or XDC in another version of its device, and the new file once everything is decided ([ADR 0039](../decisions/0039-dcf-migration.md)). |
| `Migration.MigrationRule`, `MigrationRuleFile` | What the maker of a device states about the step between two versions, as a JSON file beside the new EDS. |
| `Reports.MigrationReport`, `MigrationBatchReport`, `MigrationReportFormats` | The outcome for every parameter and the decisions, or the overview of several configurations, as an HTML, Markdown or PDF report ([Reports](../reports.md#migration-reports)). |
| `Reports.ComparisonReport`, `ComparisonReportFormats` | The differences the filter lets through, with the facts about both files, as an HTML, Markdown or PDF report ([Reports](../reports.md#comparison-reports)). |
| `Reports.ConversionReport`, `ConversionReportFormats` | The differences between a converted document and its source, as an HTML, Markdown or PDF report ([Reports](../reports.md#conversion-reports)). |
| `Validation.ProfileObjects`, `ProfileObjectList` | The objects the device profile requires or allows and which are missing, from the rules of the profile validation; names and insertable objects from the templates ([ADR 0028](../decisions/0028-profile-objects-from-the-validation-rules.md)). |
| `Mapping.PdoReader`, `Pdo`, `PdoEntry` | The PDOs of a document as CiA 301 defines them: COB-ID, transmission type and times from the communication parameter, and which bits of the frame each mapping entry takes. Reads only; what is wrong with a mapping, the validation says. |
| `Mapping.PdoMapping`, `PdoRepeats` | Changes a mapping: adds, moves and takes out entries as one reversible change of values, or says why an object does not go into a PDO, by the same rules as the validation. `PdoRepeats` finds objects mapped more than once. |
| `Mapping.CanFrame`, `PdoLayout`, `PdoSignal`, `PdoValue` | A CAN frame out of bytes or a line of a trace; the objects of a PDO at their places in it, and their values read and written ([ADR 0037](../decisions/0037-pdo-simulator.md)). |
| `Mapping.PdoScaling` | Offset, multiplier and unit of the parameter of an XDD that an object refers to; raw to engineering value and back ([ADR 0044](../decisions/0044-scaling-and-units-in-the-simulator.md)). |
| `Mapping.ProfileScaling` | The same out of the unit and prefix objects of CiA 401, 402, 404 and 408, for an EDS or DCF as well. |
| `Mapping.PdoLayoutComparison`, `PdoTestFile` | Two versions of a PDO beside each other, with a frame they read differently; frames with the values expected of them, run against a document and kept in a JSON file. |
| `Mapping.SrdoReader`, `Srdo`, `SrdoSignature` | The SRDOs of a document as EN 50325-5 defines them: plain and inverted data by pairs, COB-IDs and times, and the signature of 0x13FF calculated again ([ADR 0040](../decisions/0040-srdo-view.md)); which signatures have to follow a change. |
| `Mapping.SrdoMapping` | Maps and removes the pairs of an SRDO, and says why an object cannot be mapped ([ADR 0041](../decisions/0041-editing-srdos.md)). |
| `Objects.InvertedSrad`, `ObjectLinkList` | The values of `InvertedSRAD` and `ObjectLinks`: read, checked as typed, and written. |
| `Mapping.SrdoChecks`, `SafetyObjects` | What does not fit in the mapping and the parameters of an SRDO; which objects of a file are safety-relevant, for the comparison. |
| `Reports.SrdoReport`, `SrdoReportFormats` | The safety-relevant parameters for a documentation, in HTML, Markdown and PDF ([Reports](../reports.md#safety-parameters)). |
| `Reports.PdoReport`, `PdoReportFormats` | The mapping as tables for a documentation, in HTML, Markdown and PDF. |
| `Mapping.DbcFile` | The PDOs that are in use as a CAN database for bus analysers, and which are left out and why ([ADR 0060](../decisions/0060-dbc-export.md)). |
| `Reports.DictionaryReport`, `DictionaryReportFormats` | The object dictionary for a documentation, in HTML, Markdown, PDF and CSV ([Reports](../reports.md#object-dictionary)). |
| `Settings.AppSettings`, `SessionState`, `ISettingsStore`, `JsonSettingsStore` | Language, theme, zoom, validation options, the recent files and the last session, persisted as JSON; never fails the application. |

The edit history is not in Core: it holds view models and localized descriptions, so it lives in
Presentation ([ADR 0016](../decisions/0016-edit-history.md)).

### 5.3 Level 2 — EdsDcfStudio.Presentation

| Element | Responsibility |
| --- | --- |
| `ViewModels.MainWindowViewModel` | The open documents and the one in front, the commands that work on it, the recent files, status; which view is in front (`ActiveView`: documents, folder validation, comparison or migration, [ADR 0011](../decisions/0011-one-active-view.md)) and, from that, which page shows (welcome, new device, document, folder summary or its empty state); the rail's marks. |
| `ViewModels.DocumentViewModel` | One open document, one per tab: the object dictionary as a tree and as a sortable table, the search and the filter that narrow both, the selection they share, validation results. Switching tabs loses none of them. `Pane` says which view stands beside the object dictionary ([ADR 0055](../decisions/0055-view-bar.md)). |
| `ViewModels.SourceViewModel`, `SourceLineViewModel` | The file's text beside the structured view: one light row for each line, the section of the selected object marked, the findings of the raw-text validator, or all findings of an XDD or XDC, in the gutter (the same ones the problems panel lists); built when the source is first shown ([ADR 0007](../decisions/0007-source-pane-as-a-line-list.md)). `DocumentViewModel` links it to the selection in both directions. |
| `ViewModels.PdoMapViewModel`, `PdoViewModel`, `PdoEntryViewModel` | The PDOs of a document in the place of the source pane: facts, blocks and rows of each, read again after every change; `DocumentViewModel` links the selection in both directions. `IPdoHost` is what they need of the document; changes go through its history. `Controls.BitPanel` in the application places the blocks to scale, `Views.ObjectDrag` starts a drag in tree and table. |
| `ViewModels.SrdoMapViewModel`, `SrdoViewModel`, `SrdoPairViewModel`, `SrdoEntryViewModel` | The SRDOs of a document in the same place: two frames, the pairs, what the check found, the signature; pairs are mapped and removed, and the signature written ([ADR 0040](../decisions/0040-srdo-view.md), [ADR 0041](../decisions/0041-editing-srdos.md)). |
| `ViewModels.ObjectReferenceViewModel` | A row of "Where used" in the object details and of the card about references a move left behind ([ADR 0035](../decisions/0035-where-used-and-references-left-behind.md)). |
| `ViewModels.ProfileViewModel` and its rows | The profile objects of a document in the place of the overview: missing, required and optional; read again after every change. `IProfileHost` is what they need of the document ([ADR 0028](../decisions/0028-profile-objects-from-the-validation-rules.md)). |
| `ViewModels.PdoSimulatorViewModel`, `PdoValueViewModel`, `PdoTestViewModel` | The simulator of one PDO, in the place of the PDOs: frame, values, another version, test cases. It reads the document again after every change and changes nothing in it. |
| `ViewModels.NodeIdsViewModel` and its rows | The `$NODEID` formulas of a document in the place of the overview, those with a problem first; read again after every change while it shows. `INodeIdHost` is what they need of the document ([ADR 0034](../decisions/0034-node-id-formulas-for-every-node.md)). |
| `ViewModels.CanIdsViewModel`, `IdentityViewModel` | The CAN identifiers of a document with a map of the ranges; the identity as the header and object 0x1018 state it, with the choice what to do about a difference. Both use Core's `DeviceAnalysis` ([ADR 0052](../decisions/0052-device-analysis.md), [ADR 0053](../decisions/0053-identity-sync.md)). |
| `ViewModels.NewDeviceViewModel` | The New page: template choice, vendor and product name, order code, identity numbers, bit rates, number of PDOs ([ADR 0026](../decisions/0026-guided-setup-on-one-page.md)). |
| `ViewModels.InsertObjectsViewModel` | The "Insert objects" page: objects of a template, an object group or another file for the document in front; Core `Objects/ObjectGroup` ([ADR 0027](../decisions/0027-object-groups-are-eds-files.md)). |
| `ViewModels.ReplaceViewModel` | The "Search and replace" page: what to search and where, and every change with its tick ([ADR 0047](../decisions/0047-copied-objects-and-replaced-texts.md)). |
| `ViewModels.DcfFormViewModel` | The "Create DCF" page: node-ID, bit rate, node name, network name and number. |
| `ViewModels.ConversionReportViewModel` | The card of a converted document: how many differences there are and the list, with the jump to the object. |
| `ViewModels.FolderSummaryViewModel`, `FolderRowViewModel` | The folder summary page: runs a folder validation, keeps one row for each file, the totals, progress and filter; opens a row's file through the main view model. One exists at a time. |
| `ViewModels.CompareViewModel`, `CompareSourceViewModel`, `ComparisonRowViewModel`, `RatedConfigurationViewModel` | The comparison view: the two sides (an open document or a file), the filter, the rating of the compatibility for any use or for a machine, one row for each difference, the jump to the object. |
| `ViewModels.MigrationViewModel`, `MigrationSideViewModel`, `MigrationRowViewModel`, `MigrationBatchRowViewModel`, `MigrationRuleFormViewModel` | The migration view: the three files, the list of several configurations ([ADR 0043](../decisions/0043-migration-of-several-configurations.md)), one row for each parameter, the decisions, the form for a rule. |
| `ViewModels.AboutViewModel` | The About panel: build information, project links, the user manual ([ADR 0029](../decisions/0029-manual-as-pdf-in-every-package.md)) and the way to the latest release ([ADR 0063](../decisions/0063-no-update-check.md)). |
| `ViewModels.ObjectTreeNodeViewModel` and subclasses | Tree nodes: an area, an object, a sub-object. `Controls.ObjectTreeView` and `ObjectTreePanel` in the application show them and create only the rows in sight ([ADR 0031](../decisions/0031-the-tree-creates-only-the-rows-in-sight.md)). |
| `ViewModels.EditHistory`, `EditCommand`, `EditPoint` | The undo and redo stacks of one document and its "modified" flag: a command changes the model and knows how to take that back and how to describe itself (a recipe, so it follows the language). The signatures of SRDOs that have to follow a change are part of its command. Unlimited within a session. Modified means "the history is not at the position of the last save" ([ADR 0016](../decisions/0016-edit-history.md)). |
| `ViewModels.StructureFormViewModel` | The form for a new object or sub-object, a duplicate or a move; `DocumentViewModel` makes the change as one `EditCommand` and builds its entries again, keeping the view models that stay. |
| `ViewModels.ObjectFieldViewModel` | One text attribute of the selected object in the details panel: the value, its other notation, and the in-place editor (begin, commit with validation by `ValueInput`, cancel). |
| `ViewModels.ChoiceFieldViewModel`, `MultiSelectionViewModel`, `SelectionValueFieldViewModel`, `SelectionScalingViewModel` | The choice boxes for access, object and data type; the card for several selected rows, their configured value, and changing it by a factor and an offset ([ADR 0019](../decisions/0019-selected-rows-and-primary-entry.md)). |
| `ViewModels.FileSectionViewModel`, `SectionFieldViewModel`, `CommissioningFieldViewModel` | The cards of the file overview and the editors for `[FileInfo]`, `[DeviceInfo]` and `[DeviceComissioning]`. |
| `ViewModels.CommandPaletteViewModel` | The search for objects and functions, also by other words and with the reason why one cannot run ([ADR 0056](../decisions/0056-one-search.md)). |
| `ViewModels.SettingsViewModel` | Language, theme, zoom and validation options; applies and persists a change. |
| `ViewModels.ProjectRulesViewModel`, `RuleChangeViewModel` | What the problems panel says about the project configuration of the document in front: the chip with the file name, the flyout with the rules changed for this file, and the notice for a configuration that is invalid or excludes the file. The texts are recipes, so a language change renders them again. |
| `ViewModels.ValidationIssueViewModel`, `ProblemGroupViewModel`, `ProblemList`, `SourceAnalysis` | The problems panel: one finding (of the model or of the raw text, with its object and line), a group header, the rules for merging, filtering and grouping, and the text of a document with its map and raw-text findings, computed once per validation and shared with the source pane ([ADR 0008](../decisions/0008-problems-panel-one-list.md)). |
| `Localization.ILocalizer` / `Localizer` | Text lookup in the current language; language switching with change notification. |
| `Localization.AppLanguages` | The shipped languages; mapping of an operating-system culture to one of them. |
| `Localization/Strings*.resx` | The UI text: English (neutral) and seven translations. |
| `Localization/RuleTexts*.resx` | The plain-language texts of the validation rules, per rule code and, where needed, per cause, in the same eight languages ([ADR 0014](../decisions/0014-plain-language-rule-texts.md)). |
| `Services.StartupArguments` | What the command line asks for: files to open, or `--diff LEFT RIGHT`. |
| `Services.IFilePickerService`, `IThemeService`, `IConfirmationService`, `IClipboardService` | What a view model needs from the platform, as interfaces. |

### 5.4 Level 2 — EdsDcfStudio.App

| Element | Responsibility |
| --- | --- |
| `Program`, `App` | Start-up; `App.ConfigureServices` is the composition root. `App` also receives file activation: macOS delivers Finder's "open with" as an `IActivatableLifetime.Activated` event (`FileActivatedEventArgs`) instead of command-line arguments; the files open after the session was restored. |
| `Views.MainWindow` | The one window: command bar, activity rail at the left edge (one button for each `ShellView`), then the view in front — tabs, welcome page, tree, details, validation, or the folder validation, or the comparison, or the migration — and the status bar. Code-behind only for what is inherently view-level (drag and drop, platform shortcut modifier, closing a menu, the guard when the window closes, handing Ctrl+Z to a focused text box). |
| `Views.FieldView` | The in-place editor of one attribute in the details panel: value text with a pencil, a text box in its place while editing; opens, closes and focuses, and passes Enter, F2 and Esc on to `ObjectFieldViewModel`. |
| `Views.MainMenu` | The native menu bar of the main window (File, Edit, View, Go, Help), built from `MainWindowViewModel`'s commands and the `ILocalizer`; attached on macOS only, where its key equivalents replace the window's key bindings (`MainWindow.MenuOwnsShortcuts`). Buildable and testable on every platform. |
| `Views.NewDeviceView`, `DcfFormView`, `InsertObjectsView`, `ReplaceView`, `StructureFormView` | The New, "Create DCF", "Insert objects" and "Search and replace" pages; the form at the top of the object dictionary. |
| `Views.PdoMapView`, `SrdoMapView`, `CanIdsView`, `PdoSimulatorView`, `FolderSummaryView`, `CompareView`, `MigrationView`, `AboutView` | The PDOs, the SRDOs, the CAN identifiers, the PDO simulator, the folder summary page, the comparison, the migration and the About panel. |
| `Controls.StrokeIcon`, `Controls.LanguageFlag` | Line icons drawn in the text colour; the flags of the language menu, drawn in code. |
| `Converters` | Presentation-only mappings (theme choice → icon). |
| `Localization.TrExtension` | `{l:Tr Key}` — binds a control property to a text that follows the language. |
| `Services.FilePickerService`, `ThemeService`, `ConfirmationService`, `ClipboardService` | Platform implementations of the Presentation interfaces. |
| `Styles/Studio.axaml`, `Styles/Icons.axaml`, resources in `App.axaml` | Semantic colours per theme, typography, surfaces, icon outlines. |

---

## 6. Runtime view

### 6.1 Opening a file

```mermaid
sequenceDiagram
    actor U as User
    participant V as MainWindow
    participant VM as MainWindowViewModel
    participant S as DeviceDocumentService
    participant L as EdsDcfNet

    U->>V: drops a file / Ctrl+O / command-line argument
    V->>VM: OpenFileAsync(path)
    VM->>VM: status "Opening …", IsBusy = true
    VM->>S: OpenAsync(path)
    S->>S: format from extension
    S->>S: read the bytes once, decode the text
    S->>L: CanOpenFile.<Format>.ReadString(text)<br/>(XML: ReadStreamAsync)
    alt success
        L-->>S: model
        S-->>VM: DeviceDocument
        VM->>VM: rebuild tree (group by area, apply search)
        VM->>S: Validate(document)
        S->>L: CanOpenFile.Validate(model)
        L-->>VM: issues
        VM-->>V: bindings update — tree, details, issues, title, status
    else unsupported · unreadable · malformed
        S-->>VM: DeviceDocumentException(reason)
        VM-->>V: status explains the reason, the previous document stays open
    end
```

A failed open never discards the document the user was looking at.

**Creating a device** takes the same path from the second half on: `NewDeviceViewModel` hands the
chosen template and the entries of the form to `DeviceDocumentService.CreateFromTemplate`, which parses the
embedded template with EdsDcfNet, sets identity, bit rates, PDOs and file information, and returns a document
without a path. The tree is built and the document validated exactly as for an opened file. Only
such a document is written by the library (`SaveAsync`) as EDS (CRLF, UTF-8 without a byte-order
mark on every platform) or XDD; a DCF derived from an EDS and a converted document are new documents
too. A document read from a file is saved to that file (or, by "Save As", to another of the same
format) by `SaveAsync` as well, but losslessly (section 8.8) — the Save command offers it once the
document has been edited.

### 6.2 Switching the language at run time

```mermaid
sequenceDiagram
    actor U as User
    participant C as Language selector
    participant SVM as SettingsViewModel
    participant Loc as Localizer
    participant St as ISettingsStore
    participant X as {l:Tr} bindings
    participant VM as MainWindowViewModel

    U->>C: picks "Deutsch"
    C->>SVM: SelectedLanguage = de
    SVM->>Loc: SetLanguage("de")
    Loc->>Loc: culture = de, CurrentUICulture = de
    Loc-->>X: LanguageChanged
    X->>X: every bound text pushes its German value
    Loc-->>VM: LanguageChanged
    VM->>VM: re-render composed text (status, summary, area titles)
    Loc-->>SVM: LanguageChanged
    SVM->>SVM: relabel "System default" and the theme names
    SVM->>St: Save(settings with Language = "de")
```

No view is reloaded and no state is lost: the open document, the selection and the scroll position
stay as they are. Choosing "System default" stores *no* language, so the application keeps
following the operating system.

### 6.3 Switching the theme

`SettingsViewModel` calls `IThemeService.Apply`. The implementation sets Avalonia's
`RequestedThemeVariant` to `Light`, `Dark`, or `Default`; `Default` hands the decision to the
platform, which also reports later changes of the system setting. Colours are `DynamicResource`
lookups into theme dictionaries, so every control follows without code.

### 6.4 Start-up

1. `Program.Main` builds the Avalonia application.
2. `App.OnFrameworkInitializationCompleted` builds the service provider. Constructing
   `SettingsViewModel` loads `settings.json` and applies language and theme **before** the window
   exists, so the first frame is already right.
3. The main window is shown; the files given on the command line are opened after the last
   session, the last one in front. On macOS, files that Finder hands over later arrive as a file
   activation and are opened the same way.
4. With `--diff LEFT RIGHT` the comparison is shown instead. Such a run does not bring the last
   session back and leaves the stored session and the recent files alone: git starts one for each
   changed file, with temporary files, while the user's own window may be open.

---

## 7. Deployment view

```mermaid
flowchart TB
    subgraph gh["GitHub"]
        repo["Repository"] --> wf["Release workflow"] --> rel["GitHub Release<br/>6 archives · 2 AppImages · 2 disk images · SHA256SUMS · SBOM · provenance"]
    end
    subgraph pc["User's computer — Windows · Linux · macOS"]
        exe["EdsDcfStudio(.exe)<br/>single file, self-contained"]
        set[("settings.json")]
        docs[("Device descriptions")]
    end
    rel -- "download, unpack" --> exe
    exe --> set
    exe --> docs
```

| Aspect | Decision |
| --- | --- |
| Packaging, archives | One self-contained single-file executable per runtime identifier: `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64`, `osx-arm64`. Compiled ahead of time (ReadyToRun), so that starting and the first open do not wait for the compiler; that makes an archive about 70 MB instead of 50 MB. The user manual is in `Manual`. On macOS it sits in an application bundle, `EdsDcf Studio.app`, with the native libraries beside the executable so that they can be signed ([ADR 0032](../decisions/0032-macos-signature.md)). |
| Packaging, AppImage | The Linux executables once more as one file each, with icon, desktop entry and file types ([ADR 0033](../decisions/0033-linux-appimage.md)). |
| Packaging, macOS disk image | The signed bundle once more as a `.dmg` per architecture, signed and notarized itself, with a link to the Applications folder ([ADR 0058](../decisions/0058-macos-disk-image.md)). |
| Packaging, Windows installer | The files of the Windows archives once more as an installer per architecture, made with Inno Setup; per user, unsigned ([ADR 0066](../decisions/0066-windows-installer.md)). |
| Packaging, Microsoft Store | An MSIX bundle for `win-x64` and `win-arm64`, built by the release workflow and submitted by hand; the Store signs it ([ADR 0013](../decisions/0013-store-package-version.md)). Published there since 1.0.0; every version is submitted separately. |
| Installation | Archives and AppImage: none. Unpack and run; delete to remove. Disk image: drag the application to Applications. The Store installs, registers the four file types and adds the `edsdcf-studio` command. The Windows installer adds the Start menu entry and offers the four file types. Settings live in the per-user configuration directory. |
| Prerequisites | None beyond the operating system. The .NET runtime is inside the executable. |
| Build | All six archives and both AppImages on Linux agents — a self-contained publish needs only the target's runtime pack. A macOS agent signs the macOS bundles, makes the disk images and has Apple notarize both. The Store bundle and the Windows installers on a Windows agent. |
| Updates | Archives, AppImage, disk image and Windows installer: manual. The Store updates its package. Chocolatey updates with `choco upgrade`. The application does not look for updates; its Help menu opens the page of the latest release ([ADR 0063](../decisions/0063-no-update-check.md)). |
| Not yet | Code signing of the Windows and Linux downloads, the first submission to WinGet ([ADR 0065](../decisions/0065-winget-and-chocolatey.md)) — [M7](../ROADMAP.md#m7--distribution). |

The release process is described in [release-process.md](../release-process.md).

---

## 8. Cross-cutting concepts

### 8.1 Domain model

The domain is CANopen's own: a *device description* has file information, device information and
an *object dictionary* of *objects* (index) with optional *sub-objects* (sub-index); a
*configuration* additionally has *commissioning* data and configured values. The application uses
EdsDcfNet's types for all of it (ADR 3) and adds only what the library has no reason to know: where
a document came from (`DeviceDocument`) and how to present it.

### 8.2 Localization

- **Source of text:** `Strings.resx` (English, neutral) and one `Strings.<tag>.resx` per language:
  `de`, `fr`, `es`, `it`, `zh-Hans`, `ko`, `ja`. Satellite assemblies are embedded in the single
  file.
- **Lookup:** `ILocalizer` — an indexer by key, `Format` for placeholders. A missing key renders
  as `!Key!`, visible rather than empty.
- **Run-time switching:** `LanguageChanged` is the one signal. XAML text is bound with
  `{l:Tr Key}`, which pushes a new value on every change. View models that compose text keep a
  function that produces it and call it again.
- **Default:** the operating system's UI language, resolved to the closest shipped one
  (`de-AT` → German, `zh-CN` → Simplified Chinese), English otherwise.
- **Not translated:** protocol terms and file content. `UNSIGNED32`, `rww`, object names from the
  file, exported reports, and the validation messages EdsDcfNet produces in English. In front of
  those stand the studio's own rule texts, which are translated (`RuleTexts*.resx`, ADR 14).
- **Guard rails:** every language has every key; placeholders match the English text; every key
  used in XAML exists.

Details and alternatives: ADR 4.

### 8.3 Theming and visual design

Light and dark themes are resource dictionaries keyed by theme variant; "System" follows the
platform. Semantic brushes (`StudioPanelBrush`, `StudioAccentBrush`, `StudioErrorBrush`, …) are the
only colours views refer to. Indices and values are set in a monospaced face, because their
alignment carries meaning. The three object areas have a colour each, used wherever objects are
listed. Icons are stroke outlines drawn in the surrounding text colour, so one set serves both
themes and every button state. The principles and the target design are in
[design/README.md](../design/README.md).

### 8.4 MVVM and dependency injection

View models derive from `ObservableObject` and use the CommunityToolkit source generators
(`[ObservableProperty]`, `[RelayCommand]`). Views bind with **compiled bindings** — a misspelt
property is a build error. Services and the long-lived view models are singletons in a
`Microsoft.Extensions.DependencyInjection` container built in one place, `App.ConfigureServices`.

The one ambient static is `Localizer.Current`: a XAML markup extension cannot receive constructor
arguments. The composition root sets it to the same instance it registers for injection.

### 8.5 Error handling

- **Expected failures are values of the domain.** A file that cannot be opened yields a
  `DeviceDocumentException` with a reason (`UnsupportedFormat`, `Unreadable`, `Malformed`; for a save also `Unwritable` and
  `UnencodableText`); the view model turns the reason into a localized sentence.
- **A failure never costs the user their state** — the open document stays open.
- **Settings never stop the application.** A missing or damaged settings file means defaults.
- **Unexpected exceptions** are not swallowed. They terminate the process, and a handler in `Program`
  leaves `crash-report.txt` beside the settings file: build, platform, time and the exception with its
  stack trace. The next start says so in the status line; the About panel shows the report's date and
  copies or deletes it. Nothing is sent. A later crash replaces the report. An end the runtime does
  not hand to .NET code (stack overflow, a crash in native code) leaves none, and an exception in a
  background task nobody awaits does not end the process and is not reported.

### 8.6 Security and supply chain

- File content is untrusted: no code execution, no network access, hardened XML reading, input
  size limits in the library.
- Third-party GitHub Actions are pinned to commit hashes. Dependencies are updated by Dependabot
  in reviewed pull requests. CodeQL runs on every pull request and weekly.
- Release jobs that run project code hold no secret; the job that holds the release token runs no
  project code.
- Every release carries SHA-256 checksums, a CycloneDX SBOM that includes the bundled .NET runtime,
  and SLSA build provenance for both the archives and the SBOM.

### 8.7 Testing

| Layer | Kind of test | Why |
| --- | --- | --- |
| Core | Real files, real EdsDcfNet | What matters is what happens with an actual file. |
| Presentation | View models on real services; fakes only for platform services | Nearly all behaviour lives here and tests run in milliseconds. |
| App | Avalonia headless: real controls, bindings and styles, no display | Proves the wiring — bindings, visibility, run-time language and theme switching. |
| Solution | Architecture rules, translation completeness, XAML keys | Turns conventions into build failures. |

Tests are named as sentences describing behaviour. CI runs them on Windows, Linux and macOS.

### 8.8 Undo/redo, dirty tracking, round trip

Editing is a set of reversible **commands** applied to the EdsDcfNet model, kept on an undo stack
per document ([ADR 0016](../decisions/0016-edit-history.md)). The details panel's attribute
editors (`ObjectFieldViewModel`, the choice and the check box of `ObjectEntryViewModel`) validate
the input (`Core.Objects.ValueInput`) and hand an `EditCommand` to the document's `EditHistory`,
which applies it. After every apply, undo and redo `DocumentViewModel` reads the entry again from the
model, validates the document again with the same path as after loading (`DocumentChecker`, so the
problems panel, the marks in the tree and the table, and the details follow), re-sorts and
re-filters the table. While a document is new or modified, the text that is checked and shown is the
one a save would write (`GetPendingText`), and findings that the saved state did not have are marked
([ADR 0018](../decisions/0018-findings-follow-unsaved-changes.md)).

"Modified" is "the history is not at the position of the last save" (`EditHistory.IsModified`):
undoing back to the saved state clears it, saving marks the current position clean, and a change
made after undoing past the saved state makes that state unreachable. `MainWindowViewModel.SaveAsync`
takes a snapshot of the history before it calls the service, so that edits made while the file is
written are not declared saved. Closing a tab or the window asks for every document that is new or
modified (`IConfirmationService.ConfirmCloseUnsavedAsync`).

**Saving an opened file** is in Core ([ADR 0015](../decisions/0015-lossless-save-through-updatestring.md)).
`DeviceDocument` keeps the text it was read from and a `SourceEncoding` (encoding, byte-order
mark). `SaveAsync` asks EdsDcfNet for `UpdateString(originalText, model)`, which changes only
the lines that carry a difference, encodes the result with the remembered encoding (a character it
cannot hold is `DeviceDocumentError.UnencodableText`; nothing is written), writes it to a temporary
file beside the target and replaces the target, which stays as `<name>.bak`. In the Mac App
Store's sandbox both go to folders the application may write to (ADR 0059). Identical bytes: no
write, no backup. When the document's own file no longer holds what was read or last saved (compared by
SHA-256), the save fails with `DeviceDocumentError.ChangedOnDisk`, touches nothing, and the window offers
"Save As…". The corpus (`TestData/roundtrip`) proves it for every file in it. The
rewriting writer is never a fallback. Opened XDD and XDC go the same way; their updated text is
read back and compared with the model before it is written, and `EditRules` withholds the editors
whose change XML would not keep.

---

## 9. Architecture decisions

| ADR | Decision |
| --- | --- |
| [0001](../decisions/0001-avalonia-as-ui-framework.md) | Avalonia as the UI framework |
| [0002](../decisions/0002-versioning-and-releases.md) | Versions from Conventional Commits with semantic-release; GitVersion names CI builds |
| [0003](../decisions/0003-edsdcfnet-as-domain-model.md) | EdsDcfNet's model is the domain model; no mapping layer |
| [0004](../decisions/0004-localization.md) | Localization with resource files and a run-time localizer |
| [0005](../decisions/0005-three-layer-structure.md) | Core / Presentation / App, with the layering enforced by tests |
| [0006](../decisions/0006-object-table-without-a-data-grid.md) | The object table is a virtualized list; sorting and filtering live in the view model |
| [0007](../decisions/0007-source-pane-as-a-line-list.md) | The source pane is a virtualized list of lines, not a text editor control; selection is linked by a section map |
| [0008](../decisions/0008-problems-panel-one-list.md) | The problems panel is one list of findings from the model validation and the raw-text validator, computed once per validation; grouping is a flat list with header rows |
| [0009](../decisions/0009-reports-as-plain-model-and-four-writers.md) | A report is a plain model plus four pure writers in Core; the format is chosen by the file extension; reports are English and never touch device files |
| [0010](../decisions/0010-shared-validation-path-and-folder-summary.md) | One Core path from a document to its findings, shared by the document tab and the folder scan; the folder summary has its own report shapes (its place in the window: ADR 0011) |
| [0011](../decisions/0011-one-active-view.md) | One active view (documents, folder validation, later also the comparison) instead of parallel page flags; the activity rail switches it |
| [0012](../decisions/0012-rule-configuration-from-the-library.md) | The per-project rule configuration comes from EdsDcfNet's own reader; the application adds no parser or glob matcher |
| [0013](../decisions/0013-store-package-version.md) | The first release is 1.0.0; the Microsoft Store package carries the application's version, computed in one function |
| [0014](../decisions/0014-plain-language-rule-texts.md) | Plain-language texts for findings live in the studio, per rule code, in their own resource family, with optional texts per cause; fallback to the catalogue's title and the raw message; a tripwire test against the catalogue |
| [0015](../decisions/0015-lossless-save-through-updatestring.md) | Opened files are saved through the library's `UpdateString`; the studio owns encoding and byte-order mark; temporary file plus `.bak`; no fallback to the rewriting writer; XDD/XDC updated text is read back and compared |
| [0016](../decisions/0016-edit-history.md) | Edits are commands on a per-document history in Presentation; "modified" is the position against the saved position; the model is changed in place and everything that shows it is refreshed |
| [0017](../decisions/0017-object-lists-and-structure-changes.md) | The studio maintains the object lists, `SubNumber` and sub-index 0 when objects and sub-objects are added or removed; sub-objects of a compact object are changed after an explicit expansion |
| [0018](../decisions/0018-findings-follow-unsaved-changes.md) | While there are unsaved changes, findings, line numbers and the source pane follow the text a save would write; findings new since the last save are marked; Save is never blocked |
| [0019](../decisions/0019-selected-rows-and-primary-entry.md) | The table and the tree select several rows; one of them is the primary entry that everything else follows; a change of several rows is one command |
| [0020](../decisions/0020-quick-fixes.md) | A quick fix is offered only where one repair is obvious, and only after it was tried on the text a save would write |
| [0021](../decisions/0021-dcf-derived-as-a-new-document.md) | A DCF is derived from the model of the open EDS as a new document; `$NODEID` values are evaluated and follow a later change of the node-ID |
| [0022](../decisions/0022-conversion-reports-its-losses.md) | A conversion makes a new document and reports its losses from a read-back comparison, not from a list of rules |
| [0023](../decisions/0023-comparison-by-meaning.md) | Two files are compared by meaning, not by line: objects on the model, other sections in canonical text; what a format cannot say is no difference; a third view of the rail |
| [0024](../decisions/0024-differences-taken-over-and-checked.md) | A difference is taken over as an edit of the document that changes, after trying that a save would keep it; undo from the comparison; XDD/XDC take objects only |
| [0025](../decisions/0025-zoom-of-the-whole-interface.md) | The zoom scales the whole interface by a layout transform, so a large zoom behaves like a smaller window |
| [0026](../decisions/0026-guided-setup-on-one-page.md) | The guided setup of a new device is one page on which every entry has a valid default; an existing EDS can be the template |
| [0027](../decisions/0027-object-groups-are-eds-files.md) | An object group is an ordinary EDS file, and inserting objects is a take-over; nothing is replaced |
| [0028](../decisions/0028-profile-objects-from-the-validation-rules.md) | What a profile requires comes from the library's validation rules, the names of missing objects from the templates |
| [0029](../decisions/0029-manual-as-pdf-in-every-package.md) | The user manual is a PDF per language, committed and part of every package |
| [0030](../decisions/0030-names-keyboard-and-contrast-are-tested.md) | Rows say themselves to a screen reader; names, reach of the keyboard and contrast are tested on every screen |
| [0031](../decisions/0031-the-tree-creates-only-the-rows-in-sight.md) | The object tree creates only the rows in sight, with an own panel; an opened file is shown first and checked after that |
| [0032](../decisions/0032-macos-signature.md) | The macOS bundle is signed and notarized in a job of its own; its native libraries lie beside the executable. |
| [0033](../decisions/0033-linux-appimage.md) | Linux gets an AppImage before a Flatpak; it wraps the executable of the archive |
| [0034](../decisions/0034-node-id-formulas-for-every-node.md) | `$NODEID` formulas are judged for every node-ID in a view of their own; a formula without a result for the node of a DCF is a warning beside the node-ID |
| [0035](../decisions/0035-where-used-and-references-left-behind.md) | One place in Core knows what names an object; it feeds "Where used" and the warning about references that a move or removal leaves behind |
| [0036](../decisions/0036-dcf-checked-against-its-eds.md) | A DCF is checked against the EDS that `LastEDS` names or the user chooses, an XDC against its XDD; the check is part of the validation |
| [0037](../decisions/0037-pdo-simulator.md) | The PDO simulator reads frames without a CAN adapter; a counterexample is searched for among frames with a single bit set, which misses none; test cases are a JSON file beside the device description |
| [0038](../decisions/0038-compatibility-rates-the-comparison.md) | The compatibility check rates the rows of the comparison; the rules belong to EdsDcfNet |
| [0039](../decisions/0039-dcf-migration.md) | A DCF is migrated by value from three files into a new document; what the files cannot say is decided or stated in a rule file beside the new EDS |
| [0040](../decisions/0040-srdo-view.md) | SRDOs have a view of their own: both frames, a check of the file and the calculated signature; it is stated everywhere that this is no safety assessment |
| [0041](../decisions/0041-editing-srdos.md) | SRDOs are edited by pairs; a signature that was right is calculated anew within each change, one that was wrong is written on purpose only |
| [0042](../decisions/0042-compatibility-for-machines.md) | The compatibility is rated for the configuration of each machine that is added; the machine changes the rating, never the differences |
| [0043](../decisions/0043-migration-of-several-configurations.md) | Several configurations are migrated in one list, each with its own decisions; written beside the old files, replacing none; an XDC goes with XDD files |
| [0044](../decisions/0044-scaling-and-units-in-the-simulator.md) | The PDO simulator applies the scaling and units that a parameter of an XDD or the objects of a device profile state, beside the raw values and in the comparison; test cases stay raw |
| [0045](../decisions/0045-devices-of-a-folder-as-a-network.md) | The folder validation compares the configurations of a folder as devices of one network; a conflict is no finding of a file |
| [0046](../decisions/0046-offline-import-profiles.md) | What parsers and vendor tools are known to make of a file comes from an embedded snapshot pinned to one commit; no importer runs, and no hint is a finding of the validation |
| [0047](../decisions/0047-copied-objects-and-replaced-texts.md) | Copied objects are EDS or DCF text beside the addresses and are pasted without replacing any; search and replace lists every change before it is made |
| [0048](../decisions/0048-pdf-for-every-report.md) | Every report for people is also a PDF, written by the App layer from one plain document |
| [0049](../decisions/0049-target-matrix-and-reports.md) | All target profiles are compared in one matrix from one snapshot of the document; without evidence a cell stays unknown |
| [0050](../decisions/0050-website-languages.md) | The homepage uses static language pages and browser preference detection at the root |
| [0051](../decisions/0051-review-and-examples.md) | Review tabs protect the supplied file and examples open as fresh working copies |
| [0052](../decisions/0052-device-analysis.md) | The CAN-ID view, the identity card and the device and supplier reports share one analysis of the current model; a report judges the file, never the device |
| [0053](../decisions/0053-identity-sync.md) | A difference between the header and object 0x1018 is corrected field by field, on the side the user chooses, as one step of the history |
| [0054](../decisions/0054-network-allocation.md) | The CAN-ID allocation of a network is kept from the folder scan and says what was read then |
| [0055](../decisions/0055-view-bar.md) | Every view of a document has a name in one bar and one is shown at a time; exports and reuse are two menus |
| [0056](../decisions/0056-one-search.md) | One search finds objects and functions, functions also by other words, and says why one cannot run; the list filter stands above the list |
| [0057](../decisions/0057-named-commands.md) | The rail has names; the menu is built once and shown as the macOS menu bar or behind a button; the selected object has an "Actions" button |
| [0058](../decisions/0058-macos-disk-image.md) | The signed macOS bundle also comes as a disk image, signed and notarized itself; the archive stays |
| [0059](../decisions/0059-mac-app-store.md) | The Mac App Store variant is the same application in the sandbox; access to files and folders is kept as bookmarks, and saving replaces the file from a folder of the system |
| [0060](../decisions/0060-dbc-export.md) | The PDOs of a device are exported as a DBC file: only those in use, names with the object's address, a node-ID asked for where the file has none |
| [0061](../decisions/0061-dbc-of-a-network.md) | The devices of a network become one DBC file: a frame is one message of its sender, the devices that map it are its receivers |
| [0062](../decisions/0062-documentation-website.md) | The documentation website has one page per chapter of the manual, generated from the same text |
| [0063](../decisions/0063-no-update-check.md) | The application does not look for updates; the Help menu opens the page of the latest release in the browser, except where a store updates it |
| [0064](../decisions/0064-compare-with-a-dbc-file.md) | The PDOs of a device are compared with an existing DBC file by identifier and bits; what changes a value is a difference, the rest a note |
| [0065](../decisions/0065-winget-and-chocolatey.md) | Chocolatey installs the released archive, WinGet waits for an installer; a workflow tries both packages on Windows |
| [0066](../decisions/0066-windows-installer.md) | Every release has a Windows installer per architecture, made from the archive with Inno Setup; the WinGet manifests describe it |

---

## 10. Quality requirements

### 10.1 Quality tree

```mermaid
mindmap
  root((Quality))
    Usability
      Learnability
      Efficiency for experts
      Accessibility
    Correctness
      Faithful display
      Lossless round trip
      Trustworthy validation
    Portability
      Three operating systems
      Two CPU architectures
    Internationalization
      Eight languages
      Run-time switching
    Maintainability
      Rules as tests
      Few dependencies
      Automated releases
    Security
      Untrusted input
      Verifiable builds
```

### 10.2 Quality scenarios

| ID | Quality | Scenario | Measure | Status |
| --- | --- | --- | --- | --- |
| QS-1 | Usability | A first-time user starts the application and wants to see the objects of an EDS they received. | Without instructions: file open and an object's details visible in under 60 s. | M0 ✔ (welcome state, drag and drop) |
| QS-2 | Usability | An experienced user looks up object 0x6040. | Keyboard only, under 5 s: focus search, type `6040`, read. | M1 ✔ (command palette, search) |
| QS-3 | Usability | The user switches the language while a file is open. | All visible text changes at once; document, selection and scroll position are unchanged; no restart. | M0 ✔ (tested) |
| QS-4 | Correctness | A user opens a file and saves it without changes. | The saved file is byte-identical. | M3 ✔ (tested on the corpus) |
| QS-5 | Correctness | A user changes one default value and saves. | A text diff shows exactly one changed line (plus maintained modification date and time). | M3 ✔ (tested on the corpus) |
| QS-6 | Correctness | A file has a problem the validator knows. | The finding names the object, states the rule and its source, and suggests a remedy. | M2 ✔ for findings with a rule code; most findings of the model validation have none |
| QS-7 | Portability | The same file is opened on Windows, Linux and macOS. | Identical content and layout apart from fonts and window chrome; the whole test suite passes on all three. | M0 ✔ (CI) |
| QS-8 | Performance | A device description with 5 000 objects is opened. | Visible and scrollable in under 1 s on a five-year-old laptop; search results within 100 ms of a keystroke. | M7: compiled ahead of time, as the release packages are, it takes 0.7 to 0.9 s for an EDS and 0.4 to 0.6 s for an XDC from the open to the first picture, with a generated file (EDS 1.9 MB, 14 000 entries) on a cloud machine, not on such a laptop; a search keystroke takes about 65 to 100 ms ([ADR 0031](../decisions/0031-the-tree-creates-only-the-rows-in-sight.md)) |
| QS-9 | Internationalization | A ninth language is added. | Only a new `Strings` and `RuleTexts` file and one line in `AppLanguages`; the tests then enforce its completeness. | M0 ✔ by design |
| QS-10 | Maintainability | A change makes a view model use an Avalonia type. | The build fails on the pull request. | M0 ✔ |
| QS-11 | Maintainability | A new UI text is added in English only. | The build fails on the pull request. | M0 ✔ |
| QS-12 | Security | A crafted XDD references an external entity. | No network or file access happens; the file is reported as malformed. | Met by EdsDcfNet's hardened XML reader; guarded by `ExternalEntityTests` |
| QS-13 | Security | A user wants to check a download. | Checksum and provenance verification each take one documented command. | ✔ since 1.0.0 |
| QS-14 | Accessibility | A user operates the application with keyboard and screen reader. | Every function reachable by keyboard; controls expose names and roles; WCAG AA contrast in both themes. | M7 |

---

## 11. Risks and technical debt

| # | Risk or debt | Consequence | Mitigation |
| --- | --- | --- | --- |
| R1 | **Single maintainer.** | Progress and fixes depend on one person's spare time. | Small scope; automated releases; documentation and guard rails that let others — and coding agents — contribute safely. |
| R2 | **Round-trip fidelity beyond the corpus is unproven.** Lossless saving (Q2) depends on `UpdateString` across the variety of real-world files; `UpdateString` of XDD and XDC can leave a value out without an error. | The central promise of the editor could fail on some files. | The corpus is in place and every file in it round-trips (section 8.8); `UpdateString` checks itself and throws instead of writing a wrong file; grow the corpus with real files, fix gaps in the library; XML text is read back and compared before it is written. |
| R3 | **Findings without a rule code are English-only.** The studio has plain texts in all eight languages per rule code (ADR 14); most findings of the model validation carry no code. | Those findings show only the library's English sentence, without explanation or advice. | Rule codes for them in EdsDcfNet; the texts then follow in the application. |
| R4 | **Translations are unreviewed.** All non-English text was drafted with AI assistance. | Wrong or unidiomatic terms, especially for CANopen vocabulary in Chinese, Korean and Japanese. | Native-speaker review, open in M7; easy correction path (`fix(i18n)`). |
| R5 | **Large object dictionaries.** Tree and table are recomputed on every search keystroke and filter change; the entry view models are created once per document. | Sluggish with thousands of objects (QS-8). | Table and tree create only the rows in sight, the editors of an entry are made when it is selected, and the first validation runs after the file is shown ([ADR 0031](../decisions/0031-the-tree-creates-only-the-rows-in-sight.md)); `LargeFileViewTests` guard the tree with a generated 5 000-object file. The check after an edit of a large file runs in the background, so that an edit takes 30 to 40 ms and its findings follow about 0.3 s later. Open: a save still takes 0.35 s (EDS, DCF) to 0.4 s (XDD, XDC) for a file of that size, most of it in `UpdateString`. |
| R6 | **Avalonia major versions.** The UI framework ships breaking changes between majors. | Migration effort, usually confined to the App project. | The layering keeps Avalonia out of two of three projects; views are thin. |
| R7 | **The object table is a plain list.** It has no column resizing or reordering ([ADR 0006](../decisions/0006-object-table-without-a-data-grid.md)). | Long names and values are cut off with an ellipsis; the full text is in the inspector. | Move to the open `DataGrid` when resizing is asked for; sorting, filtering and selection live in the view model and stay as they are. |
| R8 | **Unsigned executables** (Windows archives). | SmartScreen warnings deter exactly the cautious users the tool is for. | The Microsoft Store package is signed by the Store, the macOS application by Developer ID and notarized; signing of the Windows archives with M7 (Distribution). Checksums and provenance are available since the first release. |
| R9 | **EdsDcfNet 2.0.** A major version of the library is in beta. | API changes in the type the whole application is built on (ADR 3). | Stay on the stable 1.x line; migrate once in a dedicated pull request when 2.0 is stable. Core is the only project that calls the library's entry points. |
| R10 | **Crash reports stay with the user.** | An unexpected exception leaves a local report, but the project learns of it only when the user passes it on. | Accepted: no telemetry. The About panel offers the report beside the link to the issue tracker (section 8.5). |
| R11 | **Name proximity** to "Open EDS Studio", an unrelated project in the same field. | Confusion in search results. | Always write "EdsDcf Studio"; the tie to EdsDcfNet in name and description. See [COMPARISON.md](../COMPARISON.md). |
| R12 | **Templates are starting points, not conformance.** The profile templates contain the objects a minimal device of that profile needs; real devices need more, and the identity is a placeholder (vendor-ID 0). | A user could ship a template almost unchanged. | The template text says what it contains; the guided setup asks for the identity and names the holder of the vendor-ID; the profile view lists what the profile requires and what is missing. A vendor-ID of 0 is a warning in EDS and DCF (`MND006`). |

---

## 12. Glossary

| Term | Meaning |
| --- | --- |
| **CANopen** | Communication protocol and device profile family for CAN-based embedded networks, specified by CAN in Automation. |
| **CiA** | CAN in Automation e. V., the organization that maintains the CANopen specifications. |
| **CiA 301** | CANopen application layer and communication profile; defines the object dictionary. |
| **CiA 306** | Specification of the EDS and DCF file formats (INI syntax). |
| **CiA 311** | Specification of the XML device description formats XDD and XDC. |
| **EDS** | Electronic Data Sheet. Describes a device *type*: its objects, their types, defaults and limits. |
| **DCF** | Device Configuration File. An EDS plus the configuration of one *node*: node-ID, bit rate, configured values. |
| **XDD / XDC** | XML Device Description / XML Device Configuration — the CiA 311 counterparts of EDS and DCF. |
| **Device description** | In this documentation: any of the four formats. |
| **Object dictionary (OD)** | The table of all data and parameters of a CANopen device, addressed by index and sub-index. |
| **Object** | An entry of the object dictionary, addressed by a 16-bit index. |
| **Sub-object** | An element of an ARRAY or RECORD object, addressed by an 8-bit sub-index. |
| **Area** | An index range of the object dictionary with a defined purpose: communication profile (0x1000–0x1FFF), manufacturer-specific (0x2000–0x5FFF), standardized device profile (0x6000–0x9FFF). |
| **Object type** | The kind of an object: VAR, ARRAY, RECORD, DOMAIN, DEFTYPE, DEFSTRUCT. |
| **Access type** | Who may read or write an object: `ro`, `wo`, `rw`, `rwr`, `rww`, `const`. |
| **PDO** | Process Data Object. Up to 8 bytes of process data sent without protocol overhead; which objects it carries is its *mapping*. |
| **SDO** | Service Data Object. Confirmed access to any object dictionary entry over the bus. |
| **Node-ID** | Address of a device in a CANopen network, 1–127. |
| **Commissioning** | The `[DeviceComissioning]` section of a DCF: node-ID, node name, bit rate, network. (The misspelling is the standard's.) |
| **Device profile** | A CiA specification of the objects a class of devices offers, e.g. CiA 401 (I/O), CiA 402 (drives), CiA 404 (measuring devices), CiA 406 (encoders), CiA 408 (hydraulic valves). |
| **Round trip** | Reading a file and writing it back. *Lossless*: the result equals the original. |
| **EdsDcfNet** | The .NET library this application is built on; reads, writes and validates all four formats. |
| **MVVM** | Model–View–ViewModel; the UI pattern used here. |
| **Compiled binding** | An Avalonia binding checked and resolved at build time. |
| **Headless platform** | Avalonia running without a window system, for tests. |
| **SBOM** | Software Bill of Materials — a machine-readable list of a product's components. |
| **Provenance (SLSA)** | A signed statement of where and how an artifact was built. |
| **Conventional Commits** | A commit message convention (`feat:`, `fix:`, …) from which the release version is derived. |

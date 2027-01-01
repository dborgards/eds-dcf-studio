# Roadmap

Where EdsDcf Studio is going, in the order it is meant to get there. A milestone is a state of the
product a user can tell apart from the previous one — not a time box. There are no dates here on
purpose: this is a single-maintainer project, and a date nobody can vouch for is worse than none.

Version numbers follow from the commits ([ADR 0002](decisions/0002-versioning-and-releases.md)), so
the table names a version only for what is released. The first release is 1.0.0, because the
Microsoft Store accepts no version that starts with 0
([ADR 0013](decisions/0013-store-package-version.md)): 1.0 means "first release", not "everything on
this page". From it on, a change that makes a user act after updating raises the major version.

| Milestone | First released | The user can… | Status |
| --- | --- | --- | --- |
| [M0 Foundation](#m0--foundation) | 1.0.0 | open a file or start a new device, and look at it in their language | **done** |
| [M1 Viewer](#m1--viewer) | 1.0.0 | answer any question about a file without a text editor, and find every function | **done** |
| [M2 Validator](#m2--validator) | 1.0.0 | find out what is wrong with a file, and why, and judge a file somebody else supplied | **done** but for what waits on EdsDcfNet |
| [M3 Editor](#m3--editor) | 1.1.0 | change a file and trust the result | **built** but for the open points listed there |
| [M4 Compare](#m4--compare) | 1.1.0 | see what differs between two files, and what it means for the machines that use the device | **done** |
| [M5 PDO mapping](#m5--pdo-mapping) | 1.1.0 | build and check PDO and SRDO mappings visually | **done** but for the open points listed there |
| [M6 Create](#m6--create) | 1.1.0 | build a complete new device, guided, from a profile or an existing device | **built** but for the open points listed there |
| [M7 Distribution](#m7--distribution) | in parts since 1.0.0 | install it like any other application and rely on it | **in progress**: the Microsoft Store, Chocolatey, the signed macOS disk image and the AppImage are there, and so are the manual and the documentation site; open are WinGet, the Mac App Store and a signature for Windows |

The milestones kept growing after their first release. Each point is described in its milestone below.

**Released in 1.3.0**

- M2: a configuration checked against its EDS or XDD, a folder checked as one network, profile checks
  and findings with their line in XDD and XDC, target compatibility, reports as PDF
- M3: Where used and the warning about references left behind, `$NODEID` formulas for every node-ID,
  changes of several objects at once, search and replace, DOMAIN and DEFTYPE, the conversion report
  as a file
- M4: compatibility rating, also for concrete machines, and the migration of configurations
- M5: the PDO simulator with scaling and units, and the SRDOs of CANopen Safety
- M6: copy and paste of objects

**Released in 1.4.0**

- M1: a bar that names every view of a file, one search for objects and functions, names and buttons
  for what was an icon or a context menu; files opened for review only, and examples to try
- M2: all CAN-IDs of a device and of a network, bit rates compared across a network, CAN-ID problems of
  XDD and XDC as findings, the report for the acceptance of a supplied file, the device archive as JSON
- M3: differences between the file's identity and object 1018h corrected in one step, default values and
  limits of several rows, regular expressions in find and replace, DEFSTRUCT, "Save As" in the counterpart
  format, MPDO lists that follow a moved object
- M5: an overview of all PDOs with their use and state, the order of the pairs of an SRDO
- M7: the website in all eight languages

**Released in 1.5.0**

- M7: the macOS application as a disk image, and a variant that works in the sandbox of the Mac App Store

**Built after 1.5.0, part of the next release**

- M1: closing a changed document offers to save it, and a changed example is saved to a place of its own
- M2: conflicts between the devices of a folder counted in its totals, a DCF and an XDC of one device that
  contradict each other, reports that say when they describe unsaved changes
- M3: order code and revision number of an XDD or XDC; members and data types that follow a moved DEFTYPE
- M5: the PDOs of a device or a whole network as a DBC file with value ranges, a comparison with a DBC file
  that is there already, and the SRDO signatures of a file without a node-ID
- M7: a Windows installer, faster validation and editing of large files, and the way to the latest release in the
  Help menu

Independent of a release, the documentation site and the Chocolatey package are online.

## What is open

The points without a tick, and the *Open* notes most likely to be missed, in one place. The order is
that of the milestones, not a promise.

- **Waits on EdsDcfNet** ([M2](#m2--validator)): rule codes for the findings that have none, and
  profile checks for further profiles
- **C# through CanKit.Pro** ([candidate](#use-in-net-with-cankitpro--candidate-any-time-after-m3)):
  the project snippet and the preview of the generated code
- **Installation** ([M7](#m7--distribution)): the first submission to WinGet, Apple's review
  for the Mac App Store, a signature for Windows. Flatpak is not planned for now
- **For everybody** ([M7](#m7--distribution)): translations reviewed by native speakers, a test with
  Narrator and NVDA, the inspector folding away under a large zoom

What is deliberately *not* on this list is in
[COMPARISON.md](COMPARISON.md#what-edsdcf-studio-is-not).

## Guiding order

Three rules decide what comes before what:

1. **Read before write.** A viewer that is right is useful on its own and is the foundation every
   editing feature is checked against. An editor that corrupts one file loses the user for good.
2. **The library first.** Anything about the file formats themselves is built in
   [EdsDcfNet](https://github.com/dborgards/eds-dcf-net) and consumed here. The application is
   also the library's most demanding test.
3. **Each milestone ships.** Every milestone ends in a release a user would install for that
   feature alone.

## M0 — Foundation

*Done. This is the state of the repository after the initial scaffold.*

- [x] Solution in three layers (Core, Presentation, App) with the layering enforced by tests
- [x] Open EDS, DCF, XDD and XDC — file dialog, drag and drop, command-line argument
- [x] **New** from a device specification: CiA 301 generic device, CiA 401 I/O module, CiA 402
      drive, CiA 404 measuring device, CiA 406 encoder, CiA 408 hydraulic valve — each a valid device with the objects the profile requires
- [x] Save a new device as EDS or XDD (opened files are saved by M3's lossless path in Core)
- [x] Object dictionary tree grouped by CiA 301 area, with sub-objects
- [x] Search by index, name and sub-object name
- [x] Object details; device summary; commissioning data for DCF and XDC
- [x] Model validation on open, with error and warning counts
- [x] UI text in eight languages, switchable at run time, default follows the system
- [x] Light, dark and system theme, switchable at run time, default follows the system
- [x] Language and theme survive a restart
- [x] Command bar with icons; theme and language chosen from icon menus (flag and language name)
- [x] About panel: version, commit, EdsDcfNet and Avalonia versions, runtime, platform — one click
      copies them for a bug report; links to source, issues and sponsoring
- [x] Object areas colour-coded throughout
- [x] Application icon: Windows executable, window icon on Windows and Linux, macOS application
      bundle, mark in the application
- [x] CI on Windows, Linux and macOS; headless view tests
- [x] Release pipeline: semantic-release, six platform archives, checksums, SBOM, provenance
- [x] Architecture documentation (arc42), ADRs, comparison, this roadmap

## M1 — Viewer

*Done. Goal: nobody needs to open the file in a text editor to answer a question about it.*

The shell and navigation of the [target design](design/README.md) arrive here.

- [x] Application shell from the design: document tabs, inspector, status bar
- [x] Several documents open at once; recent files
- [x] Reopen the last session: open files, the one in front and tree or table per file
- [x] Object table as an alternative to the tree: sortable columns, multi-column filter
- [x] Filters: access type, PDO-mappable, object type, "has a configured value", area
- [x] Every section of the file is visible: `FileInfo`, `DeviceInfo` (incl. baud rates and boot-up
      flags), `DummyUsage`, `Comments`, supported modules, dynamic channels, tool sections, and
      sections the library does not interpret
- [x] Raw view: the file's text beside the structured view, selection in sync both ways (EDS and
      DCF; XDD and XDC show their text only, without a link to the selection), with the findings
      of the raw-text validator marked at their lines
- [x] Values in context: hexadecimal and decimal, `$NODEID` expressions resolved for DCF, bit
      length and value range from the data type
- [x] Command palette and keyboard navigation for everything (go to index: type `1018`)
- [x] One search for objects and functions (Ctrl/⌘ K): it also finds a function by other words for it,
      and says why one cannot be used at the moment; the filter of the object list stands above the
      list ([ADR 0056](decisions/0056-one-search.md))
- [x] A bar that names every view of a file — overview, PDOs, SRDOs, CAN-IDs, profile, node-IDs, target
      systems, source — with one menu for all exports and one for what can be made of the file
      ([ADR 0055](decisions/0055-view-bar.md))
- [x] Names on the activity rail, a menu button on Windows and Linux with the entries of the macOS menu
      bar, and an "Actions" button at the selected object ([ADR 0057](decisions/0057-named-commands.md))
- [x] Open a file for review: its tab cannot change or save it. And seven example projects, opened as
      fresh copies ([ADR 0051](decisions/0051-review-and-examples.md))
- [x] Copy as: index, `index:sub`, CSV row, Markdown row
- [x] Mandatory-object check: 1000h, 1001h and 1018h, names, data types and the mandatory file
      and device entries are part of validation
- [x] Platform polish: native menu bar on macOS; file associations for the macOS bundle and, as
      files to register, for Linux. The Windows association comes with the Store package and the installer (M7);
      "Open with" works already
- [x] Bundled monospaced typeface, so indices look the same on every platform

A separate metadata panel was planned here and dropped: the file overview shows every section
already.

The raw view takes its line findings from EdsDcfNet's `CanOpenIniValidator`, the line-aware pass
behind `edsdcf-check`. In an XDD or XDC the studio finds the line of a finding itself, from the
place in the model that the finding names.

The activity rail, planned for M1, waited for a second view to switch to; it arrived with the
validator, in M2 ([ADR 0011](decisions/0011-one-active-view.md)).

## M2 — Validator

*Done but for what waits on EdsDcfNet. Goal: the fastest way to learn what is wrong with a device
description — and what to do about it.*

Since the CiA EDS checker is no longer available as a stand-alone tool, this is the feature most
likely to bring people to the application.

- [x] Activity rail, once there is a second view to switch to (moved from M1): documents and folder
      validation ([ADR 0011](decisions/0011-one-active-view.md))
- [x] Problems panel: group by severity, rule or object; filter; jump to the object and to the line
- [x] Each finding explains itself: the rule it comes from and the clause of CiA 306 / 311 / 301
- [x] What would fix a finding: plain title, explanation and advice for every rule of the catalogue,
      kept in the studio ([ADR 0014](decisions/0014-plain-language-rule-texts.md)); in all eight
      languages
- [x] Texts per cause where one text per rule code is too vague
      ([addendum of ADR 0014](decisions/0014-plain-language-rule-texts.md)). *Open:* only the causes of
      PRF001 and PRF004 have texts of their own; every other cause shows the text of its rule
- [ ] Rule codes for the findings of the model validation that have none, so that they are explained
      too (needs EdsDcfNet)
- [x] Profile checks for CiA 401, 402, 404, 406 and 408, as offered by EdsDcfNet's checker profiles,
      in all four formats
- [ ] Profile checks for further profiles, as EdsDcfNet gains rule sets for them
- [x] Validation as you go: findings shown on the object in the tree and in the details
- [x] Parse diagnostics next to model findings — tolerated deviations in the file's text
- [x] Report export: HTML, Markdown and PDF for humans, SARIF and JSON for pipelines ([formats](reports.md))
- [x] Per-project rule configuration, shared with `edsdcf-check` so the application and CI agree
      ([ADR 0012](decisions/0012-rule-configuration-from-the-library.md))
- [x] Validate a folder: one summary across many files ([ADR 0010](decisions/0010-shared-validation-path-and-folder-summary.md)).
      The summary is the folder validation view, one of the three views of the activity rail
- [x] A DCF is checked against the EDS it is based on, and an XDC against its XDD: other data types,
      missing or additional objects, values outside the limits, another device or revision
      ([ADR 0036](decisions/0036-dcf-checked-against-its-eds.md))
- [x] Compare the configurations of a folder as devices of one network: node-IDs and sent CAN-IDs that
      are used twice, and bit rates that differ
      ([ADR 0045](decisions/0045-devices-of-a-folder-as-a-network.md)). In a pipeline
      `edsdcf-check network` does the same, from EdsDcfNet 1.24.0 on
- [x] CAN-IDs: every identifier a device declares, with a map of the ranges, the object behind it and
      collisions ([ADR 0052](decisions/0052-device-analysis.md)); and the same for all devices of a
      folder ([ADR 0054](decisions/0054-network-allocation.md)). Both export as CSV, JSON and PDF
- [x] Judge a supplied file: a report that says what needs rework, what needs a look and what could not
      be checked, a device report, and an archive of the device and its findings as JSON
      ([ADR 0052](decisions/0052-device-analysis.md)). An assessment of the file, not of the device
- [x] Target compatibility: what six parser versions and eight vendor import paths are known to make
      of an EDS or DCF, with findings that lead to the object
      ([ADR 0046](decisions/0046-offline-import-profiles.md)), and all of them side by side in a matrix
      with a report ([ADR 0049](decisions/0049-target-matrix-and-reports.md)). It works offline from
      recorded observations and starts no importer. *Open:* XDD and XDC have no such profiles

Depends on EdsDcfNet: rule catalogue with stable codes, causes and references. The plain texts are
the studio's own, in all eight languages; the library's titles and messages stay English
([ADR 0014](decisions/0014-plain-language-rule-texts.md)). One gap limits "each finding explains
itself": most findings of the model validation carry no rule code, so the plain texts cannot be
looked up for them. `HelpUri` is empty for all rules today; the application shows a help link as
soon as a rule has one, and more than a third of the rules have no `SpecReference` yet. The profile checks
cover the profiles the library lists as supported, today CiA 401, 402, 404, 406 and 408; for any
other profile it says "not checked". The application reads the profile from the device type, object
1000h (`DeviceProfiles`).

## M3 — Editor

*Goal: change a file and trust the result.* The largest milestone, built in three steps.

**Step 1 — Edit values**

- [x] Edit object and sub-object attributes in place, with input that knows the data type —
      name, default value, limits, access type, PDO mapping and, in a DCF, the configured value,
      in the details panel. Object type and data type came with
      step 2, `ObjFlags` and, in a DCF, `Denotation`, `UploadFile` and `DownloadFile` too
- [x] Undo and redo for every change, unlimited within a session ([ADR 0016](decisions/0016-edit-history.md))
- [x] Save and Save As; unsaved-changes indicator; never overwrite without a backup — Core
      writes through a temporary file and keeps the previous content as `<name>.bak`
      (`SaveAsync`). *Done:* Save for an opened EDS or DCF (Ctrl/⌘ S, button, palette), the mark on
      the tab and in the window title, and the question before a changed or new document is closed, which offers to save it,
      also when the window closes; Save As (Ctrl+Shift+S / ⇧⌘S, menu, palette) for a new document
      and for an opened file, lossless and leaving the original untouched. A name of the
      counterpart format saves a conversion, after a question that lists what it loses
      ([ADR 0022](decisions/0022-conversion-reports-its-losses.md))
- [x] **Lossless round trip**: saving an unchanged file changes nothing; saving a changed file
      changes only what was edited — comments, order, unknown sections and formatting survive.
      *Done* (`UpdateString` of EdsDcfNet, checked against the whole corpus) and used by the
      editor's Save; tests check that one edited value changes its line and the modification date
      and time, and nothing else. *Not editable in XDD and XDC:* a revision number the file has as a text
      (firmware version `V1.04`), file revision, description, `LastEDS` and `LSS_SerialNumber`,
      `rwr`/`rww`, upload and download files, `Denotation` in an XDD, sections taken over in a
      comparison; new lines the library inserts into an XML file are indented as its writer does
- [x] Edit `FileInfo` and `DeviceInfo`; modification date and revision maintained on save.
      `Description`, `CreatedBy`, `ModifiedBy`, `FileVersion`, `FileRevision` and, in a DCF,
      `LastEDS` are edited in the file card; vendor and product name, revision number and order code
      in the device card; vendor and product number, the bit rates, the boot-up and PDO
      capabilities and `LSS_Supported` in the device details. A save that writes a change records
      `ModificationDate` and `ModificationTime`, and Save As records `FileName`. `ModifiedBy`,
      `FileVersion` and `FileRevision` are never changed automatically: whoever maintains the file
      sets them. `[DeviceComissioning]` of a DCF came with step 3.
      Not editable: `CompactPDO` and the CiA 302 flags
- [x] Vendor-ID, product code and revision number of the file header beside those of object 1018h; a
      difference is corrected on the side the user chooses, as one step of the history
      ([ADR 0053](decisions/0053-identity-sync.md))
- [x] The holder of the vendor number, from CiA's list of CANopen vendor-IDs, stands beside it,
      with a note when the file names another vendor. The list ships with the application and is
      refreshed by `eng/update-vendor-list.mjs`; the application does not fetch it.
- [x] Line endings and character set survive a save: a file is written back with the line ending
      (CRLF, LF) and the encoding (ASCII, UTF-8, Windows-1252, UTF-16, or what an XML file declares;
      byte-order mark only if it had one) it was read with, on every platform. A file with mixed line
      endings keeps them where nothing was edited
- [x] New files are written the same way on Windows, macOS and Linux: CRLF and UTF-8 without a
      byte-order mark, for EDS and for XDD (plain ASCII as long as the text allows it), tested on
      bytes. A new DCF comes from "Create DCF…" (step 3), a new XDC from converting a DCF; both are
      written the same way
- [x] Read Windows-1252 where an EDS or DCF is neither marked nor UTF-8, so that `€` and
      typographic quotes show as they were meant; the file card names the encoding a file was
      read with and says when it was assumed
- [x] Round-trip corpus with CRLF, LF, mixed endings, byte-order marks and Latin-1 files, kept
      as binary in Git so that normalisation cannot hide a difference — in
      `tests/EdsDcfStudio.Core.Tests/TestData/roundtrip/`, with a table of what the library's writer
      changes today (`RoundTripCorpusTests`)

**Step 2 — Edit structure**

- [x] Add, duplicate, move and remove objects and sub-objects; the `MandatoryObjects`,
      `OptionalObjects` and `ManufacturerObjects` lists follow automatically. *Done:* add,
      duplicate, move and remove objects, and the same for sub-objects (a sub-object is moved to
      another sub-index of its object, and duplicated to the next free one; a sub-object can also be
      added at a chosen sub-index by typing `index:sub-index` into the add form), with undo and lossless
      save of an opened EDS or DCF; the lists, `SubNumber` and sub-index 0 follow
      ([ADR 0017](decisions/0017-object-lists-and-structure-changes.md)). An object stored with
      `CompactSubObj` is expanded into single sub-objects by a command of its own, one step of the
      history; its sub-objects are then changed like any other, and a compact VAR becomes an ARRAY.
      New objects are VAR, ARRAY, RECORD, DOMAIN, DEFTYPE or DEFSTRUCT, whose members name
      their data type. *Open:* a compact
      object with a member without data type cannot be expanded; `CompactPDO` stays as it is; moving an
      object for whose index the file has sections that EdsDcfNet keeps as text (other than plain
      object links); the comment lines of a moved section, those directly above its header included,
      are not carried to its new place.
      1000h, 1001h and 1018h cannot be moved, on purpose. *Done as well:* PDO mapping entries
      (1600h–17FFh, 1A00h–1BFFh), SRDO mapping entries (1381h–13C0h), entries of MPDO lists (1FA0h–1FFFh), members of a DEFSTRUCT, `DataType`, `InvertedSRAD` and object links
      that name a moved object or sub-object follow in
      the same step ([ADR 0017](decisions/0017-object-lists-and-structure-changes.md)). *Open:* a
      link that the file does not write as `0x` and four upper-case digits (`8192`, `0x200a`), and
      the links of a section with a gap in its numbers or an entry EdsDcfNet cannot read, are not
      updated, because `UpdateString` writes a changed link only in that spelling and cannot write
      such a section at all; default values of a mapping parameter or list stored with `CompactSubObj`;
      `$NODEID` expressions; a block of an MPDO list when one of its sub-objects moves; other places that
      name an index (`[DynamicChannels]` ranges, the sections of modules). *Done:* what does
      not follow is named in the form before the move and in a card after it, until it is corrected
      ([ADR 0035](decisions/0035-where-used-and-references-left-behind.md))
- [x] Where used: the details of an object list every place of the file that names it — PDO and SRDO
      mappings, MPDO lists, object links, `InvertedSRAD`, dynamic channels, modules — and lead there
      ([ADR 0035](decisions/0035-where-used-and-references-left-behind.md)). Removing an object that is still
      used shows the places that name it, like a move, and so does a take-over from the comparison or a
      change of the object type. Places in sections without an object lead to their line in the source
      text
- [x] Change the object type and the data type of an object, and its remaining attributes
      (`ObjFlags`, denotation, …): sub-objects appear or go with the object type, and default
      value and limits must fit the new data type. *Done:* the data type of a VAR, of the elements
      of an ARRAY (all together) and of a sub-object of a RECORD; the object type between VAR,
      ARRAY and RECORD, also with several elements, and between VAR and DOMAIN; values the new data type does not take are removed
      ([ADR 0017](decisions/0017-object-lists-and-structure-changes.md)). *Done:* the two bits of
      `ObjFlags` (also for several selected rows) and, in a DCF, `Denotation` and, for DOMAIN
      objects, `UploadFile` and `DownloadFile`; `ParamRefd` in a DCF, `SRDOMapping`, `InvertedSRAD`
      and `ObjectLinks` ([ADR 0041](decisions/0041-editing-srdos.md)). *Open:* `ObjFlags` of a sub-object of an object stored with
      `CompactSubObj` and `Denotation` of its sub-index 0 cannot be changed until the object is
      expanded; the object type and data type of objects
      stored with `CompactSubObj` until they are expanded; the search does not offer these changes
- [x] Guard rails: a change that would make the file invalid is shown as such before it is saved —
      findings, line numbers and the source pane follow the text a save would write, findings new
      since the last save are marked, and a change that cannot be written is announced
      ([ADR 0018](decisions/0018-findings-follow-unsaved-changes.md)). Save is not blocked. A
      report of a modified document says that it has unsaved changes
- [x] Quick fixes from the problems panel for findings with one obvious repair: `SubNumber`,
      sub-index 0, `$NODEID` not first, and entries of the object lists that are double or in the
      wrong list ([ADR 0020](decisions/0020-quick-fixes.md)). Most other rules have no single repair,
      or one the library cannot write (list counts, unlisted sections, keys it does not write back).
      There is no "fix all"
- [x] Multi-select editing: set access type or PDO mapping for many objects at once — in the
      object table and the tree, as one step of the history
      ([ADR 0019](decisions/0019-selected-rows-and-primary-entry.md)). The two bits of `ObjFlags`
      can be set the same way, and several rows can be saved as an object group (M6). In a DCF or XDC
      the configured value of all rows can be set to one value, to the default value of each, changed
      by a factor and an offset, or removed. Default value, low and high limit can be set to one value or
      removed the same way. Several objects can be removed, duplicated, moved (the
      others keep their distance from the first) and renamed by a pattern. *Open:* moving sub-objects of several objects together
- [x] Search and replace in names and values, in the whole file or the selected rows, with a preview
      of every change, also by a regular expression with groups
      ([ADR 0047](decisions/0047-copied-objects-and-replaced-texts.md)). *Open:* patterns with references
      back or lookarounds

**Step 3 — Convert and configure**

- [x] EDS → DCF: node-ID, bit rate, node name; `$NODEID` expressions evaluated. *Done:* "Create
      DCF…" derives a new, unsaved DCF from the EDS as it is in the editor, with network name and
      network number as optional fields; `ParameterValue` holds the evaluated `$NODEID`
      expressions, `DefaultValue` keeps its spelling, `LastEDS` names the EDS
      ([ADR 0021](decisions/0021-dcf-derived-as-a-new-document.md)). `[DeviceComissioning]` of a
      DCF can be edited afterwards (node-ID, bit rate, node name, network name and number,
      `CANopenManager`, `LSS_SerialNumber`), and configured values computed from `$NODEID` follow a
      new node-ID. A value whose
      default has no result with the new node-ID keeps the old number, and a warning below the node-ID
      and the status line name it ([ADR 0034](decisions/0034-node-id-formulas-for-every-node.md)).
      *Open:* `NodeRefd` and `NetRefd` are shown only; a DCF without a `[DeviceComissioning]` section gets a whole one,
      with `Baudrate=0` unless a rate is chosen, on the first change to it; `;` comment lines of
      the EDS are not carried into the DCF
- [x] Convert between INI and XML formats (EDS ↔ XDD, DCF ↔ XDC), with a report of what the
      target format cannot express. *Done:* "Convert to …" turns the document as it is in the
      editor, opened XDD and XDC included, into a new, unsaved document of the counterpart format,
      whose overview lists what is not carried over, changed or added, with a jump to the object and
      an export as HTML, Markdown or PDF ([format](reports.md#conversion-reports))
      ([ADR 0022](decisions/0022-conversion-reports-its-losses.md)). *Open:* the report is as
      complete as the library's writers and is gone when the tab closes; XML places are element names,
      not line numbers; EDS modules (`[SupportedModules]`, `[MxModuleInfo]`), tools, `ObjectLinks`,
      `CompactPDO`, vendor sections and keys, `rwr`/`rww`, the description and the file revision do
      not reach an XDD or XDC, and the application process, device manager and further XDD-only
      content do not reach an EDS or DCF
- [x] Check the `$NODEID` formulas for every node-ID from 1 to 127, in a view of
      their own: results the data type cannot hold, values outside their limits, COB-IDs that need more
      than 11 bits, use a CAN-ID that CiA 301 restricts or one the device sends already
      ([ADR 0034](decisions/0034-node-id-formulas-for-every-node.md)). The
      CAN-ID problems are also findings of the validation (COB001 to COB003), in XDD and XDC too. *Open:*
      `edsdcf-check` does not report them for XDD and XDC; SRDOs and the EMCY consumer object are left out
- [x] Edit configured values of a DCF/XDC against the limits of the underlying description.
      *Done:* a configured value outside the entry's `LowLimit`/`HighLimit` (as the DCF or XDC has
      them, copied from its EDS or XDD) is taken with a warning under the field, which names the
      range ([addendum of ADR 0018](decisions/0018-findings-follow-unsaved-changes.md)); it is also
      reported as a finding (VAL004); a hint for a value on a `ro` or `const` entry. The EDS
      itself is read as well: a DCF is checked against the file `LastEDS` names, or one the user chooses
      ([ADR 0036](decisions/0036-dcf-checked-against-its-eds.md)). The same
      goes for an XDC and the XDD of the same name. *Open:* `$NODEID` limits in a DCF without
      node-ID are not applied; a configured value
      of a single entry is removed by emptying its text box, with no command of its own (several
      selected entries have one)

Depends on EdsDcfNet: since 1.20.0 `CanOpenFile.Eds.UpdateString` and `Dcf.UpdateString` apply
only the semantic difference of the model to the original text, so comments, order, spelling and
mixed line endings survive. They work on text; the studio owns encoding and byte-order mark
([ADR 0015](decisions/0015-lossless-save-through-updatestring.md)). Since 1.21 XDD and XDC have such
a function too (dborgards/eds-dcf-net#763), used the same way. The
rewriting writers (`WriteToString`) are used for new files only.

## M4 — Compare

*Goal: "what changed?" answered in seconds.*

- [x] Compare two files semantically — by object, not by line: added, removed, changed. The third
      view of the activity rail; each side is an open document or a file
      ([ADR 0023](decisions/0023-comparison-by-meaning.md)). Comment lines of the files are not compared
- [x] The typical pairs work out of the box: two revisions of an EDS; an EDS and the DCF derived
      from it; an EDS and its XDD
- [x] Filter the differences: only values, only structure, ignore descriptive text
- [x] Take a difference over from one side to the other: objects, sub-objects and their attributes,
      with undo ([ADR 0024](decisions/0024-differences-taken-over-and-checked.md))
- [x] Take over sections that are not objects (`[FileInfo]`, `[DeviceInfo]`), and several differences at once
- [x] Difference report: HTML, Markdown and PDF, with what the filter shows ([reports](reports.md#comparison-reports))
- [x] Command-line entry point `--diff LEFT RIGHT`, so the comparison can be a git difftool
      ([how to set it up](../README.md#compare-as-a-git-difftool))
- [x] Compatibility: rate what each difference means when the right file replaces the left one —
      breaking, to review, extension, editorial — with the reason and who is affected
      ([ADR 0038](decisions/0038-compatibility-rates-the-comparison.md))
- [x] Take the rules from EdsDcfNet, so that the studio and `edsdcf-check compatibility` share one set
- [x] Rate the compatibility for concrete machines: each DCF or XDC that is added has its own verdict
      ([ADR 0042](decisions/0042-compatibility-for-machines.md))
- [x] Migrate a DCF to another version of its device: what is taken over, what is lost and what has to
      be decided, with rules for moved objects and changed units, the new DCF and a report
      ([ADR 0039](decisions/0039-dcf-migration.md)). *Open:* one rule for a whole object
- [x] Migrate XDC files with their XDD, and several configurations in one go with an overview report
      ([ADR 0043](decisions/0043-migration-of-several-configurations.md))

## M5 — PDO mapping

*Goal: PDO mappings you can see.*

- [x] All RPDOs and TPDOs in one view: COB-ID, transmission type, inhibit and event timer
- [x] The 64 bits of each PDO drawn to scale; mapped objects as blocks; free bits visible
- [x] Map by dragging an object onto a PDO; only mappable objects are offered
- [x] Overview of all PDOs above the frames: used and free bits, state and problems, with a jump to the
      frame ([ADR 0052](decisions/0052-device-analysis.md))
- [x] Checks: length overflow, objects mapped twice, access type against direction, dummy mapping
- [x] Mapping table export for documentation
- [x] The PDOs as a DBC file for bus analysers, with scaling, units and value ranges
      ([ADR 0060](decisions/0060-dbc-export.md)), also one file for all devices of a network
      ([ADR 0061](decisions/0061-dbc-of-a-network.md)). A DBC file that is there already is
      compared with the PDOs of a device ([ADR 0064](decisions/0064-compare-with-a-dbc-file.md))
- [x] PDO simulator: read the values out of a CAN frame or a line of a trace, put values into it, find
      a frame that two versions of a file read differently, and keep frames with their values as test
      cases ([ADR 0037](decisions/0037-pdo-simulator.md)). In a pipeline they run with
      `edsdcf-check pdo-test` of EdsDcfNet, from 1.23.0 on
- [x] Scaling and units in the simulator, from the parameters of an XDD or XDC or from the unit and
      prefix objects of CiA 401, 402, 404 and 408: engineering values are shown, typed and compared
      ([ADR 0044](decisions/0044-scaling-and-units-in-the-simulator.md)). *Open:* taking them from an
      XDD for an EDS of the same device that has no such objects
- [x] SRDOs of CANopen Safety, reading only: the plain and the inverted data drawn to scale, a check of
      the mapping and the parameters, the signature of 0x13FF calculated again, a comparison of two
      files with only the safety-relevant objects, and an export for the documentation
      ([ADR 0040](decisions/0040-srdo-view.md)). A check of the file, no safety assessment
- [x] Edit SRDOs: pairs are mapped, moved and removed as a whole, a signature that was right is calculated anew
      with every change, and the references of an SRDO follow a moved object and a migration
      ([ADR 0041](decisions/0041-editing-srdos.md)). For a file without a node-ID the view says for which
      node-ID the stored signature is right, and previews one. *Open:* the
      calculation is confirmed by a published example, not by a device

## M6 — Create

*Goal: a complete, correct new device description without starting from someone else's file.*

M0 already creates a device from templates. This milestone turns that starting point into a
guided path — it needs the editor of M3 to be worth more than a skeleton.

- [x] More templates, and variants within a profile: CiA 401 with analogue channels and outputs,
      CiA 402 velocity and torque modes, CiA 408 with pressure control; further profiles on request
- [x] Guided setup: identity (vendor-ID, product code, revision), bit rates, number of PDOs — a
      valid file at every step ([ADR 0026](decisions/0026-guided-setup-on-one-page.md)). *Open:* the
      boot-up capabilities, `Granularity` and `LSS_Supported` are set in the device details
      afterwards
- [x] New from an existing device description: take an EDS as the starting point for its successor
      ("New from this device…", or a file chosen on the New page), or derive a DCF from an EDS (built
      with M3). *Open:* an XDD has to be converted to an EDS first; `;` comment lines of the EDS are
      not carried over
- [x] Profile awareness while editing: which objects the profile requires, which are optional,
      which are missing, and adding the missing ones
      ([ADR 0028](decisions/0028-profile-objects-from-the-validation-rules.md)), in all four formats
- [x] Copy and paste of objects, within a file and between files, with a new index where theirs is in
      use ([ADR 0047](decisions/0047-copied-objects-and-replaced-texts.md))
- [x] Reusable object groups: save a selection as an EDS of its own, insert it into another device;
      objects can be taken from the templates and from any other device description as well
      ([ADR 0027](decisions/0027-object-groups-are-eds-files.md))
- [x] Documentation export: the object dictionary as HTML, Markdown, PDF and CSV
      ([format](reports.md#object-dictionary))

## Use in .NET with CanKit.Pro — candidate, any time after M3

*Goal: from a device description to a CANopen node in C#, without leaving the application to find
out how.* The code is generated by CanKit.Pro's Roslyn generator in the user's build; the
application connects to it and does not generate code of its own.

- [ ] "Use in a .NET project": copy the project file snippet that references the generator and
      adds the open file as an additional file
- [ ] Preview of the generated C#: the generator runs in the application on the open file, the
      result is shown read-only and the generator's diagnostics appear in the problems panel
- No export of generated files: they would drift from what the build produces

An optional module, so that Core and Presentation stay free of CanKit.Pro and of Roslyn. Depends on
CanKit.Pro: a generator package that can be loaded and run as a library.

## M7 — Distribution

*Goal: install it like any other application, and rely on it.*

- [x] Windows, Microsoft Store: an MSIX package (`runFullTrust`) with the file associations for
      `.eds`, `.dcf`, `.xdd` and `.xdc` and an execution alias. The Store signs the package, so
      this needs no certificate; registration is free for individual developers. Brought forward:
      it was built right after M2, before the editor, for a first Store submission. The name
      "EdsDcf Studio" is reserved in Partner Center. **What exists:** CI and the release workflow
      build the package for x64 and arm64 and bundle it for upload
      ([release process](release-process.md#microsoft-store)); 1.0.0 was submitted on 2026-12-21 with a
      listing in all eight languages and is published. Later versions are submitted by hand, after
      their release and not every one of them
- [x] Windows, Chocolatey: a package that installs the released archive, made and tried by a workflow
      ([ADR 0065](decisions/0065-winget-and-chocolatey.md)). 1.5.0 was approved on 2026-12-31; later versions
      are published by that workflow when asked to
- [x] Windows, installer: with a Start menu entry and the file types, for x64 and arm64
      ([ADR 0066](decisions/0066-windows-installer.md)), from 1.6.0 on
- [ ] Windows, WinGet: the manifests describe the installer and are tried by CI. *Open:* the first submission,
      after 1.6.0
- [ ] Windows, signature: the archive and the installer signed through the SignPath Foundation's programme for
      open-source projects, which signs what the release workflow built. Depends on the project being accepted
- [x] macOS: Developer ID signature and notarization of the `.app`
      ([ADR 0032](decisions/0032-macos-signature.md)), from 1.2.0 on
- [x] macOS: the `.app` in a `.dmg` ([ADR 0058](decisions/0058-macos-disk-image.md)), from 1.5.0 on
- [ ] macOS, Mac App Store: the application works in the App Sandbox and the release workflow builds
      the package for Apple silicon ([ADR 0059](decisions/0059-mac-app-store.md)). The entry in
      App Store Connect is complete and 1.5.0 is submitted. *Open:* Apple's review and the publication
- [x] Linux: AppImage for x64 and arm64 ([ADR 0033](decisions/0033-linux-appimage.md)). Provenance is
      covered: every released file has a build attestation (`gh attestation verify`), so no separate
      signature is planned
- [ ] Linux: Flatpak. Not for now; the reasons are in
      [ADR 0033](decisions/0033-linux-appimage.md)
- [x] The way to a new version: an entry in the Help menu opens the page of the latest release in the
      browser. It replaces the notification about updates that was planned here, because the
      application is to stay without any network access
      ([ADR 0063](decisions/0063-no-update-check.md))
- [x] Zoom of the whole interface from 50 to 200 %, by keys, menu, command palette and the status
      line ([ADR 0025](decisions/0025-zoom-of-the-whole-interface.md))
- [ ] Under a large zoom in a small window (from about 150 %) the inspector folds away instead of
      the interface scrolling
- [x] Accessibility pass: screen readers, full keyboard operation, contrast in both themes, checked by
      tests on every screen
      ([ADR 0030](decisions/0030-names-keyboard-and-contrast-are-tested.md)), and tried with
      VoiceOver on a Mac. *Open:* listening to it with Narrator and NVDA on Windows
- [ ] Translations reviewed by native speakers; Traditional Chinese if there is a reviewer
- [x] User manual as PDF in English and German, part of every package
      ([ADR 0029](decisions/0029-manual-as-pdf-in-every-package.md))
- [x] Website in all eight languages ([ADR 0050](decisions/0050-website-languages.md))
- [x] User documentation site, [studio.eds-dcf.net/docs](https://studio.eds-dcf.net/docs/): a page per chapter of
      the manual in English and German, made from the same text, with a search
      ([ADR 0062](decisions/0062-documentation-website.md))
- [x] Performance budget met: a 5 000-object file opens in under a second and scrolls smoothly
      (measured on a four-core cloud machine; [ADR 0031](decisions/0031-the-tree-creates-only-the-rows-in-sight.md))
- [x] Local crash report: an unexpected error leaves a report on the user's computer that they can
      inspect; nothing is sent by itself
- [x] A regression test that an XDD or XDC with a reference to an external entity causes no file or
      network access
- [x] A finding for a placeholder identity: vendor-ID 0, as the templates have it

## Later — candidates, not commitments

- Nodelist projects (CPJ, CiA 306-3): several devices as one network
- CANopen FD device descriptions (CiA 1311), once EdsDcfNet supports them
- Plugin interface for vendor-specific checks and exports
- A web build (Avalonia WebAssembly) for viewing a file without installing anything

## How this list changes

Open a [discussion](https://github.com/dborgards/eds-dcf-studio/discussions) for an idea, an issue
for something concrete. An item moves up when someone needs it and can say what they do today
instead. Finished items are ticked here in the pull request that finishes them.

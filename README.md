<img src="src/EdsDcfStudio.App/Assets/app-icon.svg" width="88" alt="">

# EdsDcf Studio

[Homepage](https://studio.eds-dcf.net/) · [Get started](https://studio.eds-dcf.net/#get-started) · [Documentation](https://studio.eds-dcf.net/docs/) · Manual ([English](docs/manual/EdsDcf-Studio-Manual-en.pdf), [Deutsch](docs/manual/EdsDcf-Studio-Handbuch-de.pdf)) · [Privacy policy](https://studio.eds-dcf.net/#privacy) · [Code signing policy](https://studio.eds-dcf.net/#code-signing-policy)

[![CI](https://github.com/dborgards/eds-dcf-studio/actions/workflows/ci.yml/badge.svg)](https://github.com/dborgards/eds-dcf-studio/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-0b7a75.svg)](LICENSE)
[![Sponsor](https://img.shields.io/github/sponsors/dborgards?label=sponsor&logo=githubsponsors&color=c2317a)](https://github.com/sponsors/dborgards)

A free, offline editor and validator for **CANopen device descriptions** — EDS and DCF (CiA 306), XDD
and XDC (CiA 311) — as a desktop application for Windows, Linux and macOS. Open a file, see what is in it, find what is wrong with it, change
it, compare it with another, map its PDOs — or start a new device from a device profile
([roadmap](docs/ROADMAP.md)).

Built on [EdsDcfNet](https://github.com/dborgards/eds-dcf-net), with
[Avalonia](https://avaloniaui.net/) for the UI. MIT licensed.

Large projects, DCF validation or batch processing of XDD files?
[Which tool fits](https://studio.eds-dcf.net/canopen-file-tools.html) says what this application does and what it does not.

> **Status: version 1.5.0 is released.** If you still edit files with 1.1.0, please update: 1.1.0 overwrites
> changes that another program made to an open file. See [Get it](#get-it) for downloads.

![The welcome page](docs/design/screenshots/welcome-light.png)

| | |
| --- | --- |
| ![Editing an EDS, with a preview of the text a save would write](docs/design/screenshots/edit-light.png) | ![An error explained in plain language, in the dark theme](docs/design/screenshots/finding-dark.png) |
| ![Two versions of an EDS compared object by object](docs/design/screenshots/compare-light.png) | ![The PDOs of a drive, drawn to scale](docs/design/screenshots/pdo-light.png) |

## What it does

- **Opens EDS, DCF, XDD and XDC** — by file dialog, drag and drop, or as a command-line argument.
- **Creates a new device from a device specification** — a generic CiA 301 device, or a CiA 401
  I/O module, CiA 402 drive or CiA 408 hydraulic valve with the objects the profile requires — and
  saves it as EDS or XDD.
- **Object dictionary at a glance** — grouped and colour-coded by CiA 301 area (communication
  profile, manufacturer-specific, device profile), with sub-objects, searchable by index and name.
- **Object details** — object type, data type, access, default, limits, PDO mapping, and the
  configured value for DCF and XDC files.
- **Validation** — the CiA 306 / CiA 311 model checks of EdsDcfNet, run on every file, plus the
  rules of the raw-text validator for EDS and DCF, explained in plain language; the findings of a
  file or a whole folder can be written as a report.
- **Devices of one network** — a folder run also compares the DCF and XDC
  files of a folder and its subfolders with each other: node-IDs that are used twice and CAN-IDs that several devices send with
  ([ADR 0045](docs/decisions/0045-devices-of-a-folder-as-a-network.md)).
- **DCF against its EDS, XDC against its XDD** — a configuration is also checked against the device
  description it is based on: values outside its limits, other data types, missing or additional objects, another device or revision.
- **Project rules** — an `edsdcf-check.json` beside your files (or in a parent folder) changes the
  severity of rules or turns them off, and excludes files from a folder run; the application and
  `edsdcf-check` in CI read the same file ([details](#project-rules-edsdcf-checkjson)).
- **Migration of a configuration** — takes the DCF or XDC of a machine to a new
  version of its device: what can be kept, what is lost and what has to be decided, with rules for
  moved objects and changed units, the new file and a report; several machines in one go
  ([ADR 0039](docs/decisions/0039-dcf-migration.md),
  [ADR 0043](docs/decisions/0043-migration-of-several-configurations.md)).
- **Eight languages, switchable at run time** — English, Deutsch, Français, Español, Italiano,
  简体中文, 한국어, 日本語. The default follows the operating system.
- **Light, dark or system theme** — switchable at run time; the default follows the operating
  system.
- **Says what it is** — version, commit, runtime and platform in the About panel, ready to copy
  into a bug report.
- **Opens from the file manager** — native menu bar on macOS; file associations for the macOS
  bundle and Linux, “Open with” everywhere ([how to register them](docs/release-process.md#file-associations)).
- **Stays on your machine** — no network access, no telemetry, no account.

## New in version 1.5.0

- **A disk image for macOS** (`.dmg`), for Apple silicon and for Intel: open it and drag the application into the
  *Applications* folder.

## New in version 1.4.0

- **Every view has a name.** A bar below the file tabs leads to the overview, PDOs, SRDOs, CAN-IDs, profile,
  node-IDs, target systems and source; exports are in one menu.
- **One search for everything** (Ctrl/⌘ K) finds objects and functions, and says why a function cannot be used
  at the moment.
- **CAN-IDs of a device and of a network**: which ones are used, by what, and where devices collide. A folder run
  also reports devices with different bit rates.
- **Reviewing a file somebody else supplied**: open it for review only, so that nothing changes by accident, and
  export a supplier acceptance report. Seven examples are there to try things out.
- **Identity**: differences between the device header and object `0x1018` are shown and corrected in one step.
- **Faster editing**: default values and limits of several objects at once, regular expressions in find and
  replace, `DEFSTRUCT` with data types chosen by name, the order of the pairs of an SRDO, and MPDO lists that
  follow a moved object.
- **Save as the counterpart format**: an EDS as XDD, a DCF as XDC, and the other way round.
- **An overview of all PDOs** with their used and free bits and their state.

## New in version 1.3.0

- **Migration of a configuration** to a new version of its device, for one machine or several.
- **Is the new revision compatible?** The comparison can rate what each difference means for
  control programs, existing configurations, commissioning and service, for any use of the device or
  for the DCF of each machine.
- **SRDOs of CANopen Safety**, plain and inverted data one below the other, with a check of the mapping,
  the signature calculated again and kept right when pairs or parameters change, and a comparison of two
  safety configurations. It checks what the file says; it is no assessment of functional safety.
- **A PDO simulator** that decodes a CAN frame pasted from a trace and encodes changed values, finds a
  frame that two versions of a device read differently, and keeps test cases beside the device file. The
  scaling and units are applied where an XDD or the device profile states them.
- **References between objects.** "Where used" lists the places that name an object. Moving or removing one
  warns about the references it leaves behind.
- **`$NODEID` formulas for every node.** A view shows for which node-IDs a formula has no valid result or
  gives a CAN-ID that is already taken.
- **More checks**: a DCF against its EDS and an XDC against its XDD, conflicts between the devices of a
  folder, and the device profile of XDD and XDC files, whose findings now lead to their line in the text.
- **Import into other tools.** For an EDS or DCF, the overview and a matrix show what is known about its import into
  selected CANopen tools, with the source of each statement. The data ships with the application; it is no
  certificate.
- **Faster editing**: copy and paste objects between files, search and replace in names and values, and change,
  duplicate, move, rename or remove several objects at once. New objects can also be `DOMAIN` and `DEFTYPE`.
- **PDF for every report**, beside HTML and Markdown, and a new report of what a conversion between formats
  does not carry.

## New in version 1.2.0

- **Changes made by other programs are safe.** If a file was changed outside the application since you
  opened it, saving no longer overwrites it. The application says so, keeps your unsaved changes and
  offers to save them under another name.
- **Keyboard and screen reader**: every screen can be operated without a mouse and has names for
  screen readers, and the contrast was raised in both themes. Tried with VoiceOver on macOS; not yet
  with Narrator or NVDA on Windows.
- **Large files open faster**: a file with 5,000 objects shows in about a second.
- **macOS**: the application is signed and notarized by Apple, so it starts without a work-around.
- **Linux**: an AppImage for x64 and arm64, one file with nothing to unpack.

The [changelog](CHANGELOG.md) lists every change.

## New in version 1.1.0

- **Editing** an opened EDS, DCF, XDD or XDC, with undo, saved losslessly — only what was edited
  changes ([milestone M3](docs/ROADMAP.md#m3--editor)): values, and adding, duplicating, moving and
  removing objects. An XDD or XDC offers no editor for what it cannot keep, such as
  upload and download files
  ([ADR 0015](docs/decisions/0015-lossless-save-through-updatestring.md)).
- **A DCF for one node** from an EDS, with its node-ID, bit rate, node name and evaluated `$NODEID`
  values.
- **Converting** between EDS and XDD or DCF and XDC, with a list of what the other format does not
  carry.
- **Comparing** two files of any of the four formats, object by object, taking differences over, also
  from git ([as a difftool](#compare-as-a-git-difftool)).
- **PDOs in one view**, with the mapped objects drawn to scale in the 64 bits of the frame; objects
  are mapped by dragging them from the tree or table onto a PDO.
- **More ways to a new device**: templates for CiA 404 measuring devices and CiA 406 encoders and
  variants for CiA 401, 402 and 408; identity numbers, bit rates and number of PDOs on the New page;
  an existing EDS as the starting point; groups of objects saved and inserted elsewhere;
  a view of the objects the device profile requires and which are missing.
- **Object dictionary export** as HTML, Markdown and CSV ([format](docs/reports.md#object-dictionary)).
- **Zoom** of the whole interface from 50 to 200 %.

## Project rules (`edsdcf-check.json`)

Put an `edsdcf-check.json` in the folder of your device descriptions or above it. For every file
the application uses the nearest one, and `edsdcf-check --config edsdcf-check.json` in a CI
pipeline reads the same file, so both judge a file the same way:

```json
{
  "severity": { "VAL005": "none", "INI003": "error" },
  "exclude": [ "vendor/**" ],
  "overrides": [ { "files": [ "legacy/*.eds" ], "severity": { "OBJ010": "warning" } } ]
}
```

`none` turns a rule off; `error` and `warning` set its severity. Globs are relative to the folder of
the configuration file. The application does not read this format itself: it uses EdsDcfNet's
`CanOpenValidationConfiguration`, the type behind `edsdcf-check`.

- **It is read again at every validation.** Edit the file, then choose *Validate again*; a folder run
  reads it anew each time.
- **The problems panel shows it.** A chip with the file name (the full path is its tooltip) opens a
  list of the rules the file turns off or changes for the document in front. No configuration, no chip.
- **Severities reach rules with a code from the raw-text validator** — EDS and DCF files. The
  findings of the model validation have no rule code, and XDD and XDC files have no raw-text pass;
  the configuration does not change those.
- **A configuration that is invalid or cannot be read never breaks a validation.** The file is
  checked without it, and the panel (and every report) names the file and the library's message.
- **Excluded files.** In a folder run an excluded file is neither opened nor checked, as in
  `edsdcf-check`; it is counted as *Excluded* in the summary. A file you open yourself is always
  checked, and the panel says that the configuration excludes it (so CI will not check it).
- **Reports** name the configuration that was applied, or found invalid, and list excluded files
  ([formats](docs/reports.md#project-configuration)).

## Compare as a git difftool

*Since 1.1.0.* `EdsDcfStudio --diff LEFT RIGHT` starts the application as a comparison
of two files. To see what a commit changed in a device description, object by object, register it
once:

```bash
git config --global difftool.edsdcf.cmd 'EdsDcfStudio --diff "$LOCAL" "$REMOTE"'

git difftool -y -t edsdcf -- '*.eds' '*.dcf'               # working tree against the index
git difftool -y -t edsdcf HEAD~1 HEAD -- '*.xdd' '*.xdc'   # two commits
```

- **The command** needs the full path when the program is not on the `PATH`; on macOS it is
  `"/Applications/EdsDcf Studio.app/Contents/MacOS/EdsDcfStudio"`, from the Microsoft Store
  `edsdcf-studio`.
- **One window per file:** git waits until the window is closed and then shows the next file.
- **The left side is the older version,** a temporary file that git deletes afterwards. When the
  right side is the file in your working tree, differences can be taken over into it and saved.
- **Added and deleted files** have no second version; the status line says so.
- **Your last session and the recent files stay as they are.**

## What it is not

Not a CANopen stack configurator and, at present, not a code generator for third-party stacks; it
does not talk to a CAN bus. See
[how it compares to other tools](docs/COMPARISON.md).

## Get it

<a href="https://apps.microsoft.com/detail/9P1F1LP0388K?referrer=appbadge&mode=direct"><img src="https://get.microsoft.com/images/en-us%20dark.svg" width="200" alt="Download from the Microsoft Store"></a>

- **Windows** — from the [Microsoft Store](https://apps.microsoft.com/detail/9P1F1LP0388K)
  (Store ID `9P1F1LP0388K`, or `ms-windows-store://pdp/?productid=9P1F1LP0388K` on a Windows
  machine), or with `winget install --id 9P1F1LP0388K --source msstore`. The Store installs updates,
  registers the four file types and adds the `edsdcf-studio` command. A new version arrives there after
  Microsoft's review, so later than on the releases page.
- **Windows, Chocolatey** — `choco install edsdcf-studio` in a terminal with administrator rights, later
  `choco upgrade edsdcf-studio` ([package](https://community.chocolatey.org/packages/edsdcf-studio)). It
  installs the archive of the releases page and adds a Start menu entry. A new version arrives there after
  Chocolatey's review.
- **Linux** — an AppImage for x64 and arm64 on the
  [releases page](https://github.com/dborgards/eds-dcf-studio/releases): one file, nothing to unpack.
  Make it executable once (`chmod +x`) and start it ([details](docs/release-process.md#appimage)).
- **macOS, disk image** — `…-osx-arm64.dmg` for Apple silicon and `…-osx-x64.dmg` for Intel, on the
  [releases page](https://github.com/dborgards/eds-dcf-studio/releases)
  ([details](docs/release-process.md#macos-disk-image)).
- **Windows, Linux and macOS** — archives for x64 and arm64 on the
  [releases page](https://github.com/dborgards/eds-dcf-studio/releases). They are self-contained.
  The macOS application is signed and notarized by Apple; the archives for
  Windows and Linux are not code-signed. [Verifying a download](docs/release-process.md#verifying-a-download)
  is described in the release process.

## Build and run

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download) or newer.

```bash
git clone https://github.com/dborgards/eds-dcf-studio.git
cd eds-dcf-studio
dotnet run --project src/EdsDcfStudio.App

# with files (several are opened in tabs, the last one in front)
dotnet run --project src/EdsDcfStudio.App -- path/to/device.eds path/to/node.dcf
```

```bash
dotnet test EdsDcfStudio.slnx    # no display needed
```

## Repository layout

```
src/
  EdsDcfStudio.Core/           documents, file I/O via EdsDcfNet, editing rules, comparison, reports
  EdsDcfStudio.Presentation/   view models, UI text in eight languages          (no Avalonia)
  EdsDcfStudio.App/            Avalonia views, controls, platform services, composition root
tests/                         one test project per layer
docs/
  ROADMAP.md                   what is planned, in which order
  COMPARISON.md                scope, and how this relates to other EDS tools
  architecture/arc42.md        architecture documentation (arc42)
  decisions/                   architecture decision records
  design/                      UI design principles, screenshots and the target design
  reports.md                   the report formats: HTML, Markdown, PDF, SARIF, JSON and CSV
  release-process.md           how a release is cut and how to verify one
eng/                           build and release scripts
website/                       static homepage for GitHub Pages
```

## Documentation

| | |
| --- | --- |
| [Roadmap](docs/ROADMAP.md) | Milestones, what is built and what comes next |
| [Scope and comparison](docs/COMPARISON.md) | What this is, what it is not, and the alternatives (as of December 2026) |
| [Architecture](docs/architecture/arc42.md) | arc42 documentation with the decisions behind it |
| [Design](docs/design/README.md) | UI principles and the target design |
| [Reports](docs/reports.md) | The exported findings: HTML, Markdown, PDF, SARIF 2.1.0 and the JSON shape; the comparison, conversion, PDO tables, safety parameters and object dictionary |
| [Release process](docs/release-process.md) | Versioning, cutting a release, verifying a download |
| [Website](website/README.md) | Previewing and publishing the Studio homepage |
| [Contributing](CONTRIBUTING.md) | Setup, commit conventions, tests, translations |
| [Security](SECURITY.md) | Reporting a vulnerability, threat model |

## Sponsoring

EdsDcf Studio is developed in spare time and is free for everyone, including commercial use. If it
saves you or your company time, you can support its development through
[GitHub Sponsors](https://github.com/sponsors/dborgards). Sponsoring pays for the things a hobby
budget does not: code-signing certificates, test hardware, and time.

## Related projects

- [EdsDcfNet](https://github.com/dborgards/eds-dcf-net) — the .NET library that reads, writes and
  validates the file formats, and `edsdcf-check`, its command-line validator for CI pipelines.
- [CanKit.Pro](https://github.com/dborgards/CanKit.Pro) — CAN protocol stacks for .NET, including
  CANopen.

## License

[MIT](LICENSE). Third-party components are listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

CANopen® and CiA® are registered trademarks of CAN in Automation e. V. This project is not
affiliated with or endorsed by CAN in Automation.

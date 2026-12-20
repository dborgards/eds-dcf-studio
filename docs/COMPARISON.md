# Scope and comparison with other tools

**As of December 2026.** This page says what EdsDcf Studio is for, what it leaves to others, and
how it relates to the other tools for CANopen device descriptions. Tools change; where a statement
about another project matters to you, follow the link and check. Corrections are welcome — open an
issue or a pull request.

Everything said about other tools comes from their public documentation, linked under
[Sources](#sources). A cell marked "n/s" means the documentation does not say, not that the
feature is missing. Nothing here is based on testing those tools side by side.

## What EdsDcf Studio is

A desktop application for the **files**: EDS and DCF (CiA 306), XDD and XDC (CiA 311). It is for
the people who receive, write, review and maintain those files:

- **Device developers** who maintain the EDS of their product and have to ship a correct one.
- **System integrators** who get EDS files from many vendors and need to understand, check and
  configure them.
- **Test and quality engineers** who review a device description or compare two revisions.

Its priorities, in this order:

1. **Easy to use.** Useful within the first minute, without a manual and without CANopen tooling
   experience. Familiar desktop conventions, full keyboard operation, the user's language.
2. **Correct and lossless.** What is shown is what the file says; what is saved is what was there,
   plus the change that was made.
3. **Independent.** No tie to a CANopen stack, a hardware vendor, an IDE or an operating system.
4. **Open.** MIT licensed, built in the open on an open library, with no account, licence dongle
   or network access.

## What EdsDcf Studio is not

These are decisions, not gaps waiting to be filled.

| It is not… | Because | Use instead |
| --- | --- | --- |
| **A stack configurator or code generator.** It does not emit object dictionary C code for CANopenNode, Lely, emotas, port or any other stack. | Code generation ties a tool to one stack's data structures and release cycle. The stack vendors' own tools do this well, and it is what makes the existing open-source editors stack-specific. | The tool belonging to your stack — see [the table below](#stack-design-tools). |
| **A bus tool.** It does not connect to a CAN interface, scan a network, read or write objects over SDO, or flash a configuration. | Bus access is a different product with different risks (it changes a running machine) and hardware dependencies. | A CANopen configuration or analysis tool; for .NET, [CanKit.Pro](https://github.com/dborgards/CanKit.Pro). |
| **A network configurator.** It handles one device description at a time, not the PDO linking of a whole network. | Network design starts from a different question ("who talks to whom") and needs a different UI. Nodelist projects (CPJ) are a post-1.0 candidate. | A network configuration tool or your PLC's CANopen configurator. |
| **A conformance test.** Its validation checks a file against the rules of CiA 306/311/301. It does not certify a device. | Conformance concerns the device's behaviour on the bus and is CiA's remit. | The CiA CANopen conformance test tool. |
| **A tool for other fieldbuses.** No EtherNet/IP or DeviceNet EDS (a different format with the same name), no EtherCAT ESI, no IO-Link IODD. | Different standards, different communities. | ODVA's EZ-EDS for CIP EDS files. |
| **A command-line tool.** | That exists already: `edsdcf-check`, the validator that ships with EdsDcfNet, is the pipeline counterpart to the application's validation. | [EdsDcfNet.Checker](https://www.nuget.org/packages/EdsDcfNet.Checker) |

## The landscape

### File editors

Tools whose main job is the device description file itself. This is the group EdsDcf Studio
belongs to.

| | EdsDcf Studio | CANopenEditor | eds-utils | Open EDS Studio | CANopen Architect | CANeds |
| --- | --- | --- | --- | --- | --- | --- |
| **By** | D. Borgards | CANopenNode project | OreSat | ju-emb | Embedded Systems Academy | Vector Informatik |
| **Licence** | MIT | GPL-3.0 | GPL-3.0 | MIT | commercial; free "Mini" edition | proprietary; installed with CANalyzer/CANoe |
| **Platforms** | Windows, Linux, macOS | Windows (WinForms GUI); cross-platform GUI in progress | Linux, macOS | Windows, Linux, macOS | Windows 7 – 10 | Windows |
| **Technology** | .NET 10, Avalonia | .NET, WinForms / new GUI | Python, GTK 4 | Python | .NET Framework 4 | n/s |
| **Formats** | EDS, DCF, XDD, XDC | EDS, DCF, XDD, XDC | EDS, DCF | EDS, DCF | EDS, DCF, XDD (incl. CANopen FD) | EDS (DCF: n/s) |
| **View** | yes | yes | yes | yes | yes | yes |
| **Edit** | [planned, M3](ROADMAP.md#m3--editor) | yes | yes | yes | yes | yes |
| **New from a device profile** | yes (CiA 301, 401, 402, 408 templates) | yes (profiles) | n/s | yes (device blocks) | yes (included library, CODB import) | n/s |
| **Validation** | yes (EdsDcfNet rules) | n/s | yes (CLI `eds-validate`, `eds-autofix`) | yes | yes (CiA 301 and device profiles; external checkers) | yes (EDS checker, per third-party descriptions) |
| **Compare / merge** | [planned, M4](ROADMAP.md#m4--compare) | n/s | merge (`eds-merge`) | n/s | copy between files (Professional) | n/s |
| **PDO view** | [planned, M5](ROADMAP.md#m5--pdo-mapping) | yes | n/s | yes (network-level wiring) | yes | n/s |
| **Code generation** | no, by design | CANopenNode | CANopenNode (`eds2c`) | Lely, CANopenNode | MicroCANopen Plus | no |
| **Documentation export** | [planned, M6](ROADMAP.md#m6--create) | yes | Markdown, reStructuredText | n/s | Word | n/s |
| **UI languages** | 8, switchable at run time | n/s | n/s | n/s | n/s | n/s |
| **Maturity** | 0.x, pre-release | established | small project | alpha (0.2.0), new | established product | established product |

Notes on the individual tools:

- **CANopenEditor** (formerly libedssharp/EDSSharp) is the reference point for open-source EDS
  editing and the closest relative: also C#, also four formats. It is the object dictionary editor
  of the CANopenNode stack, and its export of CANopenNode C sources is central to it. Its README
  describes the established WinForms GUI as fully functional but Windows-only, and a new
  cross-platform GUI as not finished yet.
- **eds-utils** is a set of small Unix-style tools around one Python library — a GTK editor plus
  validate, autofix, merge and several converters. Strong for scripting on Linux; no Windows
  support documented.
- **Open EDS Studio** shares the "Studio" in the name and the cross-platform goal, with a
  different centre of gravity: building EDS files from device blocks and wiring TPDOs to RPDOs
  across a bus, with exports for Lely and CANopenNode. A young project (alpha, a handful of
  commits at the time of writing).
- **CANopen Architect** is the most complete commercial file editor: EDS and XDD including
  CANopen FD, a built-in checker against CiA 301 and device profiles, Word documentation, a
  command-line console. Windows-only and built on .NET Framework.
- **CANeds** comes with Vector's CANalyzer and CANoe installations and is widely used simply
  because of that. The EDS checker that CiA used to offer stand-alone is the Vector checker, now
  available inside Vector's tools and CiA's conformance test tool.

### Stack design tools

Tools that design a device *for a particular CANopen stack*; the EDS is one of their outputs.
If you use one of these stacks, its tool is the right place to define your object dictionary —
EdsDcf Studio complements it for reviewing, validating and comparing the result.

| Tool | By | Stack | Outputs | Platforms | Licence |
| --- | --- | --- | --- | --- | --- |
| CANopen DeviceDesigner | emotas | emotas CANopen / CANopen FD stack | EDS, XDD (CiA 1311), C object dictionary and stack configuration, HTML/text documentation | Windows 10/11, Linux | commercial (named-user or floating) |
| CANopen Design Tool | port | port CANopen Library | EDS, object dictionary code, driver configuration | n/s | commercial |
| CANopenEditor | CANopenNode project | CANopenNode | EDS, XDD, `OD.c`/`OD.h`, documentation | see above | GPL-3.0 |

### Embedded in other products

PLC programming systems and drive configurators (CODESYS-based IDEs, Schneider Electric Machine
Expert, Unitronics UniLogic, Mitsubishi's CANopen configuration tool and others) import an EDS to
configure a node inside *their* project. They are consumers of device descriptions: they show what
the file contains as far as their product needs it, and some export an EDS for their own device.
None is a general-purpose editor, and each is tied to its vendor's hardware and licence.

## Where EdsDcf Studio differs

What, taken together, no other tool in the tables offers as of this writing:

- **All three desktop platforms from one code base, as a native application** with nothing to
  install first — the cross-platform alternatives need a Python environment or are not finished.
- **Stack-neutral by design.** The file is the product, not an intermediate step towards
  generated code.
- **A permissive licence** (MIT) for the application and the library underneath, which matters
  in companies that restrict GPL tools.
- **Usability as the first requirement**, including eight UI languages switchable at run time and
  a design that is tested in light and dark themes.
- **A reusable engine.** Parsing, writing and validation live in EdsDcfNet, a library with its own
  releases, test corpus and command-line checker. The same rules run in the application, in CI and
  in other people's software.

And where it is behind: today it views, validates and creates a new device from a template — it
does not yet edit. CANopenEditor, eds-utils, CANopen Architect and CANeds all edit files now. Until
[M3](ROADMAP.md#m3--editor) ships, use one of them to change a file.

## Relationship to the maintainer's other projects

```mermaid
flowchart LR
    studio["EdsDcf Studio<br/>desktop application"] --> lib["EdsDcfNet<br/>.NET library"]
    checker["edsdcf-check<br/>command-line validator"] --> lib
    cankit["CanKit.Pro.CANopen<br/>CANopen node for .NET"] --> lib
```

- **[EdsDcfNet](https://github.com/dborgards/eds-dcf-net)** is the engine: models, readers,
  writers, validation. Anything about the formats is fixed there.
- **edsdcf-check** (package `EdsDcfNet.Checker`) is the command-line validator for pipelines.
  EdsDcf Studio is its interactive counterpart; both apply the same rules.
- **[CanKit.Pro](https://github.com/dborgards/CanKit.Pro)** implements CANopen on a real bus and
  reads device descriptions through EdsDcfNet. It is where bus access belongs.

## Sources

Checked in December 2026.

- CANopenEditor — <https://github.com/CANopenNode/CANopenEditor>,
  <https://canopennode.github.io/CANopenEditor>
- eds-utils — <https://github.com/oresat/eds-utils>
- Open EDS Studio — <https://github.com/ju-emb/open-eds-studio>
- CANopen Architect — <https://www.canopenarchitect.com/>,
  <https://www.esacademystore.eu/en/CANopen-Architect-Standard>,
  <https://www.esacademystore.eu/en/CANopen-Architect-Professional>
- CANeds — Vector Download Center; usage described by third parties, e.g.
  <https://sites.google.com/g.rit.edu/evt-home-page/firmware-team/team-procedures/can-bus-definition/caneds>
- CiA EDS checker — <https://www.can-cia.org/services/test-center/eds-checker/>
- CANopen DeviceDesigner —
  <https://www.emotas.com/products/canopen-software/canopen-tools/canopen-devicedesigner/>
- CANopen Design Tool — <https://kvaser.com/software/canopen-design-tool/>
- CiA 306 — <https://can-cia.org/can-knowledge/cia-306-series-electronic-device-description-edd>

CANopen® and CiA® are registered trademarks of CAN in Automation e. V. All other product names are
trademarks of their respective owners and are used only to identify the products.

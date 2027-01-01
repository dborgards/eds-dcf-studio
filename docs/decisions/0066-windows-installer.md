# ADR 0066 — A Windows installer, made from the archive with Inno Setup

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-31 |
| Quality goals | Q1 Usability; low running cost |
| See also | [Release process](../release-process.md#windows-installer), [ADR 0065](0065-winget-and-chocolatey.md) |

## Context

Without the Store, a Windows user has a zip archive: no Start menu entry, no file types, and an update is a
second folder. WinGet can install the archive, but then the application is found in a terminal only (ADR 0065).

## Decision

1. **Every release has an installer for x64 and one for arm64**, `EdsDcfStudio-<version>-win-<arch>-setup.exe`,
   beside the archives.
2. **Inno Setup makes it from the archive of the same release**, so both hold the same files and the SBOM is
   right for both. It is on GitHub's Windows image and leaves nothing of itself in the application.
3. **It installs for the current user**, without administrator rights; the first dialog offers "for all users".
4. **The four file types are offered under "Open with"**, as the Store package does. The installer does not
   take a file type away from another application.
5. **It is not signed.** That comes with the signature for all Windows downloads.
6. **The WinGet manifests describe the installer.** Its `AppId` is their product code and never changes.
7. **CI and the release workflow install, start, update and remove it** on both architectures, also with WinGet.
8. **An update closes the running application itself, not with the Windows Restart Manager**, which Inno Setup
   uses by default. The installer posts the same message as the window's close button, so the application
   still asks about unsaved changes, and installs nothing while it stays open. With the Restart Manager the
   whole agent stopped responding now and then during an update; updating in a loop, 16 of 18 machines did,
   and none of 6 that closed the window the normal way (January 2027, x64 and arm64). Why Windows does that
   is not known, nor whether it happens outside GitHub's agents.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **WiX, an MSI** | Administrators like it for group policy, but it is far more to write and per-user installation is awkward. Can come later when somebody needs it. |
| **The MSIX outside the Store** | Windows installs it only when it is signed. |
| **Velopack and similar** | Their point is updates by the application, which makes no network connection ([ADR 0063](0063-no-update-check.md)). |
| **Loose files instead of the single executable** | Start a little faster, but would be a third kind of publish to build and to list in the SBOM. |

## Consequences

- SmartScreen warns when a downloaded installer is started, as it does for the archive. Installed with WinGet,
  nothing asks, and the installed application starts without a question either way.
- Inno Setup has no Chinese translation of its own; the installer is in English there.
- Uninstalling keeps the settings in `%AppData%\EdsDcfStudio`.
- The Store version and the installed one can be side by side; Windows then lists the application twice.

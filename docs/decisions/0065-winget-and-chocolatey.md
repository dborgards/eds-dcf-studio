# ADR 0065 — Chocolatey installs the released archive, WinGet waits for an installer

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-31 |
| Quality goals | Q1 Usability; low running cost |
| See also | [Release process](../release-process.md#winget-and-chocolatey), [ADR 0013](0013-store-package-version.md) |

## Context

On Windows there are the Microsoft Store and a zip archive. Where the Store is blocked, as on many
company computers, only the archive is left, with no command to install or update it. The roadmap made a
WinGet entry wait for a signature by the SignPath Foundation and for an installer.

Neither registry asks for them. WinGet takes a portable application inside a zip archive, and its
[policies](https://github.com/microsoft/winget-pkgs/blob/master/doc/Policies.md) name no signature;
every submission is scanned, and one that a scanner flags is refused. Chocolatey downloads the archive
and checks its SHA-256.

## Decision

1. **Chocolatey starts with the zip archives of the GitHub release**, x64 and arm64, unsigned as they are. Its
   package adds the Start menu entry itself.
2. **WinGet is submitted with an installer**, from 1.6.0 on. It could take the archive too, and that is tried
   as well, but the application would then be found in a terminal only.
3. **The identifiers are `dborgards.EdsDcfStudio` and `edsdcf-studio`.** Both are hard to change later.
4. **Templates in `eng/winget` and `eng/chocolatey`, filled by one script** from the published release, as
   the checksums exist only then.
5. **A workflow of its own tries them on Windows**: install, start, upgrade from the release before,
   remove. Those jobs have no secret.
6. **The same workflow publishes to Chocolatey when asked to**, in a job of its own that holds the key and
   runs no project code. It hands over the very package that was tried.
7. **WinGet is submitted by hand**, as it needs a pull request and Microsoft's contributor agreement.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **Wait for a signature** | Neither registry requires one, and whether SignPath accepts the project is open. |
| **WinGet with the archive now** | No Start menu entry, no file types; WinGet does not move users from one kind of installation to another by itself, so they would have to install once again when the installer comes. |
| **The MSIX package in WinGet** | It is signed only by the Store, and WinGet's `msstore` source is the way to that one. |
| **The archive inside the Chocolatey package** | Makes a package of 75 MB per architecture out of one of a few kilobytes. |
| **Publish to Chocolatey from the release workflow** | The package carries the checksums of the published files, and a refusal by Chocolatey must not make a release look failed. |

## Consequences

- The manifests in `eng/winget` describe the archive until there is an installer; they are not submitted.
- WinGet marks the unsigned application as downloaded from the internet. Started from a terminal it opens
  directly; started from Explorer, Windows asks first, as it does with the archive today. Chocolatey leaves no
  such mark. Only a signature removes the question.
- Each release needs two more submissions.

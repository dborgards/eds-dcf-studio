# ADR 0064 — WinGet and Chocolatey install the released archive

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

1. **Both packages install the zip archives of the GitHub release**, x64 and arm64, unsigned as they are.
2. **The identifiers are `dborgards.EdsDcfStudio` and `edsdcf-studio`.** Both are hard to change later.
3. **Templates in `eng/winget` and `eng/chocolatey`, filled by one script** from the published release, as
   the checksums exist only then.
4. **A workflow of its own tries them on Windows**: install, start, upgrade from the release before,
   remove. It has no secret and publishes nothing.
5. **The maintainer submits by hand.** Both need a personal account, WinGet also Microsoft's
   contributor agreement.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **Wait for signature and installer** | Neither is required, and whether SignPath accepts the project is open. |
| **The MSIX package in WinGet** | It is signed only by the Store, and WinGet's `msstore` source is the way to that one. |
| **The archive inside the Chocolatey package** | Makes a package of 75 MB per architecture out of one of a few kilobytes. |
| **Submit from the release workflow** | Needs tokens of two more services; worth it once the entries exist and the steps are known. |

## Consequences

- WinGet gives a portable application a command and an entry in the installed apps, but no Start menu
  entry and no file associations. Chocolatey's package adds the Start menu entry itself.
- WinGet marks the unsigned application as downloaded from the internet. Started from a terminal it opens
  directly; started from Explorer, Windows asks first, as it does with the archive today. Chocolatey leaves no
  such mark. Only a signature removes the question.
- An installer would close that gap. WinGet does not upgrade from one kind of installation to another
  by itself, so users of the portable entry would have to install once again.
- Each release needs two more submissions.

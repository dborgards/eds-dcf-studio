# ADR 0033 — Linux gets an AppImage before a Flatpak

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-23 |
| Quality goals | Q1 Usability; Q3 Portability; low running cost |
| See also | [Release process](../release-process.md#appimage), [ADR 0002](0002-versioning-and-releases.md) |

## Context

Linux users so far got an archive only: unpack it, put the executable somewhere and register the
desktop entry by hand. The roadmap named AppImage and Flatpak as the easier ways.

## Decision

1. **Every release has an AppImage for x64 and arm64**, beside the archives.
2. **It wraps the executable of the archive** and compiles nothing of its own, so both downloads
   behave the same.
3. **The two foreign tools are pinned by hash.** The AppImage runtime becomes part of the released
   file; its "continuous" build would change without a commit.
4. **It is started before it is released**, on an agent of each architecture.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **Flatpak on Flathub** | Flathub's submission rules do not fit the project at present; among other things it generally does not accept very young projects. |
| **Flatpak from a repository of our own** | Updates by itself, but has to be hosted, and users have to add it first. The sandbox also hands over single files, while saving puts a temporary file and the `.bak` beside the original; it would need access to the folders or another way to save. |
| **`.deb` and `.rpm`** | One package per family of distributions, and updates only with a repository for each. |

## Consequences

- No automatic update and no entry in a software centre: a new version is downloaded by hand.
- Two tools have to be updated by hand from time to time.
- The Linux part of a release is twice as large.

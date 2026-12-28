# ADR 0032 — The macOS bundle is signed in a job of its own, with its libraries beside the executable

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-23 |
| Quality goals | Q1 Usability; low running cost |
| See also | [Release process](../release-process.md#macos-signature), [ADR 0002](0002-versioning-and-releases.md), [ADR 0058](0058-macos-disk-image.md) adds the `.dmg` |

## Context

macOS reports a downloaded, unsigned application as damaged. Avoiding that takes a Developer ID
signature, the hardened runtime and Apple's notarization. All archives are built on Linux, and jobs
that run project code hold no secrets.

## Decision

1. **The archives are still built on Linux.** A macOS job signs the finished bundle. It holds the
   credentials, in the environment `macos-signing`, and never starts the application. Another job
   without credentials does that, on both architectures.
2. **On macOS the three native libraries are files in the bundle**, no longer packed into the
   executable. Packed, they would be unpacked at start and loaded from outside the bundle, where
   neither the signature nor Apple's check covers them; the hardened runtime would need an exception
   for unsigned libraries.
3. **The only exception is `allow-jit`**, which the .NET runtime needs.
4. **Without credentials the release still works**, unsigned and with a warning. Forks and an expired
   membership do not block a release; a half-configured setup does.
5. **Notarization uses an App Store Connect API key**, not the password of an Apple account: it can be
   revoked on its own and does nothing outside App Store Connect.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **Sign on Linux with a third-party tool** | Saves the macOS agent, but the result has to be checked on macOS anyway. |
| **A `.dmg` or `.pkg`** | Nicer to install, but independent of the signature. The archive keeps its name and content, so links and the manual stay right. The `.dmg` remains on the roadmap. |
| **A universal binary** | Twice the download for everyone. |

## Consequences

- A release and a dry run take longer by Apple's check, usually minutes.
- The membership has to be paid every year, and the certificate renewed before it expires.

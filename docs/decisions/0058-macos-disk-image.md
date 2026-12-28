# ADR 0058 — The macOS application also comes as a disk image

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-28 |
| Quality goals | Q1 Usability; low running cost |
| See also | [Release process](../release-process.md#macos-disk-image), [ADR 0032](0032-macos-signature.md) |

## Context

A Mac user expects a download that opens a window with the application and the Applications folder.
So far there is only a `.tar.gz`: it unpacks into a folder in *Downloads*, and nothing says where the
application belongs. ADR 0032 signed the bundle and left the `.dmg` for later.

## Decision

1. **Every release has a `.dmg` for each Mac architecture, beside the archives.** The archives keep
   their name and content, so links and scripts stay right.
2. **The signing job makes it**, from the bundle it has just signed. It runs no project code for that,
   only Apple's `hdiutil`.
3. **Bundle and image are both notarized and both carry their ticket.** With a ticket on the image
   alone, the application dragged out of it would need the network at its first start.
4. **The layout of the window is a file in the repository**, written by a script. The usual way, a
   Finder session controlled by AppleScript during the build, is slow and fails now and then.
5. **The application is started from the image before the release**, on both architectures.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **The `.dmg` instead of the archive** | Breaks existing links and scripts; the archive costs nothing to keep. |
| **A `.pkg` installer** | Needs a second certificate and administrator rights, and there is nothing to install besides the bundle. |
| **`create-dmg` or a similar tool** | Another download beside the signing credentials, for a few lines of `hdiutil`. |
| **A background picture** | Would have to suit the light and the dark appearance; two icons side by side explain themselves. |

## Consequences

- Apple is asked twice per architecture, so a release and a dry run take a few minutes longer.
- A release has two more files. The image is smaller than the archive, about 58 MB instead of 76 MB,
  because it is packed with LZMA, which macOS reads since 10.15.

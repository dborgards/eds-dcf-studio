# ADR 0059 — The Mac App Store gets the same application in a sandbox, and access is kept per file and folder

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-28 |
| Quality goals | Q1 Usability; Q2 no data loss |
| See also | [Release process](../release-process.md#mac-app-store), [ADR 0015](0015-lossless-save-through-updatestring.md), [ADR 0032](0032-macos-signature.md) |

## Context

The Mac App Store takes sandboxed applications only. In the sandbox the application reaches a file when
the user opens or saves it, and nothing beside it: no temporary file, no `.bak`, no EDS that a DCF
names, no `edsdcf-check.json`. After a restart a path alone opens nothing, so the recent files and the
last session would be lost.

## Decision

1. **One application, decided at start.** The same executable runs in both variants; it asks macOS
   whether it is sandboxed. Outside a sandbox `FileGrants.Current` is `null` and every path behaves as
   before.
2. **Access is kept as security-scoped bookmarks**, for each opened or saved file and each folder the
   user chose, in `file-grants.json` beside the settings. They are taken up again by path, so recent
   files and the session stay plain paths.
3. **A folder can be allowed.** *File › Allow folder access…*, also offered where a DCF's EDS is not
   found, opens the folder dialog. Validating a folder allows it too. In an allowed folder everything
   works as outside the sandbox.
4. **It is said when something is out of reach.** Opening a file from a folder that is not allowed
   says in the status line that its EDS and the project rules were not taken into account. Otherwise a
   file would look better than it is.
5. **Saving stays a replacement in one step.** The new content is first tried beside the file. Where that is refused, it
   goes to the folder macOS provides for replacing a file on the same volume. The previous content is
   then copied to `Backups` in the application's own folder, because no `.bak` can lie beside the file.
6. **The Store package is for Apple silicon and macOS 15 or later**, the oldest system .NET 10 supports.
   Other Macs use the direct download.
7. **Its own script and job** (`eng/macos/package-store.sh`), so that the direct download does not depend
   on it. CI starts the variant in the real sandbox and checks that a file comes back after a restart.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **Avalonia's bookmarks** | Tied to storage items that have to be kept open, while the application works with paths. |
| **Writing into the file itself** | The sandbox allows it, but a crash or a full disk would leave half a file. |
| **Asking for the folder at every file** | A dialog nobody expects, for something many files do not need. |
| **A universal package** | A .NET single-file executable cannot be joined for two architectures. Intel can still be added to the Store later. |

## Consequences

- Comparing files from the command line (`--diff`, `git difftool`) does not work in the Store variant:
  the sandbox does not hand over paths from a terminal.
- Project rules also apply from a folder above the file. The sandbox does not tell whether there are any
  above the allowed folder, and a warning at every file would be wrong for most projects. The message
  after allowing a folder therefore says that such rules need the folder they lie in.
- In a folder that is not allowed the backup is hard to find for the user.
- The application calls Core Foundation directly for the bookmarks.

# ADR 0063 — The application does not look for updates, it links to them

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-31 |
| Quality goals | Q1 Usability; the constraint "Offline" |
| See also | [SECURITY.md](../../SECURITY.md), [ADR 0033](0033-linux-appimage.md), [ADR 0059](0059-mac-app-store.md) |

## Context

The roadmap had a notification about new versions: opt-in, off by default, and the only network access
of the application. Even so, "no network access" would have become "none, unless switched on". Users in
restrictive company networks and their security reviewers rely on the short sentence.

## Decision

1. **The application makes no connection to find out about a new version**, not even as an option.
2. The Help menu and the search have **"Look for a new version"**. It hands the address of the latest
   release on GitHub to the operating system, which opens it in the browser, like the links in the
   About panel.
3. **Not where a store installed the application.** The Microsoft Store and the Mac App Store update it
   themselves, and the Mac App Store allows no other way. The application recognises the
   package manifest beside the executable on Windows and the sandbox on macOS, and leaves the entry
   out.

## Consequences

- Nobody is told about a new version, a security fix included. Whoever does not use a store has to look,
  or watch the releases on GitHub.
- The user compares the version on the page with the one in the About panel.
- "No network access" stays true without a condition.

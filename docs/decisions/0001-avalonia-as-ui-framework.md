# ADR 0001 — Avalonia as the UI framework

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-20 |
| Quality goals | Q1 Usability, Q3 Portability, Q5 Maintainability ([arc42 §1.2](../architecture/arc42.md#12-quality-goals)) |

## Context

The application has to run on Windows, Linux and macOS from one code base, look and behave the
same on all three, and be maintainable by one person whose experience is in .NET, C#, XAML and
MVVM. It is built on EdsDcfNet, a .NET library, so the UI must be able to use .NET types directly.

It is a dense, keyboard-heavy engineering tool: trees and tables with thousands of rows, split
panes, in-place editing. It works offline on confidential files, and is distributed without an
installer.

## Decision

**Avalonia** (version 12, Fluent theme) with XAML, compiled bindings and the MVVM pattern.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **WPF** | Windows-only. The predecessor viewer was WPF; portability is the reason this project exists. |
| **Avalonia XPF** (WPF on other platforms) | Commercial licence, which the constraints rule out; it would also carry WPF's control set forward rather than a current one. |
| **.NET MAUI** | No Linux desktop support; desktop is a secondary target of a mobile-first framework. |
| **Uno Platform** | Viable. Its desktop target also renders with Skia. Smaller desktop-tool ecosystem and less WPF-like than Avalonia, which matters for existing XAML experience. |
| **Web UI in a shell** (Electron, Tauri, Photino; Blazor Hybrid) | Two technology stacks and a bridge between them for every call into EdsDcfNet; larger footprint (Electron) or dependence on the system web view (Tauri, Photino), whose behaviour differs per platform. Dense desktop interaction — virtualized grids, keyboard navigation, native file dialogs, drag and drop — is more work to get right. |
| **Qt** (C++/QML or Python) | Excellent for this kind of tool, but not .NET: EdsDcfNet would have to be hosted or re-implemented. Licence terms need care. |
| **Native UI per platform** | Three applications. Not feasible for one maintainer. |

## Consequences

**Good**

- One UI code base; the same pixels on every platform, because Avalonia draws its own controls.
- XAML, data binding and MVVM carry over from WPF; the view-model layer of the predecessor project
  fits unchanged in structure.
- Compiled bindings turn binding mistakes into build errors.
- A headless platform makes view tests run in CI on machines without a display.
- MIT licence. Self-contained single-file publishing works for all six targets from one Linux
  agent.

**To live with**

- Controls are not the platform's native ones. Platform conventions (menu bar on macOS, shortcut
  modifiers, file dialogs) need deliberate attention; file dialogs and the macOS menu are native
  through Avalonia, the rest is ours to respect.
- Major versions bring breaking changes. The layering confines them to the App project (ADR 0005).
- The control set is smaller than WPF's commercial ecosystem. In particular the tree data grid is
  not available under a permissive licence — the object table of milestone M1 needs its own
  decision (arc42, R7).
- Accessibility support is less mature than in native toolkits and has to be verified per
  platform (roadmap, M7).
- A self-contained executable is about 100 MB unpacked.

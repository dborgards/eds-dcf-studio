# ADR 0005 — Core / Presentation / App, enforced by tests

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-20 |
| Quality goals | Q5 Maintainability, Q3 Portability |

## Context

The application is developed by one person, largely with coding agents. Experience from the
predecessor project: an agent will follow a structure it can see and is stopped by a failing
build, but it will not reliably follow a rule that exists only as prose.

Most of what the application does — filtering, selection, validation summaries, later editing and
undo — is independent of how it is drawn. Code that is independent of the UI framework is cheaper
to test, survives UI framework upgrades, and can be reasoned about without a running application.

## Decision

Three projects with one direction of dependency:

```
EdsDcfStudio.App  ──►  EdsDcfStudio.Presentation  ──►  EdsDcfStudio.Core  ──►  EdsDcfNet
   (Avalonia)             (CommunityToolkit.Mvvm)
```

| Project | Owns | Must not reference |
| --- | --- | --- |
| **Core** | Documents, file I/O, settings; later editing commands, comparison, PDO model | UI frameworks, MVVM libraries, the other two projects |
| **Presentation** | View models, UI text, interfaces for platform services | Avalonia, the App project |
| **App** | Views, styles, platform service implementations, composition root | — |

- The "must not reference" column is checked by `ArchitectureTests` against the compiled
  assemblies.
- Whatever needs the platform — file dialogs, theme switching — is an **interface in Presentation**
  implemented in App.
- **Code-behind** is limited to what is inherently view-level: drag and drop, platform shortcut
  modifiers, focus handling.
- One **test project per layer**; behaviour is tested in the lowest layer that can express it.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **One project**, folders for layers | Nothing stops a view model from using an Avalonia type; the boundary erodes one convenient shortcut at a time. |
| **Two projects** (Core + App with view models) | View models would compile against Avalonia and be testable only with it; the temptation to reach into controls from view models returns. |
| **Feature slices** (a project or folder per feature across all layers) | Attractive once there are several substantial features. Today there is one screen; slicing can happen inside the layers later without changing this decision. |
| **Clean Architecture with separate Domain, Application and Infrastructure projects** | More projects than there is code to put in them. The domain model is the library's (ADR 0003), which removes most of what a Domain project would hold. |
| **Architecture test library** (ArchUnitNET, NetArchTest) | The two rules that matter are assembly-reference rules, expressed in a dozen lines of reflection. A library becomes worthwhile when rules about namespaces or naming are added. |

## Consequences

**Good**

- A layering violation fails the pull request that introduces it.
- Two of three projects, and most tests, never see the UI framework; an Avalonia upgrade touches
  one project.
- The structure answers "where does this go?" for contributors and agents alike.

**To live with**

- An interface and an implementation for every platform capability, even when there is only one
  implementation.
- Text resources live in Presentation, not next to the views that show them, because view models
  need them too.
- Three projects and three test projects for what is, at milestone M0, a small code base. The
  structure is sized for the roadmap, not for today.

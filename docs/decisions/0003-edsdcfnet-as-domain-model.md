# ADR 0003 — EdsDcfNet's model is the domain model

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-20 |
| Quality goals | Q2 Correctness and losslessness, Q5 Maintainability |

## Context

EdsDcfNet reads a device description into a typed object model — `ElectronicDataSheet`,
`DeviceConfigurationFile`, `ObjectDictionary`, `CanOpenObject`, `CanOpenSubObject`, `DeviceInfo` and
some thirty more types — and writes that model back. To support round trips, the model also carries
what the library does not interpret: unknown keys, additional sections, their order, preserved XML
content.

An application built on a library usually wraps the library's types in its own, to stay
independent of it. The predecessor viewer did exactly that (an `IEdsFileParser` returning its own
entry and metadata types).

Three things are different here:

- The library and the application have the **same maintainer** and the same subject. The library's
  model *is* the maintainer's best understanding of the domain.
- The application is meant to **edit and save**. A second model would have to carry every field —
  including the "unknown" content kept for round trips — there and back, or the mapping would be
  where data gets lost.
- The model is **large**. A parallel hierarchy would roughly double the code that has to change
  whenever a format detail is added.

## Decision

The application uses **EdsDcfNet's model types as its domain model**. There is no mapping layer
and no parallel type hierarchy.

- **Core** adds only what the library has no reason to know: `DeviceDocument` (a model plus its
  path and format) and services around it. Calls into the library's *entry points* — reading,
  writing, validating — are made in Core only.
- **Presentation** wraps model objects in view models for display and, later, editing. View models
  hold references to model objects; they do not copy the model.
- **Views** bind to view models, and to model properties where a view model would add nothing
  (for example the read-only device summary).
- Library **exceptions do not leave Core**: they are translated into `DeviceDocumentException`
  with a reason code.
- If the model lacks something the application needs, it is **added to the library**, not worked
  around in the application.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **Anti-corruption layer**: own domain types, mapped from and to the library's | Doubles the model; every mapping is a place to lose round-trip data; protects against a risk — the library changing under us — that the shared maintainer controls directly. |
| **Own model for viewing now, library model for editing later** | Two representations of the same file in one application, and a rewrite of the viewer when editing arrives. |
| **Interfaces over the library types** | An abstraction with one implementation, written only to be able to say the dependency is abstract. |

## Consequences

**Good**

- Nothing is lost between file and screen; what the library preserves, the application preserves.
- A new format detail is implemented once, in the library, and is available to the application.
- Less code, and the application exercises the library's real API — it is the library's largest
  integration test.

**To live with**

- **The application is coupled to the library's public API.** A breaking change there is a
  breaking change here. Accepted: both are released by the same person, and the coupling is the
  point. EdsDcfNet 2.0 will be adopted in one dedicated pull request once it is stable.
- The library's model is **mutable and has no change notification**. Editing therefore goes
  through commands that change the model *and* tell the view models (arc42 §8.8); nothing may
  modify a model object behind the view models' backs.
- View models must not outlive their document, or they keep its model alive.
- Unit tests of view models use real model objects — in practice, real files. That is the
  intended test style (arc42 §8.7), not a compromise.

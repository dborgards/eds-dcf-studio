# ADR 0027 — An object group is an EDS file, and inserting is a take-over

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-22 |
| Quality goals | Q1 Usability, Q2 Correctness |
| See also | [ADR 0003](0003-edsdcfnet-as-domain-model.md), [ADR 0017](0017-object-lists-and-structure-changes.md), [ADR 0024](0024-differences-taken-over-and-checked.md) |

## Context

The same objects are needed in several devices: a manufacturer's own diagnostic objects, a set of
PDO parameters, the objects of a profile. The roadmap asks for saving a selection and inserting it
elsewhere.

## Decision

1. A group is an ordinary EDS file with nothing but the chosen objects. The user decides where it
   lies, so groups can be shared and kept under version control. There is no format and no library
   folder of our own.
2. "Insert objects…" takes objects from any device description: a group, another device, or one of
   the templates of the application. The template of the document's own profile is chosen first. The
   list thus also shows which objects of the template the document lacks.
3. Whole objects are saved and inserted. A selected sub-object stands for its object.
4. An object whose index is taken is shown, but cannot be inserted. Nothing is replaced; the
   comparison is the place for differences between two objects.
5. Inserting uses `TakeOver`: the change is tried, only what a save keeps is made, and it is one step
   of the history.
6. The objects of a chosen file are ticked, those of a template are not. Who chooses a file means its
   objects; a template has many that a device may do without.

## Consequences

- A group opened on its own has validation findings, because it lacks the mandatory objects.
- Configured values, `Denotation` and upload and download files of a DCF are not saved in a group: an
  EDS describes a kind of device, not a node. Inserted straight from a DCF into a DCF they come along.
- Object links and other raw sections of an object are not saved in a group.
- Which objects a profile requires is not known from the list. The templates are examples; the
  validation of the profile decides.
- The numbers of PDOs in `[DeviceInfo]` do not follow inserted PDO parameters.

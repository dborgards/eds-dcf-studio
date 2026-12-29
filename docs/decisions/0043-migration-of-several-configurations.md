# ADR 0043 — Several configurations are migrated in one list, each with its own decisions

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-25 |
| Quality goals | Q1 Usability, Q2 Correctness |
| See also | [ADR 0003](0003-edsdcfnet-as-domain-model.md), [ADR 0036](0036-dcf-checked-against-its-eds.md), [ADR 0039](0039-dcf-migration.md) |

## Context

[ADR 0039](0039-dcf-migration.md) migrates one DCF at a time. A machine builder has the same device in
many machines, or several times in one: the rules are the same for all of them and most of the questions
too, but the values and the node-IDs are not. And an XDC had to be converted to a DCF first, which
loses what only the XML format can say.

## Decision

- **A list above the parameters, not a second view.** Several configurations are chosen at once. The new
  version and the rules hold for all of them. The view below always shows one, the chosen row, with
  everything that is there for a single configuration. The old version is the one that was chosen, or for
  each configuration the one found beside it.
- **Decisions belong to one configuration.** They can be used for the others on request, and then only where
  the question is the same: the same parameter with the same values. A PDO mapping is answered as a
  whole or not at all. What was decided there before stays. So "keep 800" for one machine never decides about
  the 900 of another.
- **Writing is one step, and replaces nothing.** All configurations without an open decision are written, each
  beside its old file as `<name>-migrated`. The files are read again right before. An existing file is
  left alone and named, also one that another program makes at that moment: the file system decides whether the
  name is free. A single configuration still opens as an unsaved document.
- **A row says why it cannot go on**: a missing node-ID, a file that cannot be read, a format that does
  not go with the others. It does not hold up the rest.
- **An overview report** has one row for each file, then the notes, decisions and lost values of all of
  them.
- **XDC goes with XDD, DCF with EDS.** The new file has the format of the old one. The two are not
  mixed, because the parts that only one format has would be lost without a word; converting first
  names those losses ([ADR 0022](0022-conversion-reports-its-losses.md)). An XDC names no source, so the old XDD is the one with its name,
  as in the check against the data sheet (ADR 0036).
- **What was replaced in place is not the old version.** Where the file found as the old version is the
  chosen new one, there is no old one, and the note says so.

## Consequences

- Values that an XDC gives to parameters of its `ApplicationProcess` instead of objects are not
  read by EdsDcfNet as values of the objects. They are not taken over, and a note says so.
- XML comments of an XDD are not in the new XDC, as in every new document.
- A default that depends on the node-ID has another value in each node, so a decision about it is not
  the same question and has to be made for each.
- The list and the decisions are not stored; the rules are.

## Alternatives considered

- **Decide once for all.** Fewer clicks, but a decision would silently cover values nobody looked at.
- **Ask for a target folder.** Files of the same name from two machines would collide. Beside the old file
  they cannot.
- **Open every new file as a document.** With many machines that is a row of unsaved tabs to go through.

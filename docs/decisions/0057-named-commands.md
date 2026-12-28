# ADR 0057 — Name the rail, and give the menu and the object's actions a button

## Context

After [ADR 0055](0055-view-bar.md) and [ADR 0056](0056-one-search.md) three kinds of functions were still hard to
find: the views of the activity rail were bare icons, what can be done with an object was in its context menu
only, and the menu with every command existed on macOS alone. The command bar had two buttons more than it
could name: "Validate", although the findings follow every change, and the folder icon, which the rail has too.

## Decision

- **The rail has names** below its icons. It is 24 px wider; the inspector opens 24 px narrower instead, so that
  the table of the opening window still shows every column.
- **The menu is built once** (`MainMenu`) and shown twice: as the menu bar on macOS, behind a button in the
  command bar on Windows and Linux. The button's entries are made from the native menu each time it opens, so a
  new entry needs one place. The window keeps its key bindings there; the menu only shows them.
- **"Actions" at the selected object** has the entries of the context menu, greyed out where they do not apply.
  The context menu stays, and leaves out what does not apply.
- **"Validate" is in the findings panel** as "Validate again": what it adds to the automatic validation is
  reading the rule and data sheet files again, and its result is there.
- **The folder button leaves the command bar.** "Validate folder…" is in the folder view, the search and the menu.
- **The "+" of the object list says "Add"** where the pane has room.

## Alternatives considered

- *A classic menu bar on Windows and Linux:* a whole line for what the search and the bar already offer.
- *Names of the rail in a tooltip only:* that is what there was.

## Consequences

- A command that belongs in a menu goes into `MainMenu`; both platforms get it.
- "Validate" is one click further away from the eye for people used to the command bar. It stays in the search,
  the Go menu and the panel.

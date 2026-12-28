# ADR 0056 — One search for objects and functions

## Context

The field in the command bar looked like the search of the application, but only narrowed the object list.
Functions were found in the command palette, which has a shortcut and nothing on screen that leads to it. The
palette knew a function by its title only ("Export object dictionary…", not "Excel"), and left out what could
not run, so that a search for "SRDO" in a file without SRDOs looked as if there were no such function.

## Decision

- **The field in the command bar is the search for everything.** It is a button that looks like a text box and
  opens the palette, which unfolds in its place. There is one implementation and one keyboard handling.
- **The list filter stands above the object list**, where its effect is. Beside a table it shares the line with
  the heading, as the table needs the height.
- **A function has a place and further words** (`PaletteCommand.Place`, `PaletteCommand.Keywords`). Both are keys of
  the string tables, so every language has its own words; the place is shown, the words never are.
- **What cannot run says why** (`PaletteCommand.Unavailable`), but only for an input that finds it, below
  everything that can run. A command without a reason (zoom at its limit, an undo without a change) is left out.
- **Functions named so come before the objects**, unless the input is an index: "PDO" finds 50 objects in a
  large file, and the PDO table would be below them.

## Alternatives considered

- *Filter the list and search functions in the same field:* one input with two effects, and the list would jump
  while somebody looks for a function.
- *Match similar words instead of a word list:* it cannot get from "delete" to "Remove", and nobody could say why
  something is found.

## Consequences

- A new function needs an entry in `MainWindowViewModel.Palette.cs` with its place, a reason if it can be
  unavailable, and words where people may call it something else.
- The words are translated without a review by native speakers, as the other texts are.

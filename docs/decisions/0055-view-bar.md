# ADR 0055 — Give every view of a document a name and a fixed place

## Context

The window grew one toggle at a time. The views of a document were icons above the object dictionary,
whose captions disappeared in a pane narrower than 420 px, and the pane opens at 320 px. The overview had
no button at all. The CAN-ID table and the identity comparison were tabs of a dialog behind "Device
analysis", target compatibility was an expander in the overview, and the exports were spread over
buttons in views, that dialog, the command palette and the macOS menu. Functions were there, but
people no longer found them.

The basic layout is good and stays: objects on the left, content in the centre, the selected object on
the right, findings below.

## Decision

- **A view bar** below the document tabs names every view: Overview, PDOs, SRDOs, CAN-IDs, Profile,
  Node-IDs, Target systems, Source. A name never disappears: a narrow window first loses the icons,
  then the captions of the two menus, and then the names wrap. A view that a file cannot have
  (SRDOs, target systems for XDD and XDC) is not offered.
- **One view at a time**, held in one property, `DocumentViewModel.Pane`. Beside the tree there is always
  one. The table takes the place of the overview, as before, and may stand alone; choosing the view that
  shows, or the cross at the end of the names, closes it there.
- **The device analysis dialog is gone.** The CAN-IDs are a view, with a map of the ranges, and are read
  again after each change. The identity comparison and its choices (ADR 0053) are a card of the overview.
  The list of PDOs was the one the PDO view already has. Target compatibility (ADR 0046) is a view; the
  matrix (ADR 0049) opens from it.
- **Two menus** at the end of the bar answer the questions "how do I get this out?" and "what can I make
  of it?": **Export** has all reports about the document, **Reuse** has comparing, creating a DCF, a new
  device, converting and migrating. What cannot run now is greyed out and not hidden, so that it is found
  in the same place every time. Buttons inside a view that lead to the same commands stay.
- The command palette and the macOS menu have the same views and exports. The palette no longer offers to
  hide a view: another one is chosen, or the overview.

## Consequences

- A new view is a value of `DocumentPane`, a button in the bar, an entry in the macOS menu and the palette.
  A new report is an entry in the Export menu. Neither needs a new place.
- The bar costs one line of height. The tree gets the line back that the icons took.
- A view exists from the first time it shows, and is read again only while it is in sight, so that
  opening a large file does not pay for views nobody looks at.

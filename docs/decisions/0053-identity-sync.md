# ADR 0053 — Reconcile identity one field at a time

The identity card of the overview offers a preview for mismatched vendor,
product and revision values. Each choice starts unchanged and names its
destination, current value and replacement. The serial number has no
counterpart. Missing and unresolved values require manual inspection.

Only existing writable fields participate. A configured value takes
precedence over the default. The revision header of an XDD or XDC
is offered unless its firmware version is a text or is there more than once
([ADR 0015](0015-lossless-save-through-updatestring.md), addendum of 2026-12-31). Review tabs never offer edits.

Apply records one undoable command, and the card shows the new results. Saving still uses the normal document workflow.

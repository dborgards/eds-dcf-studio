# ADR 0053 — Reconcile identity one field at a time

**Device analysis → Identity** offers a preview for mismatched vendor,
product and revision values. Each choice starts unchanged and names its
destination, current value and replacement. The serial number has no
counterpart. Missing and unresolved values require manual inspection.

Only existing writable fields participate. A configured value takes
precedence over the default. The XML revision header is excluded because
a lossless update cannot persist it. Review tabs never offer edits.

Apply closes the snapshot and records one undoable command. Reopen analysis
to inspect the new results. Saving still uses the normal document workflow.

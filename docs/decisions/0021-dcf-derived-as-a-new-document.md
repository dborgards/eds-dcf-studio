# ADR 0021 — A DCF is derived as a new document, from the model

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-22 |
| Quality goals | Q2 Correctness, Q1 Usability |
| See also | [ADR 0003](0003-edsdcfnet-as-domain-model.md), [ADR 0015](0015-lossless-save-through-updatestring.md) |

## Context

A DCF is the EDS of a device plus what one node of a network is given. It is a new file, so there is
no original text a lossless save could update. EdsDcfNet converts an `ElectronicDataSheet` into a
`DeviceConfigurationFile`, but it copies `$NODEID` expressions without evaluating them, names a
network "CANopen Network" with number 1, replaces the description and raises the file revision.

## Decision

1. The DCF is made from the model of the open EDS, so unsaved changes are in it, and is a new,
   unsaved document that the library's writer saves (CR LF, UTF-8 without a byte-order mark). The EDS
   is not touched.
2. Core undoes what the converter invents: network name and number are only what the user states,
   description, file version and revision are those of the EDS, `LastEDS` is the name of the EDS file
   (empty for one never saved), `CreatedBy` and `ModifiedBy` are the application.
3. Where a value uses `$NODEID`, `ParameterValue` gets the number (hexadecimal for unsigned types),
   evaluated by EdsDcfNet; `DefaultValue` keeps its spelling. An expression that does not fit its
   data type gets no value. Nothing else gets a `ParameterValue`.

## Consequences

- `;` comments and the layout of the EDS are not in the DCF. Sections and keys the library keeps as
  text are.
- A DCF holds the numbers, not a link: a later change of the node-ID has to evaluate them again,
  which is for the step that makes the commissioning editable.

## Addendum (2026-12-22): configured values follow the node-ID

The commissioning is now edited in the DCF. A change of the node-ID re-renders everything that
evaluates `$NODEID`, but a `ParameterValue` is a number in the file.

- When the node-ID changes, a `ParameterValue` follows when the entry's `DefaultValue` contains
  `$NODEID` and the configured value is, as a number, that default with the **old** node-ID: it is
  what this decision's point 3 filled in (or what a user typed to the same effect) and nobody has
  moved it since. It gets the default with the new node-ID, in the base it is written in
  (hexadecimal stays hexadecimal, with its leading zeros).
- Any other configured value is the user's and stays, as does one that is an expression itself.
- The values follow in the same undo step as the node-ID, and the status line says how many did.
- Nothing follows from a DCF without a node-ID (0), since nothing was evaluated for it, nor where
  the default cannot be evaluated with the new node-ID; there the old number stays, and the user is
  told ([ADR 0034](0034-node-id-formulas-for-every-node.md)).

The rule is judged from the file alone, without a record of where a value came from: a value the
user typed that happens to equal the evaluated default follows too.

## Addendum (2026-12-31): a missing node-ID is not node 1

The reader takes 1 for a DCF whose `NodeID` is missing, empty or no number, and marks it as assumed. That 1 is the
address of nobody, and it must not turn into one by a migration, a DBC export or a save.

- `StatedNodeId` in Core is the only place that answers which node a configuration is for
  (`DeviceDocument.NodeId`). Formulas, signatures, comparison, reports, the network and the migration ask it.
  Without a node-ID a formula has no number, and the migration and the DBC export refuse or ask.
- The field in the commissioning is empty then. Entering 1 is a change like any other, and undo makes
  the field empty again; when the node-ID was saved in between, its line is removed from the file.
- An XDC cannot leave the node-ID out. The conversion report lists the 1, and a bit rate the DCF does not state, as added.
- EdsDcfNet offers the mark since 1.25.0 (`DeviceCommissioning.IsNodeIdAssumed`), leaves an assumed node-ID out
  of a DCF and writes one that was entered, also 1. The studio adds nothing to that when it saves.
- The same holds for a missing `Baudrate`, which the reader takes for 250 (`StatedBitRate`): the card shows none, a
  chosen one is written, undo takes it out again, and the migration and copied objects do not turn it into one.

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

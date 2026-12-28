# ADR 0034 — `$NODEID` formulas are judged for every node-ID, in a view of their own

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-24 |
| Quality goals | Q2 Correctness, Q1 Usability |
| See also | [ADR 0003](0003-edsdcfnet-as-domain-model.md), [ADR 0021](0021-dcf-derived-as-a-new-document.md) |

## Context

A formula like `$NODEID+0xF0` in an UNSIGNED8 works for node 5 and has no result for node 20. The
validation of EdsDcfNet reports that a formula does not fit its data type, but not for which node-IDs,
and it does not look at what a COB-ID formula means as a CAN-ID. When the node-ID of a DCF changes, a
configured value follows its formula (ADR 0021); where the formula has no result with the new node-ID,
the old number stayed without a word.

## Decision

1. `NodeIdAnalysis` in Core finds the formulas in `DefaultValue`, `ParameterValue`, `LowLimit` and
   `HighLimit` and evaluates each for the node-IDs 1 to 127. EdsDcfNet does the arithmetic.
2. A formula has a problem, with the node-IDs it occurs with, when
   - it has no result at all, or one the data type cannot hold;
   - the value is outside the limits, or `LowLimit` is greater than `HighLimit`;
   - as COB-ID of SYNC, TIME, EMCY, SDO or PDO it needs more than 11 bits without bit 29, has a CAN-ID
     that CiA 301 restricts, or has the CAN-ID of another object of the device and one of the two is
     sent. Objects that are switched off take no part. Two objects may receive the same frame.
3. It judges the device type. In a DCF the number in a `ParameterValue` belongs to one node and is not
   judged; a formula there is.
4. The result is a view in the place of the overview, like the source, the PDOs and the profile objects.
   It adds no finding to the validation: rules live in EdsDcfNet, so that `edsdcf-check` and the
   application judge a file the same way. Since EdsDcfNet 1.22 the library has rules for the CAN-IDs
   too (`COB001` to `COB003`), and the validation reports them. They read EDS and DCF text; an XDD or XDC is
   written as one for them, in memory only, as for the profile rules ([ADR 0028](0028-profile-objects-from-the-validation-rules.md)).
5. After a change of the node-ID, the status line names the formulas that lost their result. A warning
   below the node-ID names all formulas without a result for it. It is worked out from the document, so
   it follows undo and is there again when the file is opened.

## Consequences

- The configured value of such a formula is not changed or removed; which number is right is for the
  user to say.
- Reports and the folder validation contain the CAN-ID problems as findings, in all four formats.
  An XDD or XDC with something no EDS or DCF can hold, such as a name with a line break, is the exception: its
  report does not name the check, and only this view shows them. `edsdcf-check` reads XDD and XDC without these rules.
- Two nodes of the same type can still collide, for instance `$NODEID+0x1C0` of node 65 with
  `$NODEID+0x200` of node 1. That is a question about a network, which one file does not describe; the folder validation
  answers it for the configurations of a folder ([ADR 0045](0045-devices-of-a-folder-as-a-network.md)).
- SRDOs (0x1301 and up) and the EMCY consumer object (0x1028) are not checked as COB-IDs.

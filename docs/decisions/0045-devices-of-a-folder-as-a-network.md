# ADR 0045 — The configurations of a folder are compared as devices of one network

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-25 |
| Quality goals | Q2 Correctness, Q1 Usability |
| See also | [ADR 0010](0010-shared-validation-path-and-folder-summary.md), [ADR 0034](0034-node-id-formulas-for-every-node.md) |

## Context

Two devices on one bus must not have the same node-ID, and no two of them may send with the same CAN-ID.
Each file can be right by itself and the network still not work, for instance with `$NODEID+0x1C0` of node 65
and `$NODEID+0x200` of node 1. A nodelist project (CiA 306-3) would say which devices belong together, but
many machines have just a folder with their DCF files.

## Decision

1. The folder validation does the comparison. It reads all files of a folder already.
2. A network is the DCF and XDC files with a node-ID in **one folder, subfolders not included, with the same
   `NetNumber`**. No number counts as a number of its own. Files that differ only in their extension and have the
   same node-ID and network number are one device: a DCF and the XDC it was converted to.
3. There are two conflicts:
   - **the same node-ID**;
   - **the same CAN-ID, sent by devices with different node-IDs**. Those with the same node-ID share most of
     their CAN-IDs, and the first conflict says what is wrong. Any number of devices may receive a frame.
4. The CAN-IDs are those of SYNC, TIME, EMCY, SDO and PDO, read as in ADR 0034, and of the SRDOs a device sends.
   The configured value counts before the default, `$NODEID` is the node-ID of the file, and what is switched
   off takes no part. A CAN-ID that needs more bits than its frame has is left to the check of the file.
5. A conflict is **no finding of a file**. It stands above the table and in a part of its own in the four reports,
   and it changes neither the totals nor the state of a file. So a row still says what a tab says (ADR 0010).

## Alternatives considered

| Alternative | Why not |
| --- | --- |
| All files of the scan are one network | A folder with one subfolder for each machine would report every node-ID as a conflict. |
| Ask the user which files belong together | A question before every run; the folder answers it in most cases. |
| Wait for nodelist projects | They need an editor and a file many machines do not have. They can use the same comparison later. |

## Consequences

- Devices that lie in a subfolder each are not compared. Neither are two files where only one states a
  network number.
- Variants of one machine in the same folder are reported as conflicts.
- The bit rates of the devices are not compared.
- `edsdcf-check` does not know the check, so a pipeline does not find these conflicts.

# ADR 0061 — One DBC file for the devices of a network

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-29 |
| Quality goals | Q2 Correctness, Q1 Usability |
| See also | [ADR 0060](0060-dbc-export.md), [Reports](../reports.md#can-database-dbc) |

## Context

A trace has the frames of all devices, and an analyser wants one database for the bus. Files of single devices
cannot simply be joined: a frame that one device sends and another receives is in both, under two names.

## Decision

1. **The folder view exports the network it has found**: the DCF and XDC files with one network number, two or
   more. An EDS or XDD has no node-ID and is not part of it. The files are read again for the export.
2. **A frame is one message, that of its sender.** An RPDO with the same identifier makes its device a receiver
   of the signals whose bits it maps. The comment of the message names the RPDO. Without a sender in the
   folder, which is often a controller, the first RPDO describes the frame.
3. **What collides is left out and named.** Of several devices with one node-ID the first one counts, and of
   several TPDOs with one identifier too. The folder view shows these conflicts already.
4. **One file for each network.** A DBC file is about one bus; with several networks each has its own question
   for a place, so the export also works where only chosen files may be written (ADR 0059).
5. **All devices of a network or none.** When a file can no longer be read, nothing is written for its network.
   The other networks are exported, and the failure is reported at the end.
6. **No network with an open contradiction.** When a DCF and an XDC of one device say different things
   ([ADR 0045](0045-devices-of-a-folder-as-a-network.md), addendum), nobody has said which of them counts. The
   network is not exported until one of them is out of the folder; the status line names both.
7. **The conflicts are those of the scan.** All files of the network are read again for the export, also a
   converted one that counts for no device of its own. When one of them has another node-ID, node name, network
   number, bit rate or CAN-ID than at the scan, the folder has to be validated again first.

## Consequences

- When sender and receiver divide a frame differently, the file shows the division of the sender. It is no check
  of the mappings against each other.
- After a cancelled run only the devices reached so far are in the file. A comment for every node names its file.

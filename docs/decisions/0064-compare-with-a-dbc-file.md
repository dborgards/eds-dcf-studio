# ADR 0064 — Comparing the PDOs of a device with an existing DBC file

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-31 |
| Quality goals | Q2 Correctness, Q1 Usability |
| See also | [ADR 0060](0060-dbc-export.md), [ADR 0061](0061-dbc-of-a-network.md) |

## Context

Many machines have a DBC file already, made by hand or by another tool. When the mapping of a device changes,
the file goes on being used and shows wrong values, and nobody notices.

## Decision

1. **Compared is how a frame is read**, not the text of two files. The device side is what the export would write
   (`DbcFile.Messages`), so an exported file has no difference to its device.
2. **Messages belong together by CAN identifier, signals by the bits they take.** The names in a DBC file are free.
   They are shown and never count.
3. **Differences and notes are kept apart.** With a difference the two read a frame in different ways: message or
   signal missing, other length, bits, byte order, data type, factor, offset or unit. A note changes no value: an
   object divided into several signals (bits that no signal takes, such as reserved ones, are named), a scaling
   or unit only one of them states, another range or cycle, and a PDO that is not in use here.
4. **What the device description does not state cannot contradict.** An EDS seldom has a scaling, and a DBC file
   often adds one.
5. **Messages of other devices and services are counted, not listed.** The DBC file of a machine has many.
6. **A reader of our own, for the few statements this needs** (`BO_`, `SG_`, `SIG_VALTYPE_`, `GenMsgCycleTime`).
   A signal it cannot read is counted and named as missing. The DBC file is only read.

## Consequences

- One document is compared at a time, not the network of a folder. The DBC file can be that of the whole bus.
- Extended multiplexing, value tables and receivers are not compared.
- Two scalings that mean the same in different units, such as 0.001 bar and 1 mbar, count as a difference.

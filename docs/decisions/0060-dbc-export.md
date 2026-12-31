# ADR 0060 — The PDOs of a device as a DBC file

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-29 |
| Quality goals | Q2 Correctness, Q1 Usability |
| See also | [ADR 0037](0037-pdo-simulator.md), [ADR 0044](0044-scaling-and-units-in-the-simulator.md), [Reports](../reports.md#can-database-dbc) |

## Context

Bus analysers read traces with a CAN database, the DBC file. What it needs for the process data of a
CANopen device is in the device description: identifiers, mapping, data types, and scaling and unit where
the file states them. Typing it again is slow and goes wrong unnoticed.

## Decision

1. **One device, its PDOs.** A PDO becomes a message, a mapped object a signal; a gap is left free. Places,
   data types and scaling come from the `PdoLayout` of the simulator, so both read a frame the same way.
2. **Only what is certain is written.** A PDO that is switched off, has no identifier or identifier 0, one of
   more than 11 bits without the flag for 29 (cut to 11 bits it would be the identifier of another frame), no
   complete mapping of up to 64 bits, or the identifier of another PDO of the device is left out. The comment
   of the file says which and why, and the status line how many.
3. **A node-ID is asked for, never assumed**, when the document has none. A DBC file has fixed identifiers.
4. **Names carry the address**: `Statusword_6041_00`, and `Drive_5_TPDO1` with the node-ID. They stay the
   same whatever else is mapped, and are unique also when files of several nodes are merged. They are cut to 32
   characters, which every tool reads; the comment has the full name.
5. **Factor and offset are converted.** CiA 311 calculates `(value + offset) * multiplier`, a DBC file
   `value * factor + offset`, so the offset is multiplied. A scaling that cannot be read gives the raw value
   without a unit.
6. **The event timer is the cycle** (`GenMsgCycleTime`) of a TPDO with transmission type 254 or 255. For an RPDO
   it is a time limit and not written.
7. **`LowLimit` and `HighLimit` are the value range**, converted with factor and offset. With one limit only,
   an integer has the end of its mapped bits at the other side. A REAL then has no range, and neither has an
   object without limits: `[0|0]`, which the tools read as "not stated".
8. **Windows-1252 with CR LF**, which the tools expect. A letter it lacks becomes `?`; Ω is written "Ohm".

## Consequences

- An EDS often has PDOs switched off that a machine uses. The DCF of the machine is the better source.
- The range is what the device description allows. A device can still send another value, which a tool may then
  mark. The allowed values of an XDD parameter are not used.
- SRDOs, SDOs, EMCY and other services are not in the file, nor are multiplexed PDOs.

# ADR 0037 — A PDO simulator that reads frames, finds counterexamples and keeps test cases

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-24 |
| Quality goals | Q2 Correctness, Q1 Usability |
| See also | [ADR 0003](0003-edsdcfnet-as-domain-model.md), [ADR 0023](0023-comparison-by-meaning.md) |

## Context

The PDO view shows which bits an object takes, but not what a frame says. Someone with a trace has to
work the values out by hand. And a new version of a file can read the same bytes differently although
CAN-ID, length and places are the same, for instance when INTEGER16 becomes UNSIGNED16. A comparison of
the files shows the changed data type, not what it does to a frame.

## Decision

1. **Offline.** A frame is typed or pasted. The application still talks to no CAN adapter.
2. **Read as CiA 301 packs it:** the first object starts at the lowest bit of byte 0, the lowest byte
   goes first. The data type says how the bits are read, the mapping how many there are. Without a
   known data type the bits are shown in hexadecimal.
3. **Values are raw.** No scaling and no unit is applied. (Those that a file states are applied since
   [ADR 0044](0044-scaling-and-units-in-the-simulator.md).)
4. **Two versions are compared by object**, not by place, in the PDO of the same number.
5. **A counterexample is searched for, not guessed.** Every frame with a single bit set is tried. An
   integer is a sum of its bits, each with its own weight, so two ways to read one that differ at all
   differ for such a frame. If none is found there is none, and the application may say so. A few
   fuller frames are tried as well, and the one that shows the most differences is taken.
6. **Test cases are a JSON file**, `<device>.pdotests.json`, meant for the repository of the device
   description. Each has a name, a PDO, a frame and the expected values. The file beside the opened
   description is read by itself; any other can be opened, such as that of the previous version.
   After saving under another name it is the file beside the new one; a file that was chosen stays.
7. **A test case is written at once** and the file is read again right before, so there is nothing
   unsaved to lose and what others added stays. A file with anything the application does not know is
   refused, because writing it again would lose that.
8. **A test case fails** when an expected object has another value, is not in the PDO any more, or the
   PDO is gone. An object that was added does not fail it.

## The file

```json
{
  "pdoTests": 1,
  "tests": [
    {
      "name": "Enabled",
      "pdo": "RPDO1",
      "frame": "0F 00 E8 03 00 00",
      "expected": [
        { "object": "0x6040:00", "value": "15" },
        { "object": "0x607A:00", "value": "1000" }
      ]
    }
  ]
}
```

Bytes and object addresses are hexadecimal. A value is decimal, also with a
leading zero, or `0x…` for the pattern of the bits. A test case expects at least one value.
An object that is mapped twice is listed twice, in the order of the mapping.

## Consequences

- EdsDcfNet reads the file and runs the test cases since 1.23 (`CanOpenPdoTests`), for the application
  as well as for a pipeline (`edsdcf-check pdo-test`), so both give the same result. The application
  records and writes them.
- A multiplexed PDO, a mapping that is off, and one that is longer than a frame have no simulator.
  Their card keeps the button, disabled, and says why; a button that is not there reads as a feature
  that is not there.
- CAN FD frames are refused, as the PDO view knows classic frames only.
- A change of meaning that the file does not state, such as another unit, cannot be found.
- A trace of Vector tools with decimal numbers is read as hexadecimal.

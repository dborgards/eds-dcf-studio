# ADR 0044 — The PDO simulator applies the scaling and units a file states

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-25 |
| Quality goals | Q2 Correctness, Q1 Usability |
| See also | [ADR 0037](0037-pdo-simulator.md), decision 3 of which this replaces; [ADR 0003](0003-edsdcfnet-as-domain-model.md) |

## Context

The simulator shows raw numbers. An XDD or XDC can say what they mean: an object refers with
`uniqueIDRef` to a parameter, and that has an offset, a multiplier and a unit. A pressure of 250 is
25 bar then. And a new version can change the multiplier or the unit while every bit stays as it was.

An EDS or DCF has no field for that. But device profiles keep the SI unit and the prefix of a value in
objects of their own, coded as in CiA 890 (before: CiA 303-2), and the file has the values of these objects.

## Decision

1. **The formula is the one of CiA 311:** `(value + offset) * multiplier`, offset 0 and multiplier 1
   when they are missing. What a parameter leaves open comes from its template.
2. **The raw value stays, the engineering value stands beside it.** Both can be typed. A typed
   engineering value becomes the nearest raw one; when that is another number, the row says which.
   Without a scaling only the unit is shown.
3. **The multiplier of the `unit` element is shown and not calculated with.** The standard calls it the
   "multiplier for engineering units" and leaves open what it is applied to. For a unit "ms" with the
   multiplier 0.001 it describes the unit; multiplying the value with it would be wrong.
4. **It is calculated in decimal**, with 28 digits, so that 3 times 0.1 is 0.3. A REAL that is too large
   or too small for that shows its raw value only.
5. **Two versions differ when the engineering values differ**, or the units, if both files state them.
   When only one does, the raw values are compared: what a file does not say is no difference. A parameter that states nothing is such a silence beside the
   objects of a device profile; beside another parameter its multiplier is 1, as in CiA 311. Units are
   compared by their label in a language both have, so "bar" and "mbar" always count as different, also
   when the multiplier makes up for it. The values with their units stand side by side for that.
6. **Test cases stay raw.** Their file is shared with `edsdcf-check pdo-test` of EdsDcfNet, and an EDS
   could not run a scaled one.
7. **A scaling that cannot be read is said so**, and only the raw value is shown.
8. **Without a parameter that states something, the objects of the device profile count**, in all four
   formats. The value is multiplied with the power of ten and has the unit without its prefix, so 250
   with "bar" and "milli" is 0.25 bar, and versions with different prefixes can be compared. The tooltip
   names the objects.

   | Profile | Values | Unit and power of ten |
   | --- | --- | --- |
   | CiA 408 | Sub-index 1 of a record | Sub-indexes 2 (unit) and 3 (prefix) of the same object |
   | CiA 404 | Field and process values, controller, for every channel | Unit objects `6101h`, `6131h`, `6301h`, `6331h`, `6406h`; an integer also has the decimal digits of the object behind |
   | CiA 402 | Position, velocity, acceleration, jerk, for every axis | `60A8h` to `60ABh`; without `60A9h` a velocity is in position units per second, and an acceleration follows in the same way |
   | CiA 401 | Analogue values as REAL32 | `6430h` and `6450h` |

   A record in the manufacturer's area counts like one of CiA 408 when its names say "unit" and "prefix".
9. **Nothing is guessed.** An integer of CiA 404 without decimal digits stays raw, as do the integers of
   CiA 401 and the velocity mode of CiA 402 (`vl`), whose scaling is in other objects. A unit code
   that neither CiA 890 nor the profile defines shows as its number, for example `0xC1`. Beside a base
   unit a denominator of 1 means "none", as CiA 890 has it: `00010100h` is m and not m/m.

## Consequences

- An EDS shows the default unit and prefix, a DCF the configured ones. Where a device lets them be
  written, it can have others at run time; the simulator only knows the file.
- An EDS or DCF without such objects shows raw values. Taking the scaling from an XDD of the same device
  is not built.
- A changed multiplier or unit is found by the comparison and its counterexample, but fails no test case.
- A parameter that names its variable with `variableRef`, and not its own scaling or unit, shows none.

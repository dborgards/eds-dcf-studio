# ADR 0044 — The PDO simulator applies the scaling and units of an XDD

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
   When only one does, the raw values are compared: what a file does not say is no difference. Units are
   compared by their label in a language both have, so "bar" and "mbar" always count as different, also
   when the multiplier makes up for it. The values with their units stand side by side for that.
6. **Test cases stay raw.** Their file is shared with `edsdcf-check pdo-test` of EdsDcfNet, and an EDS
   could not run a scaled one.
7. **A scaling that cannot be read is said so**, and only the raw value is shown.

## Consequences

- An EDS or DCF has neither scaling nor unit, so nothing changes there. They could be taken from an XDD
  of the same device; that is not built.
- A changed multiplier or unit is found by the comparison and its counterexample, but fails no test case.
- A parameter that names its variable with `variableRef`, and not its own scaling or unit, shows none.

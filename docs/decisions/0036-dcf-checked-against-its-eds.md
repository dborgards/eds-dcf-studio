# ADR 0036 — A DCF is checked against the EDS it is based on

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-24 |
| Quality goals | Q2 Correctness, Q1 Usability |
| See also | [ADR 0010](0010-shared-validation-path-and-folder-summary.md), [ADR 0014](0014-plain-language-rule-texts.md), [ADR 0023](0023-comparison-by-meaning.md) |

## Context

A DCF carries a copy of what its EDS says about the objects. The validation judged a configured value
by the limits in that copy. When the EDS has moved on, or a tool dropped the limits, the DCF is valid
by itself and still wrong for the device. The comparison view shows the differences, but only to
somebody who suspects them, and it does not say which of them matter.

## Decision

1. **The check is part of the validation.** `DocumentChecker` runs it, so the tab, the folder run and
   the reports say the same. Its findings are ordinary findings with an origin of their own,
   `DataSheet`.
2. **The EDS is the file `LastEDS` names, in the folder of the DCF.** Only the file name counts, in any
   case; a path in `LastEDS` is not followed, because opening a file from somewhere else must not make
   the application reach for a place its author chose (a network share, for instance). An EDS that lies elsewhere is
   chosen by the user. The choice belongs to the tab and is not written into the DCF.
   **An XDC is checked against an XDD in the same way.** It has no entry like `LastEDS`, so the XDD is the
   file with the name of the XDC and the extension `.xdd` in its folder, or one the user chooses.
   A folder run checks project exclusions before loading either kind of data sheet, even from its
   cache. A tab can still use an excluded file.
3. **What was not checked is said.** A chip in the problems panel names the EDS, or is muted and gives
   the reason: not named, not found, switched off. A missing EDS is no finding: it is no fault of the DCF.
4. **Only contradictions are findings.** An object that is on one side only, another type, access,
   PDO mapping, default value or limit, a configured value outside the limits of the EDS, another identity,
   a bit rate the EDS does not list. What the DCF leaves out of an object is none; names and
   descriptions are for the comparison view. Objects are compared by `ObjectComparison`, so spelling
   does not count, and neither does a default evaluated for the node. A value outside the limits of the DCF
   itself is not reported twice when `VAL004` names it. It is `REF006` when `VAL004` does not: in an XDC,
   whose values no other rule looks at, and where the project configuration switches `VAL004` off.
5. **Another device ends the check.** When vendor or product number differ, that is the only finding.
6. **The rules are the studio's own, `REF001` to `REF009`.** *Replaced by the addendum: they are those
   of EdsDcfNet.*

| Code | Finding | Severity |
| --- | --- | --- |
| `REF001` | object or sub-object is not in the EDS | error |
| `REF002` | objects or sub-objects of the EDS are missing | warning |
| `REF003` | `ObjectType` or `DataType` differs | error |
| `REF004` | `AccessType` or `PDOMapping` differs | warning |
| `REF005` | `DefaultValue`, `LowLimit` or `HighLimit` differs | warning |
| `REF006` | `ParameterValue` is outside the limits of the EDS | error |
| `REF007` | vendor or product number differs | error |
| `REF008` | revision number differs | warning |
| `REF009` | `Baudrate` is not among the rates of the EDS | error |

## Alternatives considered

| Option | Why not |
| --- | --- |
| Take any XDD of the same vendor and product in the folder for an XDC | Two revisions of one device often lie side by side, and every XDD would have to be read. |
| Search parent folders, or all open documents, for the EDS | Two files of the same name are likely there; checking against the wrong one is worse than saying that none was found. |
| Report every difference of the comparison | A renamed parameter would stand beside a wrong data type. |
| Put the rules into EdsDcfNet | Its validators took one file then. *Done since, see the addendum.* |

## Consequences

- `edsdcf-check.json` sets the severity of these rules like that of any other. The check can be
  switched off as a whole, in the validation options.
- `edsdcf-check --eds` or `--last-eds` reports the same findings for a DCF. It does not check an XDC.
- The EDS is read again when its content changed, at the next validation. The time and length of the file do
  not tell: a copy can keep both. Unsaved changes of an EDS that is
  open in another tab do not count.
- With an EDS that describes modules (`[SupportedModules]`), objects it lacks are not reported, since a
  module may bring them; the same goes for A000h to AFFFh with dynamic channels.
- The findings and texts name the formats at hand: DCF and EDS, or XDC and XDD.

## Addendum, 2026-12-26: the rules come from EdsDcfNet

EdsDcfNet has the same rules since 1.22 (dborgards/eds-dcf-net#810), with the same codes and
severities, so the studio's copy is gone. This replaces point 6.

- The raw-text validation gets the EDS as `CanOpenIniValidationOptions.DataSheet`. Finding the file
  stays with `DataSheetResolver`.
- **An XDC** is written as a DCF in memory for these rules, as for the profile rules (`ProfileCheck`,
  [ADR 0028](0028-profile-objects-from-the-validation-rules.md)). Its findings get the path in the model
  and the line in the XDC. `VAL004` is off for that run, because nobody would see it. An XDC with
  something no DCF can hold, such as a name with a line break, is not checked, and the chip says so.
- Each attribute that differs is a finding of its own, at its line; before, those of one rule at one
  object were one finding.
- The rules follow the text a save would write. While that text cannot be made, they judge the last
  one that could, like all rules of the raw text.

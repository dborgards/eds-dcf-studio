# ADR 0038 — The compatibility check rates the comparison

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-24 |
| Quality goals | Q1 Usability; one answer in the studio and in a build |
| See also | [ADR 0003](0003-edsdcfnet-as-domain-model.md), [ADR 0023](0023-comparison-by-meaning.md), [Reports](../reports.md#comparison-reports) |

## Context

The comparison says what differs between two revisions of a device description. Whoever releases a
new firmware asks something else: does it still work with the machines that exist? A wider data type
stops a control program, another name does not, and the list shows both alike.

A build should be able to ask the same question, and it must get the same answer.

## Decision

1. **The rating is a switch of the comparison**, not a view of its own: *Compatibility*, off at
   first. The rows stay the same, the most severe come first, and each says what it means and who is
   affected. A line above gives the verdict and the sums.
2. **The right file replaces the left one.** A comparison has no direction, a rating needs one; the
   view says which it is, and the swap button turns it around.
3. **Four ratings:** *breaking* (something that worked no longer works), *to review* (it depends on
   the use), *extension* and *editorial*. Each rule has one fixed rating.
4. **The verdict counts every difference**, whatever the filter hides. A filter must not make a
   device compatible.
5. **What no rule covers is to be reviewed**, not left out: entries EdsDcfNet does not interpret and
   modules, for example (`CMP000`, a code of the studio only).
6. **The rules belong to EdsDcfNet** (`CMP001` to `CMP029`, dborgards/eds-dcf-net#811), where
   `edsdcf-check compatibility` uses them. Until a release of the library has them,
   `Core/Compatibility` holds a copy with the same codes. The upgrade removes `CompatibilityFinding`,
   `CompatibilityRules`, `DeviceInfoCompatibility`, `ObjectCompatibility`, `ComparedNumber` and
   their tests; `CompatibilityAssessment`, which brings findings and rows together, stays.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **Findings of the validation** | A finding is about one file; this is about the step from one to another. |
| **A fourth view of the rail** | The same two sides, the same rows and the same jump to the object a second time. |
| **Wait for the library's release** | The studio would get the rating one release later for a copy that is easy to remove. |
| **Rules in the studio only** | A build could not use them, or would answer differently. |

## Consequences

- Until the library is upgraded, a change of a rule has to be made in both repositories.
- The texts of the rules exist in eight languages in the studio; the report and the command line are English.
- The rating knows only the files. A firmware can change its behaviour and leave its description as it is.

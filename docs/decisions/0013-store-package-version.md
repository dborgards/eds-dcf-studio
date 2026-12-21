# ADR 0013 — The Store package's version is the application's major plus one

| | |
| --- | --- |
| Status | Accepted — the maintainer may still choose differently |
| Date | 2026-12-21 |
| Quality goals | Q5 Maintainability |
| See also | [Release process](../release-process.md#microsoft-store), [ADR 0002](0002-versioning-and-releases.md) |

## Context

The Microsoft Store takes a package version of four numbers; the first must not be 0 and the
fourth must be 0 (the Store keeps it for itself). EdsDcf Studio is in the 0.x range
([ADR 0002](0002-versioning-and-releases.md)), so its own version, `0.3.0`, is not a valid
package version. The package version must also grow with every submission.

## Decision

**Package major = application major + 1**; minor and patch are copied; the fourth part is 0; a
pre-release label is dropped. `0.3.0` → `1.3.0.0`, `0.3.1-beta.2` → `1.3.1.0`, `1.0.0` →
`2.0.0.0`.

The rule is one function, `storePackageVersion` in `eng/msix/msix.mjs`. The packaging scripts
(`eng/package-msix.ps1`, `eng/bundle-msix.ps1`) call it through the command line; the tests in
`eng/verify-msix.mjs` import it. Nothing else computes a version.

## Consequences

- The Store sees a monotonic version without the application leaving 0.x or the version in the
  manifest being invented by hand. A user can map a Store version back by subtracting one from the
  first number.
- The first number of the Store version is ahead of the application's by one for as long as
  the rule stands, which can confuse. The About panel shows the application's own version.
- Pre-releases and the final release of the same `X.Y.Z` get the same package version. Only
  releases are submitted, so this does not collide; CI's dry-run packages are never uploaded.
- **To choose a different rule** (for example `1.0.0` for the first Store submission and counting
  from there): change `storePackageVersion` and its examples in `eng/verify-msix.mjs`, the table
  in the release process and this page. Keep the rule monotonic; a Store version cannot go down.

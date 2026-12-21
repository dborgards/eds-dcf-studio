# ADR 0013 — The first release is 1.0.0, and the Store package carries the application's version

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-21 |
| Quality goals | Q5 Maintainability |
| See also | [Release process](../release-process.md#microsoft-store), [ADR 0002](0002-versioning-and-releases.md) |

## Context

The Microsoft Store takes a package version of four numbers; the first must not be 0 and the
fourth must be 0 (the Store keeps it for itself). The package version must also grow with every
submission. EdsDcf Studio was planned to start in the 0.x range
([ADR 0002](0002-versioning-and-releases.md)), and `0.3.0` is not a valid package version. No
release had been published when this came up.

## Decision

**The application leaves the 0.x range before its first release.** The first release is 1.0.0,
and from there a breaking change raises the major version, as SemVer has it.

**The package version is the application's version with a fourth part of 0**; a pre-release
label is dropped. `1.0.0` → `1.0.0.0`, `1.3.1-beta.2` → `1.3.1.0`. A version below 1.0.0 has no
package version and is rejected.

The rule is one function, `storePackageVersion` in `eng/msix/msix.mjs`. The packaging scripts
(`eng/package-msix.ps1`, `eng/bundle-msix.ps1`) call it through the command line; the tests in
`eng/verify-msix.mjs` import it. Nothing else computes a package version.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **Package major = application major + 1** (`0.3.0` → `1.3.0.0`) | Keeps 0.x, but the Store and the About panel would show different numbers for the same build, for good. |
| **Submit to the Store only from 1.0** | The name reservation lapses after about three months without a submission, and the Store is the only signed Windows distribution the project has for now. |

## Consequences

- One number everywhere: the Store, the About panel, the GitHub Release and the changelog agree.
- 1.0.0 means "first release", not "feature-complete". The first releases are a viewer and a
  validator; the roadmap says what each version can do.
- A breaking change costs a major version from the first release on, so the compatibility of
  settings files starts to matter now rather than later.
- Pre-releases and the final release of the same `X.Y.Z` get the same package version. Only
  releases are submitted, so this does not collide; CI's dry-run packages are never uploaded.
- The seed tag `v0.0.0` stays. The step from it to 1.0.0 comes from the commit that made this
  change, which carries a `BREAKING CHANGE:` footer; no tag is created or moved by hand.

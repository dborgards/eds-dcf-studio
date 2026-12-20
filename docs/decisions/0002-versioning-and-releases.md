# ADR 0002 — Versions from Conventional Commits; GitVersion names CI builds

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-20 |
| Quality goals | Q5 Maintainability; low running cost |
| See also | [Release process](../release-process.md) |

## Context

The project needs version numbers that mean something (SemVer), a changelog, and releases that
cost the maintainer minutes, not an evening. Commits already follow Conventional Commits. The
maintainer's other project, CanKit.Pro, has a release setup that has been in use and refined over
several releases; GitVersion has been the maintainer's habit before that.

Two tools can turn a git history into a version, and they answer different questions:

- **GitVersion** computes a version for *any* commit from tags and branch topology. It knows
  nothing about what the commits contain unless told through `+semver:` messages or branch names.
- **semantic-release** computes the *next release* from the Conventional Commits since the last
  tag, and also performs the release: changelog, tag, GitHub Release.

## Decision

1. **semantic-release decides every release version** from the Conventional Commits on `main` and
   publishes the release. No version number is stored in the repository.
2. **GitVersion only names builds that are not releases** — CI and pull-request builds — so that
   they carry an ordered SemVer instead of `0.0.0`. It runs once per pipeline as a dotnet tool,
   not as an MSBuild task, and the pipeline tolerates its failure.
3. **The build never computes a version; it receives one** (`-p:Version=…`). A plain local build
   is `0.0.0`.
4. **Releases are started by hand** (`workflow_dispatch`, dry run by default), not on every merge.
5. **The project starts in the 0.x range.** A seed tag `v0.0.0` on the first commit anchors it,
   and while the version is below 1.0.0 a breaking change raises the minor version. Going to
   1.0.0 is an explicit change of that rule.
6. **The application is distributed as GitHub Release assets**: six self-contained single-file
   archives, SHA-256 checksums, a CycloneDX SBOM, and SLSA build provenance.

This is the CanKit.Pro setup with the NuGet-specific parts (pack, package validation, trusted
publishing) replaced by application packaging.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **GitVersion alone** | It would produce versions but not releases: changelog, tag and GitHub Release would remain manual or need separate tooling. Deriving "feat → minor" from commit messages is possible but is not what it is built around. |
| **semantic-release alone** | Works, but CI artifacts and pull-request builds would all be `0.0.0`, which makes two artifacts indistinguishable. |
| **GitVersion as an MSBuild task** | Runs once per project, needs git history inside the build, and turns "cannot determine a version" into a build failure — on shallow clones, in source archives, in an IDE. |
| **Release on every merge to `main`** | One release per pull request: noisy for users who install by hand, and the version is only known after the fact. Batching is the natural rhythm for a desktop application. |
| **release-please** | Comparable result through a release pull request. No advantage that outweighs keeping one setup across the maintainer's projects. |
| **Manual versions and changelog** | The cost this decision exists to avoid. |
| **Start at 1.0.0** (semantic-release's default) | The first releases will be a viewer without editing. 1.0 should mean the product described in the roadmap. |

## Consequences

**Good**

- A release is two clicks and is reproducible: the dry run shows the version and notes first.
- The changelog writes itself and matches what was merged.
- Commit discipline has a visible pay-off, which keeps it alive.
- Jobs that execute project code hold no secrets; the job with the release token executes none.

**To live with**

- **Commit messages are an interface.** A mislabelled commit produces a wrong version or a missing
  changelog entry; the fix is a follow-up commit, not a rewrite of `main`.
- Node.js tooling (`package.json`, `package-lock.json`) in a .NET repository, for release only.
- A personal access token (`RELEASE_TOKEN`) has to be created and renewed.
- The 0.x rule is a deliberate deviation from the default configuration and must be removed when
  1.0 is declared — documented in the release process; `eng/verify-release-config.mjs` pins the
  current behaviour so the change is a deliberate one.
- Two tools produce version numbers. They cannot contradict each other on a release, because
  GitVersion reads the tags semantic-release writes, but contributors have to know which one to
  ask: "what will the next release be?" → semantic-release; "what is this build called?" →
  GitVersion.
- Executables are unsigned until 1.0.

# Release process

How a version of EdsDcf Studio comes to exist, and how to check that a download is the real
thing. The reasoning behind the setup is in
[ADR 0002](decisions/0002-versioning-and-releases.md).

## In one paragraph

Commits on `main` follow [Conventional Commits](https://www.conventionalcommits.org/). A release
is cut **by hand** with the *Release* workflow. [semantic-release](https://semantic-release.gitbook.io/)
reads every commit since the last `vX.Y.Z` tag, derives the next [SemVer](https://semver.org/)
version, and — if anything releasable happened — writes `CHANGELOG.md`, creates the tag and
publishes a GitHub Release with six platform archives, their checksums and an SBOM. Nobody types a
version number, and no version number is stored in the repository.

## Which commit produces which version

| Commit | Example | Effect |
| --- | --- | --- |
| `feat` | `feat(editor): undo and redo` | minor: 0.3.1 → 0.4.0 |
| `fix`, `perf`, `revert` | `fix(app): keep the selection` | patch: 0.3.1 → 0.3.2 |
| `build(deps)` for a shipped dependency | `build(deps): Bump Avalonia from 12.2.2 to 12.2.3` | patch |
| `build(deps)` of the `test-tooling` / `repo-tooling` groups | `build(deps): Bump the test-tooling group…` | none |
| `docs`, `test`, `refactor`, `chore`, `ci`, `style` | `docs: describe the release process` | none |
| any type with `!` and a `BREAKING CHANGE:` footer | `feat(core)!: store settings per workspace` | **below 1.0.0: minor**; from 1.0.0: major |

The highest effect among the commits since the last tag wins. Commits that release nothing are
still listed in the changelog where the configuration says so (`docs`, `refactor`).

The table is executable: `eng/verify-release-config.mjs` runs the repository's rules over sample
commits of each kind, in CI and before every release.

The "breaking → minor" rule is the first entry of `releaseRules` in `.releaserc.json`. It exists
because SemVer treats 0.x as unstable and semantic-release has no built-in notion of that. **When
1.0.0 is due, that entry is changed to `"release": "major"`** in the pull request that declares
1.0 — see [Going to 1.0](#going-to-10).

## Builds that are not releases

A release version comes from semantic-release. Everything else needs a name too:

| Build | Version | From |
| --- | --- | --- |
| Release | `0.4.0` | semantic-release, passed as `-p:Version` |
| CI build of `main` | `0.4.1-ci.7` | GitVersion (`version` job in `ci.yml`) |
| Branch or pull-request build | e.g. `0.4.1-feat-undo.1+3` | GitVersion |
| Local build, IDE | `0.0.0` | `VersionPrefix` in `Directory.Build.props` |

GitVersion only *names* builds; it never decides a release. It runs once per pipeline as a dotnet
tool, not as an MSBuild task, and the pipeline tolerates its failure. Locally:

```bash
dotnet tool restore
dotnet gitversion
```

## One-time setup

Needed once, after the repository's first commit is on GitHub.

1. **Seed tag.** Without any release tag semantic-release starts at 1.0.0. To start in the 0.x
   range, tag the first commit:

   ```bash
   git tag v0.0.0 "$(git rev-list --max-parents=0 HEAD)"
   git push origin v0.0.0
   ```

   The first `feat` after that becomes 0.1.0. The *Release* workflow refuses to run while no `v*`
   tag exists, so this cannot be forgotten silently.

2. **`RELEASE_TOKEN` secret.** A fine-grained personal access token for this repository with
   *Contents: Read and write*, stored as the repository secret `RELEASE_TOKEN`. semantic-release
   uses it to push the changelog commit and the tag and to create the GitHub Release. The default
   `GITHUB_TOKEN` is deliberately not used for this: it cannot bypass branch protection on
   `main`, and a release created with it does not trigger other workflows.

3. **Branch protection for `main`** (recommended): require the CI checks, and allow the account
   that owns `RELEASE_TOKEN` to bypass the pull-request requirement, so the changelog commit can
   land.

4. **Labels** (optional): the issue templates apply `type: bug` and `type: feature`; create them
   once, or GitHub drops the label silently.

## Cutting a release

1. **Dry run.** *Actions → Release → Run workflow*, leave *dry_run* ticked. The run builds, tests,
   and prints the version and release notes that would be published. Nothing is tagged or
   uploaded. The next version is shown in the run summary.
2. **Read the notes.** If a commit is missing or mislabelled, fix it with a new commit — history
   on `main` is not rewritten.
3. **Release.** Run the workflow again with *dry_run* unticked.

What the workflow does:

```mermaid
flowchart LR
    V["verify<br/>next version · build · test · SBOM"] --> P["package ×6<br/>publish · archive"]
    P --> R["release<br/>checksums · semantic-release"]
    R --> A["attest<br/>build provenance"]
```

| Job | Runs | Holds |
| --- | --- | --- |
| `verify` | resolves the next version, builds, runs all tests, writes the SBOM | no secret |
| `package` | one self-contained single-file publish per platform, archived | no secret |
| `release` | collects the files, writes `SHA256SUMS.txt`, runs semantic-release | `RELEASE_TOKEN` |
| `attest` | signs SLSA build provenance for every archive | OIDC identity, no secret |

The split is deliberate: every step that compiles or executes project code runs in a job without
credentials, and the one job with the release token runs none.

If nothing releasable was merged since the last tag, `package` is skipped and semantic-release
reports that there is nothing to publish.

### What a release contains

| File | Content |
| --- | --- |
| `EdsDcfStudio-<version>-win-x64.zip`, `…-win-arm64.zip` | Windows 10/11 |
| `EdsDcfStudio-<version>-linux-x64.tar.gz`, `…-linux-arm64.tar.gz` | Linux (glibc) |
| `EdsDcfStudio-<version>-osx-arm64.tar.gz`, `…-osx-x64.tar.gz` | macOS, Apple silicon and Intel |
| `SHA256SUMS.txt` | SHA-256 of every file above and of the SBOM |
| `EdsDcfStudio-<version>.cdx.json` | CycloneDX 1.6 SBOM of the application |

Each archive holds one executable — the application with the .NET runtime inside — plus `LICENSE`
and `THIRD-PARTY-NOTICES.md`. Nothing is installed; unpack and run. On macOS the executable is
wrapped in an application bundle, `EdsDcf Studio.app` (identifier `net.eds-dcf.studio`), which
carries the icon; `eng/package-release.sh` assembles it on the Linux build agent.

### File associations

- **macOS**: the bundle declares the four file types (`.eds`, `.dcf`, `.xdd`, `.xdc`) as an
  alternate viewer, so Finder offers EdsDcf Studio under "Open With" and for "Change All…".
- **Linux**: the archive holds `eds-dcf-studio.desktop` and `eds-dcf-studio-mime.xml`. Put the
  executable on your `PATH` (or edit `Exec=` in the desktop file to its full path), then register
  both for your user:

  ```bash
  xdg-mime install --mode user eds-dcf-studio-mime.xml
  desktop-file-install --dir ~/.local/share/applications eds-dcf-studio.desktop   # or copy it there
  update-desktop-database ~/.local/share/applications
  ```
- **Windows**: there is no installer yet, so nothing is registered. "Open with" on a file already
  works. The association comes with the installer planned for [1.0](ROADMAP.md#10).

**Not there yet** (planned for [1.0](ROADMAP.md#10)): the executables are **not code-signed**.
Windows SmartScreen and macOS Gatekeeper will warn on first start, and on macOS the quarantine
attribute has to be removed by hand (`xattr -dr com.apple.quarantine "EdsDcf Studio.app"`). The
macOS executable has only the ad-hoc signature the .NET SDK adds, which Apple silicon needs to
run it at all; the bundle around it is not signed or notarized. There is no installer and no
auto-update.

## Verifying a download

```bash
# 1. Integrity: the archive is the one the release lists.
sha256sum --check --ignore-missing SHA256SUMS.txt

# 2. Provenance: the archive was built by this repository's release workflow.
gh attestation verify EdsDcfStudio-0.4.0-linux-x64.tar.gz --repo dborgards/eds-dcf-studio
```

The SBOM lists every NuGet package inside the executable with version, licence and hash, for
vulnerability scanners and for the documentation duties of the EU Cyber Resilience Act.

## When something goes wrong

| Symptom | Cause | Remedy |
| --- | --- | --- |
| *No v\* tag is reachable from main* | Seed tag missing | [One-time setup](#one-time-setup), step 1 |
| `verify` says *No release pending* but changes were merged | Only non-releasing commit types since the last tag | Intended. If a change was mislabelled, add a correctly typed commit |
| `release` fails with `EGITNOPERMISSION` or `EINVALIDGHTOKEN` | `RELEASE_TOKEN` missing, expired or without *Contents: write* | Renew the token; re-run the failed job |
| `release` fails after the tag was pushed | GitHub Release creation failed | Re-run the failed job; semantic-release picks up from the existing tag |
| `attest` fails | Attestation service hiccup | *Re-run failed jobs* repeats `attest` alone against the retained files |
| The version is 1.0.0 too early | A `v*` tag was deleted, or the 0.x rule was removed | Never delete release tags; restore the tag |

A published release is not deleted or replaced. If a release is bad, the fix is the next patch
release.

## Going to 1.0

1.0.0 is a decision, not a consequence of a commit. In one pull request:

1. In `.releaserc.json`, change `{ "breaking": true, "release": "minor" }` to
   `{ "breaking": true, "release": "major" }`, and the matching expectation in
   `eng/verify-release-config.mjs` — CI fails until both agree.
2. Update this page, `CONTRIBUTING.md` and ADR 0002.
3. Merge with a commit that declares it:

   ```
   feat!: EdsDcf Studio 1.0

   BREAKING CHANGE: first stable release. From here on, settings and project files keep working
   across all 1.x versions.
   ```

The next release run then publishes 1.0.0.

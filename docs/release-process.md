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
    V --> M["package msix<br/>Windows · Store bundle"]
    P --> R["release<br/>checksums · semantic-release"]
    M --> R
    R --> A["attest<br/>build provenance"]
```

| Job | Runs | Holds |
| --- | --- | --- |
| `verify` | resolves the next version, builds, runs all tests, writes the SBOM | no secret |
| `package` | one self-contained single-file publish per platform, archived | no secret |
| `package msix` | the Microsoft Store package, both Windows architectures, bundled — see [Microsoft Store](#microsoft-store) | no secret |
| `release` | collects the files, writes `SHA256SUMS.txt`, runs semantic-release | `RELEASE_TOKEN` |
| `attest` | signs SLSA build provenance for every archive | OIDC identity, no secret |

The split is deliberate: every step that compiles or executes project code runs in a job without
credentials, and the one job with the release token runs none.

If nothing releasable was merged since the last tag, `package` and `package msix` are skipped and semantic-release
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
- **Windows**: the archive registers nothing; "Open with" on a file works. The Store package
  ([below](#microsoft-store)) registers the four file types and the `edsdcf-studio` command; the
  installer planned for [1.0](ROADMAP.md#10) will do the same for the direct download.

**Not there yet** (planned for [1.0](ROADMAP.md#10)): the executables are **not code-signed**.
Windows SmartScreen and macOS Gatekeeper will warn on first start, and on macOS the quarantine
attribute has to be removed by hand (`xattr -dr com.apple.quarantine "EdsDcf Studio.app"`). The
macOS executable has only the ad-hoc signature the .NET SDK adds, which Apple silicon needs to
run it at all; the bundle around it is not signed or notarized. There is no installer and no
auto-update.

## Microsoft Store

*The package is built by CI and by every release. The first submission to the Store has not been
made yet.*

### What the package is

An MSIX package for Windows 10 (2004, build 19041) and later, in two architectures (x64, arm64),
bundled into one `EdsDcfStudio-<version>.msixbundle`. It holds the same application as the zip
archive — self-contained, so no .NET runtime is needed — but as loose files: inside a package they
are installed once and need no extraction at start, which a single-file executable would.
`LICENSE` and `THIRD-PARTY-NOTICES.md` are in the package root.

- **Identity** (from Partner Center, public): name `borgards.biz.EdsDcfStudio`, publisher
  `CN=997C7644-0C9A-4EF7-8665-453A2908D707`, publisher display name `borgards.biz`.
- **Full trust** (`runFullTrust`): the application is an ordinary desktop program, not sandboxed in
  an AppContainer. It reads and writes the files the user picks, as it does outside the Store.
- **File associations** for `.eds`, `.dcf`, `.xdd` and `.xdc`, and the **execution alias**
  `edsdcf-studio` (`edsdcf-studio file.eds` in any terminal) come with the package; installing
  registers them and uninstalling removes them. Windows still lets the user choose the default
  application for a type.
- **Unsigned.** The Store signs the package when it is published. Nobody can install the file
  from the workflow run, which is why it is not attached to the GitHub Release.
- **Settings** are written to `%AppData%\EdsDcfStudio\settings.json` as for any other install; for a
  packaged application Windows redirects that folder into the package's private data, and removes
  it on uninstall. Nothing is written next to the executable, which in a package is read-only.

### Version of the package

The Store accepts a version of four numbers whose first is not 0 and whose fourth is 0, and the
application is in the 0.x range. The package version is therefore derived:

> **package major = application major + 1**; minor and patch are copied; fourth part 0; a
> pre-release label is dropped.

| Application | Package |
| --- | --- |
| `0.3.0` | `1.3.0.0` |
| `0.3.1-beta.2` | `1.3.1.0` |
| `1.0.0` | `2.0.0.0` |

The rule is `storePackageVersion` in `eng/msix/msix.mjs`, the only place; `eng/verify-msix.mjs`
tests it and CI runs that. The reasoning, and what to change if the rule is replaced, is in
[ADR 0013](decisions/0013-store-package-version.md). The file name carries the application
version (`EdsDcfStudio-0.3.0-win-x64.msix`), the manifest inside the package version.

### Where the bundle comes from

| Source | Artifact | Use |
| --- | --- | --- |
| *CI*, job `package msix (dry run)` | `msix-bundle`, kept 7 days | check that the package can be built |
| *Release* workflow, job `package msix` | `store-msixbundle` | **the file to submit** |

Download `store-msixbundle` from the run of the *Release* workflow that published the version.
It is not attached to the GitHub Release, and the `release-*` artifacts the release job collects
do not include it.

How it is built, in `eng/package-msix.ps1` (per architecture) and `eng/bundle-msix.ps1`:
`dotnet publish` (self-contained, not single-file, no debug symbols) → files and logos
(`eng/msix/Assets`, generated from the icon by `eng/generate-app-icon.py`) → manifest from
`eng/msix/AppxManifest.xml` → `makepri` builds `resources.pri`, which selects the logo for the
display scale and the taskbar size → `makeappx pack` → `makeappx bundle`. Both tools are found
under `Windows Kits\10\bin\<newest version>\x64`; they come with the Windows SDK on the
`windows-latest` image.

### Submitting to the Store

Done by hand in [Partner Center](https://partner.microsoft.com/dashboard/apps-and-games/overview).
*These steps are taken from Microsoft's documentation; this project has not been through them
yet. Correct this list after the first submission.*

1. **Reserve the name** "EdsDcf Studio" (done). A reservation lapses after **three months**
   without a submission; if it does, reserve it again.
2. In the app's overview, **start a submission**.
3. **Packages**: upload `EdsDcfStudio-<version>.msixbundle`. Partner Center checks identity and
   version against the reservation and the earlier submissions; a version has to be higher than
   the last published one, which the rule above guarantees.
4. **Store listing**, per language: description, screenshots, the application's icon and a short
   "what's new". The package declares the application's eight languages; a listing in each is
   optional.
5. **Properties** and **age rating**: category (developer tools), the questionnaire.
6. **Pricing and availability**: free, markets, visibility.
7. **Submit for certification.** Microsoft's review takes anything from hours to a few days; the
   package is signed after it passes.

A Store version is not a GitHub release: it is the same code, published separately and later.
Submit after the release workflow has succeeded, with the bundle of that run.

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
| `package msix` fails in `makeappx` or `makepri` | The manifest or the package layout, which only the Windows job can check | Read the tool's message in the log; `eng/verify-msix.mjs` and `StorePackageManifestTests` cover what can be checked elsewhere |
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

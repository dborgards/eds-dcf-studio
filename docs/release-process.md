# Release process

How a version of EdsDcf Studio comes to exist, and how to check that a download is the real
thing. The reasoning behind the setup is in
[ADR 0002](decisions/0002-versioning-and-releases.md).

## In one paragraph

Commits on `main` follow [Conventional Commits](https://www.conventionalcommits.org/). A release
is cut **by hand** with the *Release* workflow. [semantic-release](https://semantic-release.gitbook.io/)
reads every commit since the last `vX.Y.Z` tag, derives the next [SemVer](https://semver.org/)
version, and — if anything releasable happened — writes `CHANGELOG.md`, creates the tag and
publishes a GitHub Release with six platform archives, two AppImages, two macOS disk images, their checksums and an SBOM. Nobody types a
version number, and no version number is stored in the repository.

## Which commit produces which version

| Commit | Example | Effect |
| --- | --- | --- |
| `feat` | `feat(editor): undo and redo` | minor: 1.3.1 → 1.4.0 |
| `fix`, `perf`, `revert` | `fix(app): keep the selection` | patch: 1.3.1 → 1.3.2 |
| `build(deps)` for a shipped dependency | `build(deps): Bump Avalonia from 12.2.2 to 12.2.3` | patch |
| `build(deps)` of the `test-tooling` / `repo-tooling` groups | `build(deps): Bump the test-tooling group…` | none |
| `docs`, `test`, `refactor`, `chore`, `ci`, `style` | `docs: describe the release process` | none |
| any type with `!` and a `BREAKING CHANGE:` footer | `feat(core)!: store settings per workspace` | major: 1.3.1 → 2.0.0 |

The highest effect among the commits since the last tag wins. Commits that release nothing are
still listed in the changelog where the configuration says so (`docs`, `refactor`).

The table is executable: `eng/verify-release-config.mjs` runs the repository's rules over sample
commits of each kind, in CI and before every release.

The first release is 1.0.0 — see [The first release](#the-first-release).

## Builds that are not releases

A release version comes from semantic-release. Everything else needs a name too:

| Build | Version | From |
| --- | --- | --- |
| Release | `1.4.0` | semantic-release, passed as `-p:Version` |
| CI build of `main` | `1.4.1-ci.7` | GitVersion (`version` job in `ci.yml`) |
| Branch or pull-request build | e.g. `1.4.1-feat-undo.1+3` | GitVersion |
| Local build, IDE | `0.0.0` | `VersionPrefix` in `Directory.Build.props` |

GitVersion only *names* builds; it never decides a release. It runs once per pipeline as a dotnet
tool, not as an MSBuild task, and the pipeline tolerates its failure. Locally:

```bash
dotnet tool restore
dotnet gitversion
```

## One-time setup

Needed once, after the repository's first commit is on GitHub.

1. **Seed tag.** semantic-release and GitVersion count from a tag on the first commit:

   ```bash
   git tag v0.0.0 "$(git rev-list --max-parents=0 HEAD)"
   git push origin v0.0.0
   ```

   The *Release* workflow refuses to run while no `v*` tag exists, so this cannot be forgotten
   silently. It is the only tag anyone creates by hand.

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

0. **Vendor list, now and then.** The application ships a copy of CiA's list of CANopen
   vendor-IDs and never fetches one itself. To refresh it, run `node eng/update-vendor-list.mjs`
   (or pass a file downloaded by hand) and merge the result as a `chore:` pull request. The script
   keeps the old copy when the new one is not JSON or has shrunk by more than a tenth.
1. **Dry run.** *Actions → Release → Run workflow*, leave *dry_run* ticked. The run builds, tests,
   and prints the version and release notes that would be published. Nothing is tagged or
   uploaded. The next version is shown in the run summary.
2. **Read the notes.** If a commit is missing or mislabelled, fix it with a new commit — history
   on `main` is not rewritten.
3. **Check the manual.** Both PDFs in [`docs/manual`](manual/README.md) ship with the release, and no
   test notices when they are out of date. The notes of the dry run say what users will find new:
   - If a feature, a label or a page that the manual describes or shows has changed, update
     `content.py` in both languages, take the screenshots again and rebuild the PDFs with the version
     the dry run printed.
   - If only the minor or major version changed, rebuild them too: the cover, the footer and the
     screenshots name it. The build also renews the pictures of the documentation website in
     `docs/manual/pictures`; commit them too. A patch release that changes nothing in the manual keeps the PDFs.
   - Look at every page, merge the result as a `docs:` pull request and go on once CI is green.
4. **Release.** Run the workflow again with *dry_run* unticked.
5. **Name the new version.** Once it is published, change the status line of the README, and with it the
   website texts (`release` in `website/locales`), [COMPARISON](COMPARISON.md), the [roadmap](ROADMAP.md)
   and the introduction of [arc42](architecture/arc42.md). `eng/prepare-pages.py`, which CI runs, fails while
   one of them lacks the version of the README.
6. **Hand it to the package managers**: see [WinGet and Chocolatey](#winget-and-chocolatey).

What the workflow does:

```mermaid
flowchart LR
    V["verify<br/>next version · build · test"] --> P["package ×6<br/>publish · archive · AppImage"]
    P --> I["package installer<br/>Windows · Inno Setup"] --> K["check ×2<br/>Windows · install, start, update, remove"] --> R
    V --> M["package msix<br/>Windows · Store bundle"]
    P --> S["sign ×2<br/>macOS · notarize · disk image"] --> C["check ×2<br/>macOS · start"] --> R
    P --> L["check ×2<br/>Linux · start"] --> R
    P --> R["release<br/>checksums · semantic-release"]
    P --> B["sbom<br/>packages · .NET runtimes"] --> R
    M --> R
    R --> A["attest<br/>build provenance"]
```

| Job | Runs | Holds |
| --- | --- | --- |
| `verify` | resolves the next version, builds, runs all tests | no secret |
| `package` | one self-contained single-file publish per platform, archived; for Linux also as an [AppImage](#appimage) | no secret |
| `sbom` | writes the [SBOM](#the-sbom) from what the `package` jobs published | no secret |
| `check` (Linux) | starts the AppImage on a Linux agent of each architecture | no secret |
| `sign` | signs the two macOS bundles, makes a [disk image](#macos-disk-image) of each and has Apple notarize both — see [macOS signature](#macos-signature) | signing credentials, environment `macos-signing` |
| `check` (macOS) | checks the signatures and starts the application from the archive and from the disk image, on a Mac of each architecture | no secret |
| `package installer`, `check installer` | the [Windows installers](#windows-installer) from the archives of `package`; installed, started, updated and removed on x64 and arm64 | no secret |
| `package msix` | the Microsoft Store package, both Windows architectures, bundled — see [Microsoft Store](#microsoft-store) | no secret |
| `release` | collects the files, writes `SHA256SUMS.txt`, runs semantic-release | `RELEASE_TOKEN` |
| `attest` | signs SLSA build provenance for every archive, AppImage, disk image and the SBOM | OIDC identity, no secret |

The split is deliberate: every step that compiles or executes project code runs in a job without
credentials; the job with the release token and the job with the signing credentials run none.

If nothing releasable was merged since the last tag, the packaging and signing jobs are skipped and semantic-release
reports that there is nothing to publish.

### What a release contains

| File | Content |
| --- | --- |
| `EdsDcfStudio-<version>-win-x64.zip`, `…-win-arm64.zip` | Windows 10/11 |
| `EdsDcfStudio-<version>-win-x64-setup.exe`, `…-win-arm64-setup.exe` | Windows 10/11, the same application as an [installer](#windows-installer); not in 1.5.0 and earlier |
| `EdsDcfStudio-<version>-linux-x64.tar.gz`, `…-linux-arm64.tar.gz` | Linux (glibc) |
| `EdsDcfStudio-<version>-linux-x64.AppImage`, `…-linux-arm64.AppImage` | Linux (glibc), one file to start |
| `EdsDcfStudio-<version>-osx-arm64.dmg`, `…-osx-x64.dmg` | macOS, Apple silicon and Intel, as a [disk image](#macos-disk-image); not in 1.4.0 and earlier |
| `EdsDcfStudio-<version>-osx-arm64.tar.gz`, `…-osx-x64.tar.gz` | the same application as an archive |
| `EdsDcfStudio-<version>-Manual-en.pdf`, `…-Handbuch-de.pdf` | the [user manual](manual/README.md) |
| `SHA256SUMS.txt` | SHA-256 of every file above and of the SBOM |
| `EdsDcfStudio-<version>.cdx.json` | CycloneDX 1.6 [SBOM](#the-sbom) of the application |

Each archive holds one executable — the application with the .NET runtime inside; on macOS three native
libraries lie beside it, so that they can be signed — plus `LICENSE`,
`THIRD-PARTY-NOTICES.md`, the license texts of the packages inside it in `Licenses` and the user manual in
`Manual` (on macOS both inside the bundle). Nothing is installed; unpack and run. On macOS the executable is
wrapped in an application bundle, `EdsDcf Studio.app` (identifier `net.eds-dcf.studio`), which
carries the icon; `eng/package-release.sh` assembles it on the Linux build agent, and a macOS agent
signs it.

### AppImage

The AppImage holds the same executable as the Linux archive, with the manual, the icon, the desktop
entry and the file types ([ADR 0033](decisions/0033-linux-appimage.md)). A download is not executable
at first:

```bash
chmod +x EdsDcfStudio-<version>-linux-x64.AppImage
./EdsDcfStudio-<version>-linux-x64.AppImage device.eds
```

Mounting it needs FUSE (`fusermount3`, package `fuse3`), which desktop distributions usually have.
Without it, `--appimage-extract-and-run` as the first argument unpacks it for that start. It registers nothing by
itself; a tool such as Gear Lever or AppImageLauncher adds it to the application menu.

`eng/linux/package-appimage.sh` builds it after `eng/package-release.sh`, for both architectures on an
x64 agent. It downloads two tools, `appimagetool` and the AppImage runtime, pinned by version and
SHA-256 in the script. Dependabot does not see them; to update one, change its URL and hash there.
`eng/linux/check-appimage.sh` starts the result; CI does that on every pull request, on both architectures.

### macOS disk image

The `.dmg` holds the same signed application as the archive, beside a link to the *Applications*
folder: open it, drag the application onto the link, eject it
([ADR 0058](decisions/0058-macos-disk-image.md)). Releases up to 1.4.0 have the archive only.

`eng/macos/sign.sh` makes it, because the bundle inside has to be signed first. Where the two icons
stand is in `eng/macos/disk-image.DS_Store`, written by `eng/macos/generate-disk-image-layout.py`; a
new name of the application has to be entered there too.

### Windows installer

`eng/windows/package-installer.ps1` makes it from the archive with Inno Setup 6, which is on GitHub's Windows
image ([ADR 0066](decisions/0066-windows-installer.md)). It installs to `%LocalAppData%\Programs\EdsDcf Studio`
for the current user, or for all users when that is chosen in its first dialog. `eng/windows/check-installer.ps1`
installs, starts, updates and removes it, by itself and with WinGet; CI and the release workflow run it on x64
and arm64.

While the application runs, an update asks it to close and the uninstaller asks the user to. If it stays open,
a silent update or uninstallation ends with an error and leaves everything as it was. Keep
`CloseApplications=no` in `eng/windows/installer.iss`: the Restart Manager stopped whole machines (ADR 0066).

Never change the `AppId` in `eng/windows/installer.iss`: an update would no longer find the installed version.

Administrators install it without questions with `/VERYSILENT`, for all users with `/ALLUSERS` as well.

### File associations

- **macOS**: the bundle declares the four file types (`.eds`, `.dcf`, `.xdd`, `.xdc`) as an
  alternate viewer, so Finder offers EdsDcf Studio under "Open With" and for "Change All…".
- **Linux, AppImage**: integrated by the tool that adds it to the menu, see above.
- **Linux, archive**: it holds `eds-dcf-studio.desktop` and `eds-dcf-studio-mime.xml`. Put the
  executable on your `PATH` (or edit `Exec=` in the desktop file to its full path), then register
  both for your user:

  ```bash
  xdg-mime install --mode user eds-dcf-studio-mime.xml
  desktop-file-install --dir ~/.local/share/applications eds-dcf-studio.desktop   # or copy it there
  update-desktop-database ~/.local/share/applications
  ```
- **Windows**: the archive registers nothing; "Open with" on a file works. The Store package
  ([below](#microsoft-store)) registers the four file types and the `edsdcf-studio` command. The installer
  offers the four file types under "Open with"; `edsdcf-studio` works in the Run dialog and with `start`, not
  as a command of a terminal.

**Signatures**: from 1.2.0 on the macOS bundles are signed with a Developer ID and notarized by Apple
([macOS signature](#macos-signature)), so macOS starts them without a work-around. For 1.1.0 and
earlier the quarantine attribute has to be removed by hand
(`xattr -dr com.apple.quarantine "EdsDcf Studio.app"`).

**Not there yet** (planned with [M7](ROADMAP.md#m7--distribution)): the Windows and Linux archives are
**not code-signed**, so Windows SmartScreen warns on first start. The Windows
installer is not signed either. There is no auto-update.

## macOS signature

macOS blocks a downloaded application unless it is signed with a *Developer ID* certificate and
Apple has checked it (*notarization*, an automatic malware scan). The job `sign` of the *Release*
workflow does both with `eng/macos/sign.sh`: it signs the libraries and the bundle for the hardened
runtime, sends the bundle to Apple, waits for the answer and attaches Apple's ticket, so that the
first start needs no network. The disk image made from it is signed and notarized the same way. The reasoning is in [ADR 0032](decisions/0032-macos-signature.md).

- **Without credentials** the job passes the archives and disk images on unsigned and says so with a warning in the
  run summary. With only some of them it fails, and so does the release.
- **A dry run signs too**, so it shows whether the credentials work. It publishes nothing.
- **On pull requests** CI signs the bundle without a certificate, under the same hardened runtime, and
  starts it (job `macos bundle (dry run)`).

### Setting it up, once

*Done on 2026-12-23; needed again when the certificate expires or the API key is replaced.*

Needed: a paid membership in the [Apple Developer Program](https://developer.apple.com/programs/enroll/),
activated, and a Mac. The certificate shows the member's name; for an individual that is their legal
name.

1. **Certificate request.** On the Mac open *Keychain Access → Certificate Assistant → Request a
   Certificate From a Certificate Authority*. Enter the e-mail address of the Apple account, leave the
   CA address empty and choose *Saved to disk*. This also creates the private key, on this Mac only.
2. **Certificate.** Under [Certificates](https://developer.apple.com/account/resources/certificates/list)
   press **+**, choose **Developer ID Application** (not *Installer*), upload the request, download
   the certificate and open it with a double click. Only the Account Holder can do this.
   `security find-identity -v -p codesigning` in the terminal should now list it. If it is listed only
   without `-v`, the Mac lacks Apple's intermediate certificate: download
   [Developer ID - G2](https://www.apple.com/certificateauthority/DeveloperIDG2CA.cer) and open it too.
3. **Export.** In *Keychain Access → My Certificates* right-click *Developer ID Application: …*,
   choose *Export* and save it as `.p12` with a password. The entry must unfold to show a private key.
4. **API key.** In [App Store Connect → Users and Access → Integrations](https://appstoreconnect.apple.com/access/integrations/api)
   request access if it asks for it, then create a **team key** with the role *Developer*. Download the
   `.p8` file (possible only once) and note the key ID and, above the list, the issuer ID.
5. **GitHub environment.** Under
   [Settings → Environments](https://github.com/dborgards/eds-dcf-studio/settings/environments) create
   `macos-signing` (or open it, a release run creates it too), and under *Deployment branches and tags*
   allow only `main`. Add five **environment secrets**:

   | Secret | Value |
   | --- | --- |
   | `MACOS_CERTIFICATE` | the `.p12` file in base64: `base64 -i certificate.p12 \| pbcopy` puts it on the clipboard |
   | `MACOS_CERTIFICATE_PASSWORD` | the password from step 3 |
   | `APPLE_API_KEY` | the content of the `.p8` file, with its first and last line |
   | `APPLE_API_KEY_ID` | the key ID |
   | `APPLE_API_ISSUER_ID` | the issuer ID |

6. **Try it.** Start the *Release* workflow as a dry run. `sign` and `check` have to be green, without
   the warning *macOS archive not signed*; `check` prints `source=Notarized Developer ID`.
7. Keep the `.p12` and the `.p8` in a password manager and delete the files. They belong in no chat,
   no issue and no commit.

### When something fails

- *No usable certificate*: the `.p12` has no private key, holds another kind of certificate, or the
  certificate has expired.
- *Not notarized*: Apple's log is printed above the error and names the file it objects to. Without a
  log Apple was not done within 90 minutes, which can happen to the first submissions of a new
  account; run the failed job again later.
- *Notarization is refused although nothing changed*: Apple may have new terms that the Account Holder
  has to accept at [developer.apple.com](https://developer.apple.com/account).
- **A leaked key** is revoked at once: the API key in App Store Connect, the certificate through Apple.

## Microsoft Store

*The package is built by CI and by every release. The first submission, version 1.0.0, was made on
2026-12-21 and has been in the Store since December 2026.*

### What the package is

An MSIX package for Windows 10 (2004, build 19041) and later, in two architectures (x64, arm64),
bundled into one `EdsDcfStudio-<version>.msixbundle`. It holds the same application as the zip
archive — self-contained, so no .NET runtime is needed — but as loose files: inside a package they
are installed once and need no extraction at start, which a single-file executable would.
`LICENSE` and `THIRD-PARTY-NOTICES.md` are in the package root.

- **Identity** (from Partner Center, public): name `borgards.biz.EdsDcfStudio`, publisher
  `CN=997C7644-0C9A-4EF7-8665-453A2908D707`, publisher display name `borgards.biz`.
- **Store listing**: Store ID
  `9P1F1LP0388K`, <https://apps.microsoft.com/detail/9P1F1LP0388K>, and the protocol link
  `ms-windows-store://pdp/?productid=9P1F1LP0388K`. The README links it with Microsoft's Store
  badge.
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

The Store accepts a version of four numbers whose first is not 0 and whose fourth is 0. That is
why the application's releases start at 1.0.0, and the package version is simply:

> **the application's version with a fourth part of 0**; a pre-release label is dropped.

| Application | Package |
| --- | --- |
| `1.0.0` | `1.0.0.0` |
| `1.3.1-beta.2` | `1.3.1.0` |
| `0.3.0` | rejected: a package version cannot start with 0 |

The rule is `storePackageVersion` in `eng/msix/msix.mjs`, the only place; `eng/verify-msix.mjs`
tests it and CI runs that. The reasoning is in
[ADR 0013](decisions/0013-store-package-version.md). The file name carries the application
version (`EdsDcfStudio-1.3.0-win-x64.msix`), the manifest inside the package version.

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
*The project has been through these steps once, with 1.0.0.*

1. **Reserve the name** "EdsDcf Studio" (done). A reservation lapses after **three months**
   without a submission; if it does, reserve it again.
2. In the app's overview, **start a submission**.
3. **Packages**: upload `EdsDcfStudio-<version>.msixbundle`. Partner Center checks identity and
   version against the reservation and the earlier submissions; a version has to be higher than
   the last published one, which the rule above guarantees.
4. **Store listing**, per language: description, screenshots, the application's icon and a short
   "what's new". The package declares the application's eight languages, and 1.0.0 has a listing in
   each.
5. **Properties** and **age rating**: category (developer tools), the questionnaire. Partner Center
   also asks for a privacy policy URL (<https://studio.eds-dcf.net/#privacy>) and for the reason why
   the package needs `runFullTrust`.
6. **Pricing and availability**: free, markets, visibility.
7. **Submit for certification.** Microsoft's review takes anything from hours to a few days; the
   package is signed after it passes. With manual publishing chosen, as for 1.0.0, it goes live only
   when *Publish now* is pressed afterwards.

A Store version is not a GitHub release: it is the same code, published separately and later.
Submit after the release workflow has succeeded, with the bundle of that run.

## WinGet and Chocolatey

*Chocolatey has [the package](https://community.chocolatey.org/packages/edsdcf-studio) since 1.5.0; WinGet is
not submitted yet.* The Chocolatey package installs the zip archive of the GitHub release
([ADR 0065](decisions/0065-winget-and-chocolatey.md)), WinGet the
[installer](#windows-installer), so from 1.6.0 on. The templates are in `eng/winget` and
`eng/chocolatey`; `eng/package-managers.mjs` fills in version, date and checksums.

After a release, run *Actions → Package managers*. It writes both for the latest release, installs,
starts, upgrades and removes them on a Windows agent and keeps them as the artifact `package-managers`.

**WinGet**, a pull request to [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs):

1. Copy the folder `winget/manifests` of the artifact into a fork, on a branch of its own. Nothing else may
   be in the pull request, and only one version.
2. Title: `New package: dborgards.EdsDcfStudio version <version>`, later
   `New version: dborgards.EdsDcfStudio version <version>`.
3. The first time, a bot asks for Microsoft's contributor agreement. The account that opened the pull
   request has to accept it itself.
4. The checks run on their own; a moderator approves. The package can be installed about an hour after
   the merge, with `winget install dborgards.EdsDcfStudio`.

**Chocolatey**. Once: make an account at <https://community.chocolatey.org>, create the environment
`chocolatey` in the repository settings, limited to the branch `main`, and put the API key of the account in
its secret `CHOCOLATEY_API_KEY`. Then, for each release:

1. Tick *publish_chocolatey* when starting *Package managers*. The package is published only after it passed on
   x64 and arm64. A published version cannot be taken back, only hidden.
2. Automatic checks install the package and scan it, then a moderator looks at it. Answer remarks on the
   package's page; a corrected package may keep its version until it is approved.
3. Then `choco install edsdcf-studio` installs that version for everybody.

Name the WinGet command in the README and on the website only once it works.

## Mac App Store

*Submitted with 1.5.0, waiting for Apple's review.*

The package holds the same application as the archive for Apple silicon, in Apple's sandbox. What is
different in it, and why, is in [ADR 0059](decisions/0059-mac-app-store.md). The job
`package mac app store` of the *Release* workflow makes it with `eng/macos/package-store.sh`, in a dry
run too. Without credentials the job makes nothing and says so in a notice. It never holds up a release.
On pull requests CI starts the variant in the sandbox (job `mac app store (dry run)`).

### Setting it up, once

Needed: the membership and the Mac from [macOS signature](#macos-signature).

1. **App ID.** Under [Identifiers](https://developer.apple.com/account/resources/identifiers/list) press
   **+**, choose *App IDs*, then *App*. Platform and description as offered, *Bundle ID* **Explicit**:
   `net.eds-dcf.studio`. No capability has to be ticked. If the ID is there already, use it.
2. **Certificates.** Under [Certificates](https://developer.apple.com/account/resources/certificates/list)
   create two, with a certificate request as for the Developer ID: **Apple Distribution** and
   **Mac Installer Distribution**. Make a **new request for each**: from one request both get the same
   key, and macOS then finds only one of them. Open both with a double click.
3. **Provisioning profile.** Under [Profiles](https://developer.apple.com/account/resources/profiles/list)
   press **+**, choose *Distribution › Mac App Store Connect*, the App ID from step 1 and the *Apple
   Distribution* certificate from step 2. Download it.
4. **Export.** In *Keychain Access › My Certificates* select **both** certificates, right-click,
   *Export 2 items…* and save them as one `.p12` with a password.
5. **GitHub.** Add three secrets to the environment
   [`macos-signing`](https://github.com/dborgards/eds-dcf-studio/settings/environments):

   | Secret | Value |
   | --- | --- |
   | `MAC_STORE_CERTIFICATES` | `base64 -i certificates.p12 \| pbcopy` |
   | `MAC_STORE_CERTIFICATES_PASSWORD` | the password from step 4 |
   | `MAC_STORE_PROFILE` | `base64 -i <name>.provisionprofile \| pbcopy` |

6. **App Store Connect.** Under [Apps](https://appstoreconnect.apple.com/apps) press **+**, *New App*:
   platform macOS, name *EdsDcf Studio*, primary language, bundle ID `net.eds-dcf.studio`, and a SKU of
   your choice, for example `edsdcf-studio`.
7. **Try it.** Start the *Release* workflow as a dry run while a release is pending. It has to end with an artifact `store-mac-pkg`.

The certificates and the profile expire after a year. Then repeat steps 2 to 5.

### Submitting to the Store

1. Download `store-mac-pkg` from the run of the *Release* workflow that published the version, and
   unpack it.
2. Upload the `.pkg` with [Transporter](https://apps.apple.com/app/transporter/id1450874784). Apple
   checks it there and answers by e-mail as well.
3. In App Store Connect fill in the version: description, keywords, support URL
   (<https://studio.eds-dcf.net/imprint.html>), screenshots, privacy
   policy (<https://studio.eds-dcf.net/#privacy>), *App Privacy* (no data collected), age rating,
   category *Developer Tools*, price, and the build that was uploaded.
4. **Notes for the review**: say that the application opens CANopen device descriptions, and attach one,
   for example `tests/EdsDcfStudio.Core.Tests/TestData/sample-device.eds`. The examples on the start page work without any file.
5. **Submit for review.** With *Manually release this version* it goes live only on your click.

App Store Connect takes a build number once per version. It is the number of the workflow run, so a
second upload of the same version comes from a new run.

## Verifying a download

```bash
# 1. Integrity: the archive is the one the release lists.
sha256sum --check --ignore-missing SHA256SUMS.txt

# 2. Provenance: the archive was built by this repository's release workflow.
gh attestation verify EdsDcfStudio-1.4.0-linux-x64.tar.gz --repo dborgards/eds-dcf-studio
```

The second command works for the AppImages, the disk images and the SBOM too.

### The SBOM

The SBOM lists every NuGet package inside the executables and the .NET runtime of each platform
(`Microsoft.NETCore.App.Runtime.<rid>`) with version, licence and hash, for vulnerability scanners
and for the documentation duties of the EU Cyber Resilience Act. The runtime matters most: the
application carries its own, so a security update of .NET reaches users only with a new release.

There is one SBOM for all platforms. The property `eds-dcf-studio:platform` of a component names the
platforms that ship it.

`eng/package-release.sh` keeps the dependency list of each publish, and `eng/complete-sbom.mjs`
completes the output of the CycloneDX tool from it. A published package that the SBOM does not list,
or a platform without a runtime, fails the build, in CI too. Not listed is the start program of the
AppImages; `eng/linux/package-appimage.sh` pins it by version and hash.

## Release tooling

semantic-release and its plugins come from `package.json`. They run in the workflow only and never
reach a user, but they run beside the release token.

- **No npm inside.** semantic-release always installs `@semantic-release/npm`, which brings a whole
  copy of npm and with it most of the security advisories. Nothing here is published to npm and
  `.releaserc.json` does not name the plugin, so it is never loaded. The entry in `overrides`
  installs `@semantic-release/error`, a tiny package the tooling needs anyway, in its place. Remove
  the entry once semantic-release no longer depends on the plugin.
- **`npm audit` in CI** fails on high and critical advisories. If it turns red without a change to
  `package-lock.json`, a new advisory was published: update the package it names.

## When something goes wrong

| Symptom | Cause | Remedy |
| --- | --- | --- |
| *No v\* tag is reachable from main* | Seed tag missing | [One-time setup](#one-time-setup), step 1 |
| `verify` says *No release pending* but changes were merged | Only non-releasing commit types since the last tag | Intended. If a change was mislabelled, add a correctly typed commit |
| `package msix` fails in `makeappx` or `makepri` | The manifest or the package layout, which only the Windows job can check | Read the tool's message in the log; `eng/verify-msix.mjs` and `StorePackageManifestTests` cover what can be checked elsewhere |
| `release` fails with `EGITNOPERMISSION` or `EINVALIDGHTOKEN` | `RELEASE_TOKEN` missing, expired or without *Contents: write* | Renew the token; re-run the failed job |
| `release` fails after the tag was pushed, or says *There is no published release* | GitHub Release creation failed. semantic-release does not repeat it: it finds the tag and has nothing to do | [Finish the release by hand](#finishing-a-release-by-hand) |
| `attest` fails | Attestation service hiccup | *Re-run failed jobs* repeats `attest` alone against the retained files |
| The dry run announces a major version nobody planned | A commit since the last tag has `!` or a `BREAKING CHANGE:` footer | Intended if a user has to act after updating. Find out before the real run; a published version is not taken back |

A published release is not deleted or replaced. If a release is bad, the fix is the next patch
release.

### Finishing a release by hand

If the tag `vX.Y.Z` exists and the release does not, or lacks files, the run has kept what was to be published as
the artifact `released-files`. If there is no tag either, nothing was released: start the workflow again.

1. Download the files of the failed run and check them:

   ```bash
   gh run download <run-id> --name released-files --dir released-files
   (cd released-files && sha256sum --check SHA256SUMS.txt)
   ```

2. semantic-release uploads to a draft and publishes it last. Delete a draft that was left behind (on the
   releases page), then create the release. The notes are the section of the version in `CHANGELOG.md`:

   ```bash
   gh release create vX.Y.Z --verify-tag --title vX.Y.Z --notes-file notes.md released-files/*
   ```

   If the release is published and lacks files, add them with `gh release upload vX.Y.Z <files>`.

3. *Re-run failed jobs* in the same run. `release` finds the release complete, and `attest` signs the files.

## The first release

The first release was 1.0.0, on 2026-12-21. The project was set up to start in the 0.x range, with a seed tag
`v0.0.0`; the Microsoft Store accepts no version that starts with 0, so that was given up before
anything was published ([ADR 0013](decisions/0013-store-package-version.md)).

Nothing was done by hand for it. The commit that changed the rule carries a `BREAKING CHANGE:`
footer, and a breaking change after `v0.0.0` is 1.0.0.

1.0.0 therefore means "first release", not "feature-complete": the
[roadmap](ROADMAP.md) says what each version can do.

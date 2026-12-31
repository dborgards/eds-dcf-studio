# Security policy

## Supported versions

Fixes go into the **latest** release; there are no maintenance branches for older versions.
Upgrading to the newest release is the supported way to get a fix.

## Reporting a vulnerability

Please do **not** open a public issue for a security problem.

Use GitHub's private reporting — *Security* → *Report a vulnerability* on
[this repository](https://github.com/dborgards/eds-dcf-studio/security/advisories/new). The report
is visible only to you and the maintainers until an advisory is published.

Helpful to include: the application version and platform, what an attacker can do, and a
reproduction — ideally the smallest device description file that triggers the problem.

You can expect an acknowledgement within a week. Fixes are released as soon as they are ready and
credited in the advisory unless you prefer otherwise.

## Scope

This repository covers the EdsDcf Studio desktop application.

Reading, writing and validating the file formats is the job of
[EdsDcfNet](https://github.com/dborgards/eds-dcf-net), which the application consumes as a NuGet
package. A parser problem is usually fixed there and reaches the application with a dependency
update. If you are unsure which side a problem is on, report it here and it will be routed.

## A note on threat model

Device description files are **untrusted input**. An EDS, DCF, XDD or XDC file typically comes from
a device vendor's website, a customer, or an e-mail attachment, and opening one must never do more
than display it. A crash, a hang, unbounded memory use, a file written outside the location the
user chose, or any network access triggered by a crafted file is a security issue, not just a bug.

What the application does and does not do:

- It makes **no network connections** and sends no telemetry. It does not look for updates
  either. The links in the About panel (source code, issue tracker, sponsoring) and "Look for a new
  version" in the Help menu are handed to the operating system and open in your
  browser. XML device descriptions are parsed with external entities and DTD processing disabled
  (EdsDcfNet's secure XML reader).
- It writes only where the user saves or exports a file, plus its own settings file in the per-user
  configuration directory and, when it ends unexpectedly, a crash report beside it. The report stays
  there until the user deletes it; it is never sent. A PDO test case or a migration rule that the user
  adds is written at once to a JSON file beside the device file. A file that was opened changes only when the user saves it, and its
  previous content is kept beside it as `<name>.bak`. If another program changed the file since it was
  opened, the save is refused and the file stays as it is (since 1.2.0; 1.1.0 overwrites it).
- Release archives come with SHA-256 checksums, a CycloneDX SBOM and SLSA build provenance; see
  [docs/release-process.md](docs/release-process.md) for how to verify a download.

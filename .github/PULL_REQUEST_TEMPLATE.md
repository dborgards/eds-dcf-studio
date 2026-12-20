## What does this change?

<!-- One or two sentences. The "why" matters more than the "what" — the diff already shows the what. -->

## Type of change

<!--
Every commit on the branch must be a Conventional Commit, and so must the PR title.

Pull requests land as merge commits and every branch commit is retained, so semantic-release
analyses all of them -- a `docs:` title does not stop a `feat:` commit inside from publishing a
release. A breaking change needs its `BREAKING CHANGE:` footer in the *commit message*, where the
analyser reads it; the PR body is not analysed. See CONTRIBUTING.md. Examples:

  feat(editor): undo and redo for object attributes
  fix(app): keep the tree selection when the language changes
  feat(core)!: store settings per workspace          <- `!` = breaking
  docs: describe the release process
-->

- [ ] `feat` — new behaviour (minor release)
- [ ] `fix` / `perf` — bug or performance fix (patch release)
- [ ] `docs` / `test` / `refactor` / `chore` / `ci` — no release
- [ ] Breaking change (`!` in the title, plus a `BREAKING CHANGE:` footer explaining the migration)

## Checklist

- [ ] `dotnet build EdsDcfStudio.slnx -c Release` succeeds
- [ ] `dotnet test EdsDcfStudio.slnx -c Release` passes
- [ ] New behaviour is covered by a test
- [ ] New or changed UI text exists in **all eight** languages (`Strings*.resx`)
- [ ] UI changes were looked at in light and dark theme
- [ ] The roadmap item or ADR this relates to is referenced, if any

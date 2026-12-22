# Contributing to EdsDcf Studio

Thanks for helping. This page covers what is specific to this repository: where a change belongs,
how branches and commits work (they decide releases), how to run the tests, and how UI text and
translations are handled.

## Does your change belong here?

EdsDcf Studio is the desktop application. It sits **on top of**
[EdsDcfNet](https://github.com/dborgards/eds-dcf-net), which it consumes as a NuGet package.

- **Parsing, writing, converting and validating** EDS, DCF, XDD and XDC files → in
  [EdsDcfNet](https://github.com/dborgards/eds-dcf-net). A workaround in the application usually
  makes the eventual fix in the library harder, and every other user of the library stays broken.
- **Everything the user sees and does** — navigation, editing, comparison, presentation of
  validation results, translations, packaging → here.

What the application deliberately does not do is listed in
[docs/COMPARISON.md](docs/COMPARISON.md#what-edsdcf-studio-is-not); what is planned and in which
order, in [docs/ROADMAP.md](docs/ROADMAP.md).

## Getting set up

```bash
git clone https://github.com/dborgards/eds-dcf-studio.git
cd eds-dcf-studio
dotnet build EdsDcfStudio.slnx -c Release
dotnet test  EdsDcfStudio.slnx -c Release
dotnet run --project src/EdsDcfStudio.App
```

You need the **.NET 10 SDK or newer** (`global.json` pins `10.0.100` and rolls forward to a later
major if that is what you have installed). The application builds and runs on Windows, Linux and
macOS; the tests need no display, because the views are tested in Avalonia's headless platform.

A local build produces version `0.0.0`, deliberately: nothing in the build computes a version, it
only receives one from the pipeline or from semantic-release. To see what GitVersion makes of your
working copy:

```bash
dotnet tool restore
dotnet gitversion
```

Before pushing:

```bash
dotnet format EdsDcfStudio.slnx    # applies .editorconfig; CI verifies it
```

## Where code goes

Three projects, one direction of dependency — `App → Presentation → Core`:

| Project | Contains | Must not reference |
| --- | --- | --- |
| `EdsDcfStudio.Core` | Documents, file I/O through EdsDcfNet, settings | any UI framework, any MVVM library |
| `EdsDcfStudio.Presentation` | View models, UI text (`Strings*.resx`), service interfaces the views implement | Avalonia |
| `EdsDcfStudio.App` | Avalonia views, platform services, the composition root | — |

The first two rules are tests (`ArchitectureTests`), not conventions. The reasoning is in
[docs/architecture/arc42.md](docs/architecture/arc42.md) and the ADRs in
[docs/decisions/](docs/decisions/). A decision that spans several files is a candidate for a new
ADR; copy the structure of an existing one.

## Branching

Trunk-based, one long-lived branch:

| Branch | Purpose |
| --- | --- |
| `main` | Always releasable. A release aggregates everything merged since the last one. |
| `feat/…`, `fix/…`, `docs/…` | Short-lived. Branch from `main`, open a pull request into `main`. |

There is no `develop` and no release branch: the version is computed from the commits, so a
staging branch would only add a place for the two to disagree.

## Commits and pull-request titles decide the release

Pull requests are merged with a merge commit, and **every commit on the branch is retained and
analysed by semantic-release** — not only the pull-request title.

Write every commit as a [Conventional Commit](https://www.conventionalcommits.org/), and keep the
pull-request title one as well:

```
feat(editor): undo and redo for object attributes        -> minor release
fix(app): keep the tree selection when the language changes  -> patch release
feat(core)!: store settings per workspace                -> breaking (see below)
docs: describe the release process                       -> no release
```

Scopes: `app` (views, platform services), `presentation` (view models), `core`, `editor`, `diff`,
`pdo`, `validation`, `i18n` (translations), plus `docs`, `ci`, `build`, `deps`.

A breaking change needs both the `!` marker and a footer that says what to do about it:

```
feat(core)!: store settings per workspace

BREAKING CHANGE: settings.json moved from the per-user directory into the workspace folder.
Existing preferences are not migrated; language and theme have to be chosen once more.
```

For an application, "breaking" means a user has to do something after updating: a file the
previous version wrote no longer opens, a setting is lost, a command-line option changes.

A breaking change raises the **major** version (1.4.0 → 2.0.0), so it is worth asking first
whether the change can be made without one; see
[docs/decisions/0002-versioning-and-releases.md](docs/decisions/0002-versioning-and-releases.md).

Types that never release on their own: `docs`, `test`, `chore`, `ci`, `style`, `refactor`. Use
them honestly — labelling a behaviour change as `refactor` means it ships with no changelog entry
and no version bump, which is worse than a noisy changelog.

## Tests

Every behavioural change needs a test, and each layer has its own kind:

- **Core** (`tests/EdsDcfStudio.Core.Tests`) — real files from `TestData/`, real EdsDcfNet. No
  mocks of the library: what the application does with a real file is the thing worth knowing.
- **Presentation** (`tests/EdsDcfStudio.Presentation.Tests`) — view models on real services, with
  only the platform-bound ones replaced (`Fakes.cs`). Most behaviour is tested here, because it
  needs no UI framework and runs in milliseconds.
- **App** (`tests/EdsDcfStudio.App.Tests`) — the views in Avalonia's headless platform: bindings,
  visibility, run-time language and theme switching. Keep these few; test logic one layer down.

Test names are sentences that state the behaviour
(`A_file_that_cannot_be_opened_keeps_the_current_document_and_explains_why`), so a failing test
reads as a broken promise rather than as a method name.

Run a single class while iterating:

```bash
dotnet test EdsDcfStudio.slnx --filter "FullyQualifiedName~MainWindowViewModelTests"
```

New sample files go into `tests/EdsDcfStudio.Core.Tests/TestData/`; the other test projects link
that folder. Write them yourself or use files whose license allows redistribution — never a
vendor's file copied from a product download.

## UI text and translations

The application ships in **English, German, French, Spanish, Italian, Simplified Chinese, Korean
and Japanese**, switchable at run time. English is the source language and the fallback.

- No user-visible text in code or XAML. Add a key to
  `src/EdsDcfStudio.Presentation/Localization/Strings.resx` and use it: `{l:Tr Some_Key}` in a
  view, `ILocalizer` in a view model.
- A new key needs a value in **all eight** `Strings*.resx` files. `TranslationTests` fails the
  build otherwise, and also when a translation drops a `{0}` placeholder.
- The plain-language texts of the validation rules live in `RuleTexts*.resx` beside them and follow
  the same rule: all eight languages, same placeholders (`RuleTextTests`,
  [ADR 0014](docs/decisions/0014-plain-language-rule-texts.md)).
- German addresses the user with "du".
- Give every key a `<comment>` in `Strings.resx` that tells a translator where the text appears
  and what the placeholders stand for.
- **Protocol terms are not translated**: object and data type names (`VAR`, `UNSIGNED32`), access
  types (`rww`), format names (EDS, DCF, XDD, XDC), CiA document numbers. They are rendered by
  `ObjectDescriptions`, not taken from the resources.
- A view model that shows composed text keeps the *recipe* for it, not the result, so the text can
  be rendered again when the language changes (see `MainWindowViewModel.SetStatus`).

Corrections from native speakers are very welcome — the initial translations were drafted with AI
assistance and have not yet been reviewed by one. Use the `i18n` scope:
`fix(i18n): correct the Korean term for sub-index`.

## Looking at UI changes

Look at a UI change in **light and dark** theme and in at least one language with long words
(German) and one with CJK text (Japanese) before opening a pull request. The intended look and
the interaction principles are in [docs/design/README.md](docs/design/README.md).

- **Colours** come from the semantic brushes in `App.axaml` (`StudioAccentBrush`, …), each defined
  for both themes. No colour values in views.
- **Icons** are stroke outlines on a 24 × 24 grid in `Styles/Icons.axaml`, drawn by the `StrokeIcon`
  control in the surrounding text colour. Add new ones from [Lucide](https://lucide.dev) (ISC) so
  the set stays consistent.
- **Flags** in the language menu are drawn by `LanguageFlag`. A flag stands for a language, so the
  language's own name always accompanies it; a new language needs a drawing there.

## Comments: the why, not the history

A comment is read as current, so it goes stale silently when it describes how the code got there.

- Say what the code does and why, in the present tense.
- An inline comment may carry one issue or pull-request link (`#123`) as the pointer to its
  history.
- Write code, comments, commit messages and documentation in English.

## Device templates

"New" starts from the EDS files in `src/EdsDcfStudio.Core/Templates/`. A template is a complete,
valid device description; `NewDeviceTests` checks that each one validates without errors and
declares its profile in object 1000h. A new template needs an entry in `DeviceTemplates`, a title
and a text in all eight languages (`Template_<id>_Title`, `Template_<id>_Text`), and should pass
`edsdcf-check --profiles`. Write templates from the specification — never from a vendor's file.

## Reporting bugs

Use the issue templates. The smallest file that shows the problem is worth a great deal: it can go
into `TestData/` as-is, which usually means the fix ships in the next release.

## License

Contributions are accepted under the [MIT License](LICENSE). There is no CLA — opening a pull
request licenses your contribution under the repository's license.

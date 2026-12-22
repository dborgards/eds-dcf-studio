# EdsDcf Studio — notes for coding agents

Cross-platform desktop application (Avalonia 12, .NET 10) for CANopen device descriptions: EDS/DCF
(CiA 306) and XDD/XDC (CiA 311). Built on the EdsDcfNet NuGet package.

## Commands

```bash
dotnet build EdsDcfStudio.slnx -c Release
dotnet test  EdsDcfStudio.slnx -c Release           # headless, no display needed
dotnet test  EdsDcfStudio.slnx --filter "FullyQualifiedName~SomeTests"
dotnet format EdsDcfStudio.slnx                     # CI runs it with --verify-no-changes
dotnet run --project src/EdsDcfStudio.App -- tests/EdsDcfStudio.Core.Tests/TestData/sample-node.dcf
```

`CI=true dotnet build …` turns warnings into errors, as the pipeline does.

## Rules that are enforced by tests

- `App → Presentation → Core`. Core references no UI framework and no MVVM library; Presentation
  references no Avalonia (`ArchitectureTests`).
- Every UI text is a key in `src/EdsDcfStudio.Presentation/Localization/Strings.resx` and exists in
  **all eight** `Strings*.resx` files with the same `{n}` placeholders (`TranslationTests`).
- Every rule of EdsDcfNet's catalogue has its plain texts in **all eight** `RuleTexts*.resx`; a library
  update that adds a rule fails until they are written (`RuleTextTests`, ADR 0014).
- Every `{l:Tr Key}` in a `.axaml` file exists (`XamlTextKeyTests`).

## Conventions

- English everywhere: code, comments, commits, docs.
- Conventional Commits; they decide the release. Scopes and what counts as breaking are in CONTRIBUTING.md.
- Commit, tag and push only when asked. Never create or move `v*` tags — semantic-release owns them.
- One pull request per concern; behaviour changes come with a test in the lowest layer that can
  express them (Core → Presentation → App).
- No user-visible text in code or XAML. Protocol terms (`VAR`, `UNSIGNED32`, `rww`, EDS, CiA 306)
  are never translated; they come from `ObjectDescriptions`.
- Opened files are saved only through `CanOpenFile.Eds/Dcf/Xdd/Xdc.UpdateString` on the text
  they were read from, in their own encoding (`SourceEncoding`), via a temporary file and a `.bak`;
  never through the rewriting writer (`WriteToString`/`WriteFile`), which loses formatting. XML is
  read back and compared before it is written; offer an editor only where `EditRules` says a save
  writes it (ADR 0015). New documents use the writer.
- Device templates for "New" are EDS files in `src/EdsDcfStudio.Core/Templates/`; each must pass
  validation without errors (`NewDeviceTests`).
- Icons are stroke geometries in `Styles/Icons.axaml`, drawn by `StrokeIcon`; colours come from the
  semantic brushes in `App.axaml`, never from literal values in a view.
- EdsDcfNet's model types are the domain model (ADR 0003). Do not add mapping layers; if the
  library lacks something, raise it in dborgards/eds-dcf-net.
- A view model that composes text keeps the recipe (`Func<ILocalizer, string>`), so it can be
  re-rendered when the language changes.
- Avalonia 12: compiled bindings are on by default — every view and data template needs
  `x:DataType`.
- Package versions live in `Directory.Packages.props` only.

## Where to look

- `docs/architecture/arc42.md` — structure and the reasons for it
- `docs/decisions/` — ADRs; add one for decisions that span several files
- `docs/ROADMAP.md` — what comes next; do not build ahead of the current milestone unasked
- `docs/design/README.md` — UI principles and the target design

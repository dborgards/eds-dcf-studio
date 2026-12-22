# ADR 0004 — Localization with resource files and a run-time localizer

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-20 |
| Quality goals | Q4 Internationalization, Q1 Usability |

## Context

Requirements:

- English is the default and source language of everything: code, documentation, UI.
- The UI ships in **English, German, French, Spanish, Italian, Simplified Chinese, Korean and
  Japanese**.
- The language can be **switched at run time**, without a restart and without losing state.
- By default the application **follows the operating system's** language; an explicit choice
  overrides that and is remembered.
- Adding a language should not require a programmer.

Avalonia has no built-in localization mechanism; .NET has resource files (`.resx`) with satellite
assemblies and culture fallback.

## Decision

1. **Text lives in `.resx` files** in the Presentation project: `Strings.resx` is English and
   neutral; `Strings.<tag>.resx` holds each translation (`de`, `fr`, `es`, `it`, `zh-Hans`, `ko`,
   `ja`). Keys are structured names such as `Detail_DataType`; every key has a translator comment
   in the English file.
2. **All lookups go through `ILocalizer`**, which knows the current language and raises
   `LanguageChanged`. Nothing reads resources directly and no generated strongly-typed resource
   class is used, because such a class resolves text once, statically.
3. **XAML binds text with a markup extension**, `{l:Tr Key}`, that produces a binding to an
   observable of that key's text. A language change pushes a new value to every bound property.
4. **View models that compose text keep the recipe** (a function of the localizer), not the
   result, and re-evaluate it on `LanguageChanged`.
5. **"System default" is the absence of a choice**: the stored setting is empty, and the language
   is resolved from the operating system's UI culture — exact tag, then parent cultures
   (`de-AT` → `de`), Chinese variants to Simplified Chinese, everything else to English.
6. **Protocol vocabulary is not translated**: object types, data types, access types, format
   names, CiA document numbers, and all content of the opened file.
7. **Completeness is tested**: every language defines every key; every translation uses the
   placeholders of the English text; every key referenced in XAML exists. A missing key renders as
   `!Key!`.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **Generated resource class with `x:Static`** | Simple and compile-checked, but static: a language change needs a restart or a rebuild of every view. |
| **Reload the views on language change** | Loses scroll positions, expansion state and focus; every view would need save/restore code. |
| **gettext / PO files** | The translator-friendly standard, with plural forms. Needs additional tooling and a build step in a .NET project; `.resx` is supported by the SDK, by IDEs and by common translation tools. Reconsider if plural handling becomes painful. |
| **JSON files loaded at run time** | No culture fallback, no tooling, and translations become loose files beside a single-file executable. |
| **A localization library** (for example a XAML localization extension package) | A dependency for what is about a hundred lines here, and the behaviour — observable text, test hooks — is specific to this application. |
| **Constants class for keys** | Compile-time safety for keys in C#, but duplicates every key and does not cover XAML. The tests in point 7 give the same protection for both. |

## Consequences

**Good**

- Switching is instant and keeps all state; it is covered by a view test.
- Adding a language is one `.resx` file and one line in `AppLanguages`; the tests then list
  whatever is missing.
- Translators work with a standard format.

**To live with**

- **Keys are strings.** A typo is caught by a test, not by the compiler.
- `Localizer.Current` is an ambient static, needed because markup extensions cannot be injected.
  It is set once in the composition root; tests that touch it must not run in parallel.
- **No plural forms.** Text is phrased to avoid them ("Objects: 7" rather than "7 objects" would
  be the safe pattern; where a count is embedded, the wording must work for any number in every
  language). This is a known weakness of `.resx`.
- **Validation messages are not covered.** EdsDcfNet produces them as English sentences. *Decided in
  M2 ([ADR 0014](0014-plain-language-rule-texts.md)):* the application has plain texts of its own per
  rule code, in all eight languages; the library's message stays English and is shown as a detail, and
  for findings without a rule code it is all there is.
- The bundled UI font (Inter) has no CJK glyphs; Chinese, Korean and Japanese text is drawn with
  whatever font the operating system substitutes. Acceptable on Windows and macOS; on Linux it
  depends on installed fonts.
- Right-to-left languages are not supported and none is planned.
- The initial translations were drafted with AI assistance and need review by native speakers
  (arc42, R4).

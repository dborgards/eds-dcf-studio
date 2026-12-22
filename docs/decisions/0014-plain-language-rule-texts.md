# ADR 0014 — Plain-language rule texts live in the studio, per rule code

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-21 |
| Quality goals | Q1 Usability, Q4 Internationalization |
| See also | [ADR 0003](0003-edsdcfnet-as-domain-model.md), [ADR 0004](0004-localization.md) |

## Context

A finding showed the rule code, the library's English catalogue title and the library's raw
message. That is accurate and too technical for most people who open a device description: it says
which rule fired, not what is wrong in their file or what to do about it. The catalogue has no
text for that and is English only. The messages carry the details of one occurrence and are not a
stable basis for text.

## Decision

1. **The studio has three texts of its own for every rule code**: a title, an explanation and
   advice ("what to do"). They live in their own resource family next to the UI strings,
   `RuleTexts.resx` (English, neutral) and `RuleTexts.<tag>.resx`, with the keys
   `<CODE>_Title`, `<CODE>_Explanation` and `<CODE>_Action`. They are not part of `Strings*.resx`,
   but follow the same rule as the UI: they exist in all eight languages.
2. **`ILocalizer.FindRuleText(code)` returns the texts of a code, or `null`** when the studio has
   none. A view model keeps the code and asks again when the language changes, as with every
   other composed text.
3. **The card leads with the plain texts; the technical facts (code, catalogue title, raw message,
   requirement, source, location, line, value) move into a collapsible "Details" area** of the
   same card. The buttons stay outside it.
4. **Without plain text the card looks as before**: catalogue title (if any) and raw message on
   top, the details open, no empty block. This covers unknown codes and findings without a code.
5. **Nothing matches on the message text.** The only key is the rule code.
6. **A tripwire test compares `RuleTexts.resx` with `CanOpenValidationRuleCatalog`**: every rule
   has all three texts, and no text exists for a code the catalogue lacks. Every shipped language
   has exactly the keys of the English file, with the same `{n}` placeholders, so a missing or
   partly translated file cannot slip in. A new EdsDcfNet version with a new rule fails the tests
   until its texts are written in all languages.
7. Reports (Core) keep the library's language-neutral text and are unchanged.

## Alternatives considered

| Option | Why not |
| --- | --- |
| **Wait for fix texts in EdsDcfNet's catalogue** | Open-ended, English only, and the audience of the library is not the audience of the studio. |
| **Put the texts into `Strings*.resx`** | Would mix UI text with a catalogue that must follow the library's rules. |
| **Derive text from the raw message** | Messages are not stable, and one code can have several messages. |

## Consequences

- The texts are per code, so they have to be true for every situation the code is raised in; where
  a code has several causes the text is general. Per-cause texts wait for
  [dborgards/eds-dcf-net#762](https://github.com/dborgards/eds-dcf-net/issues/762).
- Updating EdsDcfNet may require new texts (the tripwire says which), in all eight languages.

## Addendum, 2026-12-22: texts per cause

EdsDcfNet 1.21 names the exact cause of a finding (`PRF004.cia408-resolution-reserved`; #762 is
done) and lists the causes of each rule in its catalogue.

- Texts per cause are **optional**. They use the keys `<cause>_Title`, `<cause>_Explanation` and
  `<cause>_Action` in the same `RuleTexts*.resx` files.
- `ILocalizer.FindRuleText(code, cause)` looks up the cause first and falls back to the text of
  the code, which every rule still has.
- A cause that has a text has all three parts in all eight languages, and the catalogue must list
  it, so a cause renamed by a library update fails the tests.
- Started with the causes of PRF004 and PRF001. Others follow where the general text is too vague.

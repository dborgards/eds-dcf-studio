# ADR 0030 — Names, keyboard reach and contrast are checked by tests on every screen

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-22 |
| Quality goals | Q1 Usability |
| See also | [Design guide](../design/README.md), QS-14 in [arc42](../architecture/arc42.md) |

## Context

The application is to be usable with the keyboard alone and with a screen reader, and readable in both
themes (WCAG 2.1 AA). A review of 22 screens found gaps that nobody sees while drawing a view: rows of lists
that a screen reader calls by the name of their .NET type, sixteen buttons called just "Edit", white text on
the light accent of the dark theme at 2.1:1, a Tab key that leaves the open command palette.

Avalonia names the row of a list by the first name it finds: `AutomationProperties.Name`, the text of a single
text block, `ToString()` of the row's view model. The closed value of a combo box is always `ToString()`.

## Decision

1. A view model that is a row, an option or a tab says itself in `ToString()`: what the row shows, as one
   sentence in the chosen language, including what the row shows by a mark or a colour only. `SpokenText`
   joins the parts. Where Avalonia does not look at `ToString()` (tree items, buttons with several texts),
   the view model has `AccessibleName` and the view binds it.
2. An editor is called by the label beside it. `FieldView` and `ChoiceFieldView` have a `Label` for that; their
   message is the help text of the box.
3. What changes without the focus moving there is a live region: the status line, the messages of refused
   input, the highlighted result of the command palette.
4. What a button in a row does, Enter does on the row. The Tab key stays in the command palette while it is open.
5. Texts have a contrast of at least 4.5:1 and icons of 3:1, on every surface they appear on, selected rows and
   the pointer over a button included. The theme's own resources are overridden in `App.axaml` where they
   miss that. A selected row also has a bar in the accent, as its soft background alone is hard to see.
6. `AccessibilityTests` opens every screen and checks names, the reach of the Tab key and contrast in both themes.

## Consequences

- A new screen is added to `AccessibilityScenes`; a new kind of row without a text of its own fails there.
- `ToString()` of these view models is user-visible text and not free for debugging.
- The tests see what the application tells the operating system, not what a screen reader makes of it. How
  VoiceOver, Narrator and NVDA read it has to be tried on a real computer. VoiceOver was,
  on 2026-12-23; Narrator and NVDA are open.
- Texts over pictures and gradients are not measured; there are none.

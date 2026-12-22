# ADR 0024 — The zoom scales the whole interface by a layout transform

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-22 |
| Quality goals | Q1 Usability |
| See also | [ADR 0005](0005-three-layer-structure.md), [ADR 0007](0007-source-pane-as-a-line-list.md) |

## Context

The interface is dense: object tables, a source pane and an inspector side by side. People with high
resolution screens or poor eyesight want it larger, people who compare much want it smaller.
Changing only the font sizes would break the proportions (icons, spacing and hit areas would stay)
and would need every style to follow.

## Decision

1. One zoom for the whole interface, 50 % to 200 % in steps of 10, default 100 %. It is stored as
   `ZoomPercent` in the settings; a stored value outside the levels is brought to the nearest one.
   The value and the commands (zoom in, zoom out, actual size) are in the Presentation layer; the
   App layer applies them.
2. The window's content sits in a `LayoutTransformControl`, not under a render transform: the layout
   is computed in the smaller or larger room, so a large zoom behaves like a smaller window and the
   existing rules for small windows apply. The interface, the status line and the command palette
   are three such layers.
3. Popups (drop-downs, flyouts, context menus, tooltips) are not children of that content. One style
   sets `Popup.InheritsTransform`, so that each takes the scale of the control it opens from. The
   confirmation dialog is a window of its own and is given the zoom when it is created.
4. Not scaled: the window's frame, its size and minimum size, the native macOS menu and the system's
   file dialogs.
5. Where a large zoom leaves less than 800 × 470 units above the status line — less than the panes'
   smallest widths allow — everything above the status line scrolls, so that nothing is out of
   reach. Before that, the centre pane may give up to 60 units more than at the actual size.
6. Pointer positions that the window handles itself are measured in the layout's units, and the pane
   widths the user drags are units too, so they keep their meaning at another zoom.

## Consequences

- A new popup needs nothing: the style covers it. A new window of its own has to apply the zoom.
- Known limit: from about 150 % in a small window, and at 200 % in a window of the default size, the
  interface scrolls sideways or up and down. Folding the inspector away there would avoid most of
  it; that is not built ([roadmap](../ROADMAP.md)).
- macOS shows the three entries with the key equivalents ⌘+, ⌘− and ⌘0 in the menu; the number pad
  keys are bound on Windows and Linux only.

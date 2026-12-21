# ADR 0011 — One active view instead of parallel page flags; the activity rail switches it

| | |
| --- | --- |
| Status | Accepted; supersedes point 3 of [ADR 0010](0010-shared-validation-path-and-folder-summary.md) in part |
| Date | 2026-12-21 |
| Quality goals | Q1 Usability, Q5 Maintainability |

## Context

Until the folder validation, the main area held one thing: the welcome page, the New page or the
document in front. ADR 0010 added the folder summary as one more page, which covered the document
without a tab, left it when a tab was chosen and came back through a command. In
`MainWindowViewModel` that meant two flags (`IsCreating`, `IsShowingFolder`) and a set of derived
properties (`ShowWelcome`, `ShowDocument`, `SelectedTab`, the commands' `CanExecute`) that each
had to combine both. A third page would have meant a third flag and another term in each of them,
and a state like "New page and folder summary both showing" was only prevented by every setter
remembering to clear the other.

The design notes always planned an activity rail, "once there is a second view to switch to". There
are now two: the documents and the folder validation.

## Decision

1. **One fact: `ActiveView`.** `ShellView { Documents, Folder }` is the view in front. `IsShowingFolder`,
   `IsShowingDocuments`, `ShowWelcome`, `ShowDocument`, `ShowNewPage`, `ShowTabs`, `ShowFolderPage`,
   `ShowFolderEmpty`, `CanSave` and `CanWorkOnDocument` are derived from it (and from the documents
   and the summary) and cannot contradict each other. `SwitchViewCommand` is the only way to change
   it by hand; opening or showing a document, `New` and a "Validate folder…" that was given a
   folder switch the view as a side effect of what they do.
2. **The pages inside a view are that view's own state.** The New page (`IsCreating`) belongs to
   the documents view: switching to the folder view hides it and switching back shows it as it was.
   Switching never loses anything — tabs, the tab in front, the New page in progress and the folder
   summary stay as they are. The tab strip belongs to the documents view and is not shown in the
   folder view; `SelectedTab` no longer depends on the view.
3. **The folder view always exists.** Without a summary it shows an empty state: one sentence on
   what the view does and the "Validate folder…" button. That makes the rail's second button
   meaningful from the first minute and removes the "bring the summary back" command
   (`ShowFolderSummaryCommand`); "Go to documents" and "Go to folder validation" in the palette and
   Ctrl/⌘ 1 and 2 (View menu on macOS) take its place.
4. **Closing keeps the view.** Closing the summary (its button, Ctrl/⌘ W) discards it and stops a
   run, and the folder view stays in front with its empty state; Ctrl/⌘ W there does nothing more.
   Ctrl/⌘ W in the documents view is unchanged. Staying is predictable: the user is where they
   chose to be.
5. **Commands that need a document are tied to the documents view.** Validate, Save and Export
   report run only while the documents view is in front (`CanWorkOnDocument`, `CanSave`), so a
   shortcut cannot act on a document the user cannot see; the command bar hides what is not
   available, as it does without a document.
6. **The rail shows what happens behind the view in front.** The folder button carries a small
   activity mark while a run goes and an error dot after a run whose files have errors or cannot be
   read — only while the documents view is in front, and without numbers (`RailMark`, `FolderMark`).

## Alternatives considered

| Option | Why not |
| --- | --- |
| Keep the flags and add the rail on top | Two sources of truth for what is in front; every new page multiplies the combinations. |
| A tab for the folder summary | A tab is a document with a file; the summary is neither (ADR 0010). |
| Closing the summary returns to the documents | The user chose the view; being moved out of it by closing something in it is surprising, and the empty state explains what to do next. |
| Make the view a navigation stack | Two views that are peers, each keeping its state, need no history. |

## Consequences

**Good**

- The window's layout is a function of `ActiveView`; a test per derived state replaces a test per
  combination of flags.
- The folder validation is reachable from the first start and after every other action.
- A further view is one enum member, one rail button and one more derived flag.

**Bad**

- The rail adds 48 pixels of width to every screen, including the welcome page.
- The screenshots in the design notes that show the shell without a rail are out of date until they
  are replaced.
- The folder view has an empty state to keep in eight languages.

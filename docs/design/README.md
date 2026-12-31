# Design

How EdsDcf Studio is meant to look and behave, and why. This page is the reference for anyone who
adds or changes UI — including coding agents. It describes principles and the visual language;
the roadmap says which screens exist when.

Usability is the project's first quality goal
([arc42 §1.2](../architecture/arc42.md#12-quality-goals)): someone who has never used a CANopen
tool gets a useful answer from a file within a minute, without documentation.

## Where things stand

**Implemented:** everything under "Components and behaviour" below, on `main`; version 1.0.0 has the
viewer and the validator. The screenshots show the interface of version 1.4.0, with
the named view bar. They come from the same test as the pictures of the user manual, see
[docs/manual](../manual/README.md):

| | |
| --- | --- |
| ![Editing](screenshots/edit-light.png) Editing an EDS, with a preview of what a save writes | ![Finding, dark](screenshots/finding-dark.png) A finding with a quick fix, in the dark theme |
| ![Comparison](screenshots/compare-light.png) Two files compared by object | ![PDO view](screenshots/pdo-light.png) The PDO view |
| ![Overview](screenshots/overview-light.png) The overview of a DCF | ![Counterexample](screenshots/counterexample-light.png) The PDO simulator with a frame that two device versions read differently |
| ![PDO simulator](screenshots/simulator-light.png) The PDO simulator with a line of a CAN trace | ![Compatibility](screenshots/compatibility-light.png) The rating of a new device version |
| ![Migration](screenshots/migration-light.png) A configuration on its way to a new device version | ![SRDO view](screenshots/srdo-light.png) The SRDO view |
| ![Welcome page](screenshots/welcome-light.png) Welcome: the two ways in | ![New device](screenshots/new-device-light.png) New: start from a device specification |
| ![Document, light](screenshots/document-light.png) A new CiA 402 device, not saved yet | ![Document, dark, German](screenshots/document-dark-de.png) A DCF in the dark theme, in German |
| ![Object table](screenshots/table-light.png) The object dictionary as a table | ![Filter, dark, German](screenshots/filter-dark-de.png) The filter, in the dark theme, in German |
| ![Folder validation](screenshots/folder-light-de.png) The folder validation view, with the activity rail, in German | ![Folder validation, dark, German](screenshots/folder-dark-de.png) The folder validation view in the dark theme, in German |

**Target design** — the screens were designed as artboards before they were built (workspace with
table, inspector and problems panel; PDO mapping; menus and About). They are working material and live
outside the repository; where they and this page differ, this page is right.

## Principles

1. **The file is the hero.** Chrome is quiet; the device description gets the space and the
   contrast. No decoration that does not carry information.
2. **Answer first, then detail.** Every screen leads with what people came for — the product, the
   object, the finding — and puts the rest one step behind it.
3. **One obvious next step.** A screen has one primary action, in the accent colour. On the
   welcome page there are two, because there are two reasons to be there.
4. **Nothing to learn that the platform already taught.** Standard shortcuts (with the platform's
   modifier), standard dialogs, drag and drop, undo that always works.
5. **Speak CANopen, explain CANopen.** Protocol terms are shown exactly as the standards write
   them and are never translated; everything around them is plain language in the user's own.
6. **Never lose the user's place.** Switching language or theme, a failed open, a save — none of
   them resets selection, scroll position or expansion.
7. **Problems come with a way out.** A finding says what is wrong, where, why it matters, and —
   where there is one obvious repair — offers it.
8. **Honest states.** "Not saved" is shown as long as it is true. A feature that is not there yet
   is absent, not greyed out with an apology.

## Visual language

### The mark

![The application icon](../../src/EdsDcfStudio.App/Assets/app-icon.svg)

The square brackets of an EDS section header — `[1018]` — around three entries in the area
colours: what a device description is made of, and the colour code the application uses for it.
It is the application icon and the mark in the command bar, on the welcome page and in the About
panel. Its colours are fixed and do not follow the theme.

| File (`src/EdsDcfStudio.App/Assets/`) | Use |
| --- | --- |
| `app-icon.svg` | The source, on a 64-unit grid |
| `app-icon-16.svg` | Redrawn on the pixel grid for 16 × 16 |
| `EdsDcfStudio.ico` | Windows executable; window icon on Windows and Linux |
| `EdsDcfStudio.icns` | macOS application bundle, built by `eng/package-release.sh` |

`Brand.Mark` in `Styles/Icons.axaml` is the same drawing for use inside the application. After
changing an SVG, run `python3 eng/generate-app-icon.py` (needs `rsvg-convert` and Pillow), update
`Brand.Mark` to match and commit the results.

### Colour

Views use **semantic brushes** only (`App.axaml`); every brush has a light and a dark value.

| Role | Brush | Light | Dark |
| --- | --- | --- | --- |
| Window | `StudioWindowBrush` | `#F4F6F4` | `#0F1213` |
| Panels, cards, bars | `StudioPanelBrush`, `StudioBarBrush` | `#FFFFFF` | `#171B1D` |
| Recessed areas | `StudioSunkenBrush` | `#EDF0ED` | `#111516` |
| Lines | `StudioLineBrush` | `#DCE1DD` | `#2A3135` |
| Text | `StudioTextBrush` | `#14181A` | `#E6EAEA` |
| Secondary text | `StudioMutedBrush` | `#5C6763` | `#96A19E` |
| Accent — primary action, indices, selection | `StudioAccentBrush` | `#0A736E` | `#3CC8B4` |
| Accent, soft — selected card, chips | `StudioAccentSoftBrush` | `#DDF0EE` | `#173B38` |
| Error | `StudioErrorBrush` | `#C22F3B` | `#FF7A84` |
| Warning | `StudioWarningBrush` | `#8F5B00` | `#F2B84B` |
| Sponsoring | `StudioSponsorBrush` | `#C2317A` | `#F778BA` |
| Dimmed backdrop behind the search | `StudioBackdropBrush` | `#141A1C` at 40 % | `#000000` at 60 % |

The accent is a petrol green; neutrals lean slightly towards it so the surfaces do not look grey
next to it.

**Area colours.** The object dictionary's index ranges each have a colour, used as a small bar
wherever objects are listed — tree, tables, PDO blocks, legends:

| Area | Range | Brush | Light | Dark |
| --- | --- | --- | --- | --- |
| Communication profile | 0x1000 – 0x1FFF | `StudioAreaCommunicationBrush` | `#0B7A75` | `#3CC8B4` |
| Manufacturer-specific | 0x2000 – 0x5FFF | `StudioAreaManufacturerBrush` | `#B7791F` | `#F2B84B` |
| Device profile | 0x6000 – 0x9FFF | `StudioAreaDeviceProfileBrush` | `#3F5BD9` | `#8C9EFF` |
| Other | | `StudioAreaOtherBrush` | `#7A8581` | `#7F8A87` |

Colour never carries meaning alone: an area bar sits next to the area's name or an index that
shows the range; errors and warnings differ in position and wording as well as hue. Text colours
and icons keep WCAG AA contrast (4.5:1 and 3:1) in both themes, on selected rows too; a test
measures it on every screen
([ADR 0030](../decisions/0030-names-keyboard-and-contrast-are-tested.md)). A selected row has the soft
accent as its background and a bar in the accent at its left.

### Type

- **Interface:** Inter (bundled). Sizes: 30 display, 20 title, 15 – 16 emphasis, 13 – 14 body,
  12 labels, 11 section headings in tracked capitals.
- **Indices and values:** monospaced, always — `0x1018`, `UNSIGNED32`, `rww`, default values.
  Their alignment carries meaning, and the change of face tells protocol vocabulary from prose.
  The face is JetBrains Mono NL (bundled), the variant without ligatures: `0x` must stay two
  characters. The platform's monospaced faces follow as fallbacks.
- Chinese, Japanese and Korean text uses the platform's font through fallback.

### Icons

Line icons on a 24 × 24 grid with round caps and a 2-unit stroke, drawn in the surrounding text
colour (`StrokeIcon`). Outlines come from [Lucide](https://lucide.dev). Icons accompany a text
label on commands; icon-only buttons are reserved for the three global controls at the top right
— theme, language, About — and for places where a small window has no room for the label (see
"Small windows"), and always have a tooltip and an accessible name.

### Shape and space

Corner radius 10 – 12 for cards and tiles, 8 for buttons and inputs, 6 for chips. One-pixel lines
separate regions; there are no drop shadows except under menus and popovers. Spacing follows a
4-pixel grid.

## Components and behaviour

**Command bar.** The menu button (Windows and Linux; macOS has its menu bar), mark and name; file commands
with icon and label (New, Open, Save); search; the three global controls. Save is the primary button and is always
there, so it keeps one place; it is enabled only when there is something to save — a new document,
or an opened file with changes (or typed text that is not applied yet) — and greyed out
otherwise: with nothing open, on a clean file, on the New and Create DCF pages, in
the folder validation and while a save is running. Undo
and Redo are two icon buttons beside Save while a document is in front; their tooltips name the
change ("Undo: Change DefaultValue of 0x1017"). It stays across all views of the activity rail.

**Activity rail.** One button for each view, an icon with its name below: Documents, Folder, Compare,
Migration ([ADR 0057](../decisions/0057-named-commands.md)). The name never disappears.

**Menu button.** It opens File, Edit, View, Go and Help: the entries of the macOS menu bar, from the same
code (`MainMenu`), with their shortcuts and in the state they have at that moment.

**Actions of the object.** "Actions" beside the address in the details opens what the context menu of the
row has: rename, add a sub-object, duplicate, move, copy as, paste, find and replace, remove. What cannot
be done with the object is greyed out.

**Small windows.** The window can be as small as 900 × 560, and nothing in it overlaps or breaks a
word apart there. The command bar gives up the name beside the mark first (below about 1120 px),
then the captions of New and Open (below about 990 px; Save keeps its caption); the
search field takes what is left. These two widths are container queries, chosen with the bundled
typeface in all languages. The tree and the inspector keep the width the user gave them while there
is room; otherwise the inspector gives way first (down to 280 px), then the tree (down to 220 px),
and both return when the window grows. The problems panel takes less height in a low window; its
heading, summary and chips wrap, and its toolbar puts the text box and the grouping on a second
(if need be a third) row. In a narrow panel a finding's message stands below its code and location,
and in narrow overview cards a value stands below its label. Headings that can be long — product
and vendor name, tab titles — are one line with an ellipsis and the full text in a tooltip.

**View bar.** Below the document tabs, one line names what can show beside the object dictionary: Overview,
PDOs, SRDOs (for a device that has them), CAN-IDs, Profile, Node-IDs, Target systems (for EDS and DCF) and
Source. The one that shows has the accent colour and a bar below it. Beside the table the overview steps
aside, and choosing the view that shows, or the cross behind the names, gives the table the whole width.
At the right end stand two menus: **Export** with every report about the document, and **Reuse** with compare,
Create DCF, New from this device, convert and migrate. An entry that cannot run now is greyed out, not
hidden. In a narrow window the icons go first, then the captions of the menus; the names of the views
always stay. A new view or report goes here and gets no place of its own elsewhere
([ADR 0055](../decisions/0055-view-bar.md)).

**Activity rail.** A narrow vertical strip (48 px) at the left edge of the window, between the
command bar and the status bar, with one icon button per view, top-aligned: Documents (stacked
sheets), Folder validation (the folder with a check mark), Compare (two joined points) and Migration (an arrow into a file). The view in front is marked by an
accent bar at the rail's edge and the accent colour of its icon; the others are muted. Each button has
a tooltip that names the shortcut ("Documents (Ctrl+1)") and an accessible name, is reached with Tab
and operated with Space or Enter. Switching never loses anything: the tabs, the tab in front, the New
page in progress, the folder summary, the sides of the comparison and the migration stay as they are. The **documents** view is what the window
showed before the rail: tab strip, welcome page, New page, document. The **folder validation** view
is the folder summary page, or — while nothing has been validated, or after the summary was closed —
an empty state: the folder icon, the heading, one sentence on what the view does and the "Validate
folder…" button. The tab strip belongs to the documents view and is not shown in the others. The
folder button shows what happens behind the view in front, without numbers: a small progress mark
while a folder is being validated, a small dot in the error colour after a run that found files with
errors or files that could not be read. Neither shows while the folder view itself is in front, where
the page says it all.

**Theme control.** One icon button that shows the current choice — monitor (System), sun (Light),
moon (Dark) — and opens a menu of the three. System is the default and keeps following the
operating system. A choice applies at once and is remembered.

**Language control.** One button showing the current language's flag — a globe while the language
follows the system — that opens a menu in which every entry pairs the flag with the language's
own name. Flags help recognition; the names carry the meaning, because a flag stands for a
country, not a language. A choice applies at once, without reloading anything, and is remembered.

**About.** An info button opens a panel with version, commit, library versions, runtime and
platform, and a button that copies all of it for a bug report. Links to the source code, the issue
tracker and sponsoring live here. The version is also shown at the right end of the status bar.

**Welcome.** Two tiles of equal weight — New and Open — a legend that introduces the area
colours, and the supported formats. The whole window accepts a dropped file.

**Last session.** Starting without a file brings back the tabs of the last run — same files, same
order, the same one in front, each as tree or table as it was left. A file that has moved or
cannot be read is skipped without a dialog; the status bar says once how many. A file handed over
by the system ("Open with") opens after the session and stays in front. Documents that were never
saved are not part of it, and neither is the list of recent files touched by coming back. A file
with changes that were not saved comes back as it is on disk.

**Unsaved changes.** A new document carries the "not saved" badge and a dot on its tab. A file that
was opened or saved and has changed since carries the same dot, in the warning colour, on its tab
(tooltip: "unsaved changes") and a "● " in front of its name in the window title. The mark is a
fact about the history, not about whether anything was ever typed: undoing back to what is on disk
removes it, saving removes it, and a change made after undoing past the saved state keeps it.
Closing the tab, and closing the window, ask once for every document with such changes — new or
changed — and one "no" keeps everything open. The question is the same for both ("Close without
saving?").

**New.** A page, not a dialog: selectable cards for the device specifications (the specification
number as a chip, then what kind of device, then what the template contains), vendor and product
name, order code, the identity numbers, bit rates, number of PDOs, Create. Nothing is written to disk until the user saves; the document carries a "not saved"
badge until then. The vendor name is required, because a file without it does not pass validation:
the field says so, and Create with it empty creates nothing and puts a message below the field.
The product name may stay empty; a hint below it says what the file then calls the product. The
order code may stay empty too; the new document then carries the warning about the empty
`OrderCode`. No value is made up for the user: identity numbers left empty are 0. A vendor number
that CiA's list knows names its holder below the field and fills in a vendor name nobody has typed.
Bit rates and PDO counts start with those of the chosen specification and follow it until the user
changes them. An existing EDS can be the starting point too, chosen on the page or by "New from
this device…" for the EDS in front (as it is on screen, unsaved changes included): it becomes one
more card, its identity fills the form, and a line says whose it is. There are never fewer PDOs than the specification comes with. Create and Cancel stay
at the bottom while the form scrolls, and a refused Create scrolls to the first message.

**Create DCF.** "Create DCF…" derives the configuration of one node from the EDS in front. It is
in the macOS File menu, in the search and, for the windows without a menu bar, as a
button on the device card; a DCF, an XDD and an XDC have none of them. It opens a page like New,
which covers the document and names it: node-ID (required, 1 to 127, decimal or `0x`), bit rate
(the rates the EDS declares, or all of them with a note when it declares none; 250 kbit/s where
offered, else the highest), node name, and optionally network name and network number. Messages
appear after the first attempt and then follow the typing. Under the two names a line says that
the validation warns when they are left empty. When the EDS has unsaved changes the page says that
the DCF is made from the document as shown; typed text is applied first. The result is a new tab,
`<EDS name>.dcf`, with the "not saved" badge; the EDS and its history stay as they are. Choosing a
tab, New or closing (Ctrl+W) leaves the page.

**Convert.** "Convert to XDD…" (EDS), "Convert to EDS…" (XDD), "Convert to XDC…" (DCF) or
"Convert to DCF…" (XDC) is where "Create DCF…" is: File menu, search and device card.
Nothing is asked, as nothing is changed: the result opens in a new, unsaved tab. At the top of its
overview the card "Conversion" says in one line where it came from and how many differences there
are; "Show differences" opens the list, each entry with what happened (not carried over, changed,
added), the place as the source format spells it, and the values. Selecting an entry of an object
goes to that object. The list lasts as long as the tab. "Export conversion report…" beside it, in the
File menu and in the search writes the differences as HTML, Markdown or PDF
([reports](../reports.md#conversion-reports)). "Save As" offers the counterpart format too: a dialog lists what
the new file does not carry before anything is written, and the converted file opens in a tab of its own while
the source stays as it was.

**Object tree.** Areas as groups with colour bar and count; objects as index and name; sub-objects
below their object. The index is accent-coloured and monospaced. After each validation an object
or sub-object with findings carries a small warning mark at the end of its row — in the error colour
when it has an error, else in the warning colour — with the counts as tooltip. An object counts its
own findings and those of its sub-objects, so a collapsed object still shows what is inside; an area
carries a muted mark when anything below it has findings. The mark's place is reserved on every row,
so index and name stay aligned. A finding on a sub-object the file lacks counts for its object; one
on an object the file lacks shows only in the problems panel.

**Object table.** The alternative to the tree, chosen with a two-part switch above the object
dictionary. One row per object and sub-object, with the attributes as columns; it takes the place
of the tree and the device summary, the inspector stays. A column header sorts by that column and
turns the order round on the second click; an arrow marks the sorted column. The columns have
minimum widths, and each is at least as wide as the longest word of its header in the language shown;
a header of several words wraps into two lines. At the opening size the table fits without scrolling
in every language; where the pane is narrower than the sum, it scrolls sideways, header and rows
together. Tree and table show
the same entries and share the selection, so switching never loses the place. The mark of an entry
with findings sits at the end of the name cell; the table has no column for it and does not sort by it.

**Quick fixes.** A finding with one obvious repair has a button on its card, below the plain
texts, with a wrench icon and a label that says what will be written ("Set SubNumber of 0x1018 to
3"); the context menu of its row in the problems panel has the same entry, and a row without a repair
has no menu. It applies at once, as one step of the history, selects the object and leaves the list.
There is no disabled button for findings without a repair. Which findings have one, and why the
others do not, is in [ADR 0020](../decisions/0020-quick-fixes.md).

**Several rows.** The table and the tree select several rows: Shift and Ctrl (⌘) clicks,
Shift+arrows, and Ctrl+A (⌘A). In the tree a range has only what is unfolded. The row selected last is the primary entry, which the
source pane follows. Rows that the search, the filter or a change takes out of sight leave the
selection; sorting and switching between table and tree keep it; going to an entry (go to index, a finding, a
line of the source), leaves one entry selected. While several rows are selected the inspector shows
one card instead of details and findings of an entry: the number of objects selected, the access
type as a choice box (the common value, or "Mixed"), the PDO mapping as a check box (checked,
unchecked or mixed; a click on a mixed box switches all on) and, below them, the two bits of
`ObjFlags` as check boxes of the same kind, which an ARRAY or RECORD takes too and a sub-object of a
compact object does not. The rows that can take the change are
those whose details offer the two controls, so an ARRAY or RECORD with sub-objects is skipped, and a
line says for how many of the selected rows the change applies; its sub-objects change only when
they are selected themselves. A change is one step of the history. The default value and the two limits are
set for all rows that can take them, or removed with a button each; the text is checked against the data type
of every row, and a line says for how many rows they apply. In a DCF or XDC the configured values can be multiplied and added to; the first
results show below the two boxes before the button changes them. Rename (F2), duplicate, move and
remove work on all selected rows; the form says what the first new names or addresses will be.
Commands that need one entry (add sub-object, expand) are off while several rows are selected; copying index and sub-index copies the
addresses of all selected rows, one on each line; Ctrl+C (⌘C) copies them and the objects. The other copy commands stay with one entry.

**Raw view.** "Source" in the view bar (also in the macOS View menu and the search) shows the file's text. Beside the tree it takes the place of the file overview,
which says the same thing in cards; beside the table it has a pane of its own to the right, with a
splitter to size it. It is read-only: one row for each line, line numbers in a gutter, the monospaced face;
long lines scroll sideways, and the gutter scrolls with them. It is off for each document that
opens and is not kept between sessions. The selected object's section (in an EDS or DCF its header
line to its last entry, in an XDD or XDC its element with the sub-objects) is marked and brought into sight, and a click on a line selects the object
or sub-object that owns it, in the tree or the table; a line that belongs to no object (`[FileInfo]`,
comments) only becomes the chosen line and leaves the selection alone. Findings of the raw-text
validator that name a line carry an error or warning mark in the gutter, with the rule code and
message as tooltip; the same findings are listed in the problems panel, and choosing one there
marks its line here. An XDD or XDC has no raw-text validator; there the gutter marks the line of every
finding that has one: the attribute or element with the value or, when the file has none, the element it
belongs in. A new document, and an EDS or DCF with unsaved changes, show what saving would
write, labelled as a preview, and the file's text once it is saved.

**PDOs.** "PDOs" in the view bar shows what the PDOs of the file carry. The tree
stays beside it, since the objects to map are there. The PDOs are cards, the received ones first,
then the sent ones: name, the index of the communication and of the mapping parameter (each selects
the parameter), how many of the 64 bits are used, COB-ID, transmission type, inhibit time and event
timer as the file writes them, with the meaning below ("event-driven", "10 ms", the plain identifier).
In a DCF the configured value counts. The frame is drawn to scale under a ruler of its bytes: one
block for each mapped object, with the colour of its area, and an outlined stretch for the free bits.
What is mapped beyond 64 bits is drawn as well, with an outline in the error colour, and the ruler
goes on. The rows below name each entry in words, because a block of one bit has no room for them;
an entry that sub-index 0 does not count is listed there and has no block. A click on a block or a
row selects the entry of the mapping parameter, and the selected entry is marked in both. A PDO that
is switched off (bit 31) carries a chip; a mapping that is off, multiplexed or missing says so in
place of the frame. An entry or parameter with a finding carries the same mark as in the tree; the
finding itself is in the problems panel. An object that several PDOs of one direction map says where
else, in muted text, because drives do that on purpose; twice in the same PDO is in the warning
colour. The first is no finding. The second is also the warning PDO005 of the validation, at every
entry after the first.

An object is mapped by dragging it from the tree or table onto a PDO; dropped on an entry, it goes
before that one. Only an object that some PDO can take starts a drag, and only the PDOs that can take
it light up. The same works without dragging: the object that is selected has a button on every PDO
that can take it. A line at the top of the view says both, as long as the document can be edited.
Where only room or a free entry is missing, a line says so instead; a PDO of the
other direction says nothing. The selected entry has three buttons: towards the start, towards the
end, out of the PDO. The context menu of a block or row has the same, and Del or ⌫ takes out the
entry that has the focus; the focus then goes to the entry that moved up. The entries always follow one another, and every change is one step of the
history. In an EDS the default values change, in a DCF the configured ones. When all
entries of the mapping parameter are in use, or it has none, and bits are still free, mapping gives
it one more, in the same step; the button says so. In a DCF that entry maps nothing by default. An
entry that is taken out of an EDS leaves the mapping parameter too: those behind it move up, and the
last sub-object goes. A DCF keeps its sub-objects, since the device has them, and sets the freed one
to 0. A
`HighLimit` of sub-index 0 is kept, also where the parameter has more entries than it allows, and a mapping that a DCF finds read-only stays as it is.

The button above the cards writes the mapping as tables ([reports](../reports.md#pdo-tables)).

**PDO simulator.** "Simulate" on a PDO, or "Simulate PDO" in the search, puts the simulator in
the place of the cards; "All PDOs" leads back, and the focus with it. Only a PDO whose mapping can be
read and fits a frame has the button. The text box for the frame has the focus and its text is
selected, so a frame can be pasted at once: bytes, or a line of a trace of candump, PCAN or Vector. A
CAN-ID in that line chooses the PDO; the line below says which one, and for which node-ID in an EDS.
Below stand the objects with a text box for the value, the bits in hexadecimal, the data type and the
place. Typing a value changes the frame, and the other way round; what cannot be read is refused below
the box, and the last frame stays. Where the file scales the object, a second box behind "=" has
the engineering value with its unit, and can be typed in as well; the tooltip has the formula, or
the objects of the device profile it comes from, and a line below says when the number was rounded
([ADR 0044](../decisions/0044-scaling-and-units-in-the-simulator.md)).
A unit without a scaling stands behind the raw value. A second card sets another version of the file beside it, an open
one or one from disk: its value stands behind the two arrows, in the warning colour where it is
another one. "Find counterexample" puts in a frame that both read differently. When there is none, the card says that every
frame reads the same and the button is off. The third card keeps frames as test cases. They run by themselves
after every change, and one that fails names the object, the expected and the read value
([ADR 0037](../decisions/0037-pdo-simulator.md)).

**SRDOs.** A device with SRDOs (0x1301 to 0x1340, 0x1381 to 0x13C0) has a view for them behind "PDOs";
others are not offered it. The first line says that the view checks the file and is no assessment of
functional safety. Each SRDO is a card. Two frames share one scale of bytes, the plain data above the
inverted data, so that the two halves of a pair stand in the same place and a wrong length is seen at
once. Selecting an entry frames its counterpart too. What does not fit stands above in sentences that
name the pair, and signatures of SRDOs that the file does not describe are named above the cards. The
last line compares the signature stored in 0x13FF with the calculated one. Two buttons at the top lead to
the comparison, with "Safety-relevant only" switched on, and to the export. The selected object is
offered to every SRDO that can take it, with its inverted counterpart; it can be dropped there too. A
pair is removed as a whole, with its button, the context menu, Del or ⌫, and moves up or down within its
SRDO with two small buttons one above the other or the context menu. A signature that was right
follows each change; beside one that was not, a button writes the calculated one ([ADR
0040](../decisions/0040-srdo-view.md), [ADR 0041](../decisions/0041-editing-srdos.md)).

**CAN-IDs.** The view lists every identifier the device uses, by identifier: service and direction, the
object that sets it, the text in the file, and in words whether it is active, switched off, unresolved, too
long or in conflict. Above the list a map has one cell for each 128 standard identifiers and one for each
extended identifier in use; a cell narrows the list, as the format and the text do. A click on a row selects
its object ([ADR 0052](../decisions/0052-device-analysis.md)).

**Target systems.** The view says what is known about importing the file into the chosen system: the findings
one after the other, each with a button to its object, and the references. "Compatibility matrix" compares all
systems ([ADR 0049](../decisions/0049-target-matrix-and-reports.md)).

**Profile objects.** "Profile" in the view bar shows which objects the device profile requires and allows. The objects stand in three groups, missing, required and optional, the last
one folded, because a profile can allow several hundred. A click on an object that is there selects
it. A missing or optional object can be added: from a template of the application where one has it,
else through the form for a new object with the index filled in; one button adds all missing objects
that a template has, as one step of the history. A file of a profile without rules, and an XDD
or XDC with a text the rules cannot read, gets a sentence that says why there is no list
([ADR 0028](../decisions/0028-profile-objects-from-the-validation-rules.md)).

**Node-IDs.** The view shows the `$NODEID` formulas of the file, evaluated for every node-ID
from 1 to 127: the formula, its results for node 1 and node 127, and in words what goes wrong for
which node-IDs. Formulas with a problem come first, and a click selects the object. In a DCF, a formula
without a result for its node-ID is also a warning below the node-ID in the device card, with a button
that opens this view ([ADR 0034](../decisions/0034-node-id-formulas-for-every-node.md)).

**List filter.** The box above the object list narrows tree and table to the entries whose name or index
contains what was typed. It reads an address as the search does (`1018`, `0x1018`,
`1018h`, `0x1018:01`, `1018:1`), so what "Copy as" puts on the clipboard can be pasted back: an
index shows the object with its sub-objects, an `index:sub-index` that sub-object alone, its object
opened in the tree. While nothing matches, the view says so, in the table below the column headers.

**Filter.** One button beside the switch opens the choices: access type, object type, area,
PDO-mappable, configured value. Only values the file contains are offered. Choices within a group
widen each other, groups narrow each other, and the filter applies to tree and table alike. "Only
entries with findings" is offered while the validation has left findings on entries (and stays
offered while it is chosen, so it can be taken back); an object passes when it or one of its
sub-objects has a finding. The button shows how many choices are active; one command takes them all back.

**Details.** The selected object leads with index and name, then chips for object type, data
type, access and PDO mapping, then only the values the object actually states. Rows without
content are not shown. Below them a "Findings" section lists the findings of the selected object —
its own and its sub-objects' — or sub-object, whatever the problems panel's filter shows: severity
dot, rule code, the sub-index for a finding on a sub-object, the line, and the message. Choosing one
opens its finding card and goes to its line like a choice in the panel; it stays chosen when the
panel's filter hides it, until the next validation. The section is absent for an entry without findings.

**Configured values.** Under the configured value of a DCF, an entry with limits says what they
leave to it ("Allowed by the limits: -1000 … 1000"); an end without a limit is the data type's. The
row "value range" above stays the data type's. A value outside that range is taken: the line turns into
a warning ("Outside the limits: …", in the warning colour with the finding icon), and the finding
VAL004 says the same in the list of findings. Text the data type does not allow is still refused. A
value on a `ro` or `const` entry gets a quiet hint under it.

**Values in context.** A default value, limit or configured value that is an integer is shown as
the file writes it, with the other notation beside it in muted type: `0x1F` also as `31`, `31`
also as `0x1F`, a negative number as its bit pattern when the data type gives the width. A
`$NODEID` expression is resolved, in hexadecimal and decimal, when the document is a DCF with a
node-ID; in an EDS it stays as written and no number is invented. Values of other types (REAL,
strings, DOMAIN) are shown as written only. Below the chips, the data type adds its bit length
and, for BOOLEAN, INTEGER and UNSIGNED types, the range of values (`0 … 65535`); REAL types show
the bit length only, strings and DOMAIN neither.

**Editing.** The details panel is where values are changed. What a format cannot keep is shown
without a pencil, choice box or check box (ADR 0015). Every attribute that can
be edited shows its value as text with a small pencil at the end of the row. The pencil, Enter on
the row and a double click open a text box in the row's place, with all text selected; F2 anywhere
in the document opens the text box of the selected object's default value (its name where it has
none). Enter applies and closes it, Esc closes it and drops the text, leaving the text box applies
what is valid and keeps what is not, with its message; choosing another object applies what is
valid and drops what is not. Saving, closing the tab
and closing the window apply an open text box first, so typed text is never left out of the file
or lost without a question; invalid text stops the save. Text the data type does not allow does not close the text box:
a message in the error colour appears under it ("The value does not fit the data type. Allowed:
0 … 65535."), and Enter tries again. An unchanged text makes no history entry. What the user typed
is stored as typed, only trimmed — `0x10` stays `0x10`, never `16`; an empty text removes an
optional value, and the name cannot be emptied. The attributes are the name, the default value, the
low and high limit and, in a DCF, the configured value; the access type is a choice box (`ro`, `wo`,
`rw`, `rwr`, `rww`, `const`) and the PDO mapping a check box, both applying at once. Below them,
under the key `ObjFlags`, two check boxes say what CiA 306 defines for its bits ("Refuse write on
download", "Refuse read on scan"); other bits a file sets stay as they are, and the whole value then
stands beside the key. `ObjectLinks` is a row with the indices of the linked objects. Where a device has
SRDOs, or the file has the keys, there are a check box for `SRDOMapping` and a row for `InvertedSRAD`,
which takes an address (`0x6121:01`) as well as the number of the file. A DCF has a `Denotation` and a
`ParamRefd` row below the name, and a DOMAIN object of a DCF the
rows `UploadFile` and `DownloadFile` below the configured value; the labels are the keys, and an
empty text removes the entry. An object that has sub-objects has a name, `ObjFlags` and, in a DCF,
`Denotation` to edit. After each change, undo and redo the tree, the table, the
details, the findings and the tab are updated, and undo and redo select the object the change was
made on. The source pane follows every change: while there are unsaved changes it shows what saving
would write, labelled as a preview like the text of a new document, and the file again after a save
or an undo back to the saved state. The rules and the reasons are in
[ADR 0016](../decisions/0016-edit-history.md) and
[ADR 0018](../decisions/0018-findings-follow-unsaved-changes.md).

**Adding and removing.** In a document that can be edited, a "+" button in the header of the object
dictionary adds an object, and the context menu of a row in the tree or table adds a sub-object to
an ARRAY, RECORD or DEFSTRUCT, and duplicates, moves or removes the object or sub-object. The same commands are
in the search and in the macOS Edit menu. What a command needs is asked for in a form at
the top of the object dictionary, not in a dialog: index, name, object type and, for a VAR, data type; name and data type for a sub-object
(fixed for an ARRAY that has sub-index 1, whose elements share its type); the new index for a
duplicate. Enter confirms, Esc closes it; input that cannot be used stays, with a message in the
error colour. Once input has been refused, the message follows what is typed: it changes while the
input is still unusable and goes when it is corrected. A text box that is open elsewhere is applied first, and invalid text stops the
action. Opening a text box or undoing closes the form. A new VAR is `rw` and not PDO-mappable, a
new ARRAY, RECORD or DEFSTRUCT has sub-index 0 only, and a new sub-object takes the lowest free sub-index.
For a member of a DEFSTRUCT the data type is the one it has in the structure: the list has the DEFTYPE
objects of the file too, and the details show it as "Member data type" with a pencil.
The "+" form also takes `index:sub-index` (both hexadecimal, `0x1018:05`), which adds that
sub-object to the ARRAY, RECORD or DEFSTRUCT at the index: the object type choice is hidden while the index box
holds a colon, and the data type of an ARRAY's elements is shown and cannot be changed. While the
index names such an object, the form is titled "Add sub-object to 0x1018", and a line below the box
says in words what will be added ("Sub-object 0x1018:12 (sub-index 18 decimal) of Identity object"),
so that the hexadecimal reading is visible before anything happens.
The new entry is selected, also when a search or filter had to be cleared for it. Removing asks
nothing, because Undo brings it back; it selects the neighbour: the next sub-object, else the one
before, else the object; for an object the next one as the tree or table shows them, else the one
before. Sub-index 0 cannot be removed on its own, and the sub-objects of an object stored with
`CompactSubObj` can be neither added nor removed until the object is expanded: "Expand into single
sub-objects" (context menu of the object or of one of its sub-objects, Edit menu, search)
is one step of the history, and a note in the details says beforehand that the file then has one
section per sub-object ([ADR 0017](../decisions/0017-object-lists-and-structure-changes.md)).

The file card of the overview works the same way for `[FileInfo]`: description, created by,
modified by, version and revision (a number from 0 to 255) and, in a DCF, the EDS it is based on
have the pencil, and are shown even when empty so that they can be filled in. Below the file name
the card names the encoding the file was read with, which is the one it is saved in: `UTF-8`,
`UTF-8 with byte-order mark`, or `Windows-1252 (assumed: …)` for an EDS or DCF that is not UTF-8
and names no encoding. File name, EDS
version and the dates are text: saving maintains them. The dates are shown the way the chosen
language writes a date and a time (`20.12.2026 15:06` in German); the file keeps the format of
CiA 306 (`12-20-2026`, `03:06PM`), and a date that is not in that format is shown as it is. One text box is open at a time, in the card
or in the details; when a save or a close meets invalid text in the card while the table or the
source covers it, the overview comes back to show the message.

`[DeviceInfo]` is edited the same way. In the device card the product name, vendor name, revision
number and order code have the pencil; in an XDD or XDC the revision number has none when its firmware
version is a text. In the device details so have the vendor and product number
(decimal or `0x` hexadecimal) and `Granularity` (0 to 64), `DynamicChannelsSupported`, `NrOfRXPDO`
and `NrOfTXPDO` (decimal); the message under the box names the range, and `$NODEID` and leading
zeros are refused. `SimpleBootUpMaster`, `SimpleBootUpSlave`, `GroupMessaging` and `LSS_Supported`
are check boxes and the bit rates toggle buttons, one for each rate EDS and DCF have a key for
(10 to 1000 kbit/s, without 100 and automatic detection); both apply at once.

Below the vendor number stands who holds it ("Registered to"), from the list of CANopen vendor-IDs
that CAN in Automation publishes. When the vendor name in the file shares nothing with that
company, the row says so; it is a note, not a finding. A number the list lacks has no such row.
The list ships inside the application (the About dialog names its source and the day of the
copy) and is never fetched at run time.

**The node of a DCF.** `[DeviceComissioning]` is edited in the overview too, in a DCF or XDC
(opened, or new from "Create DCF…"). The device card has node-ID
(1 to 127, decimal or `0x`), bit rate and node name. The bit rate is chosen from a list: the rates
the DCF's `[DeviceInfo]` marks as supported (all of CiA 306 when it marks none), and always the
rate the node has, supported or not, so that opening the list changes nothing. A card of its own,
"Commissioning" `[DeviceComissioning]`, has network name and network number, a check box for
`CANopenManager`, `LSS_SerialNumber` (shown as hexadecimal, decimal or `0x` typed; emptying it
removes the key; read-only in an XDC, which has no place for it), and `NodeRefd` and `NetRefd`
read-only when set. The rules and messages are those of the "Create DCF" page; a text left as it
was is never refused. Each change is one undo step. A new node-ID is used at once wherever
`$NODEID` is evaluated (notations, ranges, mapping names), and the configured values that were
computed from it follow in the same step
([addendum of ADR 0021](../decisions/0021-dcf-derived-as-a-new-document.md)); the status line
says how many.

**Copy as.** A right click on an object in the tree or the table, and a copy button in the detail
header, offer: the index (`0x1018`), index and sub-index (`0x1018:01`; for an object without a
sub-index, the index), one CSV row and one Markdown table row. Both rows carry the columns of the
object table in its order, without a header line; CSV is quoted as RFC 4180 requires and `|` is
escaped in Markdown.

**Copy and paste objects.** Ctrl+C (⌘C) in the tree or the table copies the selected objects, and their
addresses as text for other programs; a sub-object stands for its object. Ctrl+V (⌘V) puts them into the
document in front at their own indexes. If one is in use, a form at the top of the object dictionary asks
for the index of the first object and suggests a free one; the others keep their distance. Both are in the
context menu, the search and the macOS Edit menu too
([ADR 0047](../decisions/0047-copied-objects-and-replaced-texts.md)).

**Search and replace.** Ctrl+H (⌥⌘F) opens a page in the place of the document: search text, replacement,
where to search (names and values, or one of them), case, whole text only, regular expression (`$1` in the replacement is
what the first pair of brackets found; a pattern that cannot be used is named in the error colour) and, with several rows selected,
only those rows. The list shows each change with a tick, old and new text; one that would not be valid
is greyed with the reason. "Replace" makes the ticked changes as one step of the history.

**File overview.** The first view shows the device card, then the identity
as `[DeviceInfo]` and object 0x1018 state it, with a choice for each contradiction
([ADR 0053](../decisions/0053-identity-sync.md)), then one card per section the file contains: file data, device details (numbers, supported bit
rates as chips, boot-up and PDO capabilities), dummy usage, comments, supported modules, dynamic
channels, tools, and any section the library does not interpret, as its raw `key = value` lines.
A section the file lacks, or that has nothing to show, has no card, and a row without a value is
not shown. Headings are translated; keywords of the file format (`Granularity`, `Dummy0001`) are
shown as written, in the monospaced face. Values can be selected and copied.

**Validation.** The problems panel is always visible below the document. A chevron in its header
folds it down to that header, for a small screen: the summary, the chips and the buttons stay, the
toolbar and the list go. The choice applies to every document and is remembered. A one-line summary
("n errors, m warnings") is followed by a toolbar: an Errors and a Warnings toggle (both on), a text
box that narrows the list by rule code, location or message, ignoring case, and a choice of
grouping — none, severity, rule or object. While a filter is active the summary says how many
findings are shown of how many there are. One list holds the findings of the model validation and
those of the raw-text validator (EDS and DCF); where both report the same rule at the same object,
the one with the line is kept. The raw-text validator also checks the device profile the file declares
(where EdsDcfNet has rules for it) and lists what the reader tolerated in the file's text (a node-ID it replaced, a
duplicate key it ignored); both are options, on by default, offered in a flyout behind the options
button at the right of the panel's header and in the search, and stored with the settings.
The header names the profile the file declares in a small chip ("CiA 401") while profile checking is
on; for a profile EdsDcfNet has no rules for (CiA 410, say) the chip is muted and its tooltip says so. So it
is for an XDD or XDC with a text the rules cannot read (a name with a line break). The profile findings of
these formats lead to the object and to its line, as the other findings of an XDD or XDC do. A
change of an option validates the open documents again. Each row shows a severity mark, the rule code in the monospaced face
(when the rule has one), the location — the object's address such as `0x1018:01`, else the path or
`[Section] key` — the line number when there is one, and the message. Without grouping the list is
flat, errors first, then by location; a group has a header with its name and count, and the
panel stays a plain virtualized list (no data grid, [ADR 0008](../decisions/0008-problems-panel-one-list.md)).
Choosing a finding, by click or with F8 / Shift+F8, selects its object in the tree or the table; when
the source is shown it also marks the finding's line there, also for a finding that belongs to no
object. F8 and Shift+F8 step through the findings that are shown, in the order shown, skipping
headers, and wrap around at the ends. What CiA 306 makes mandatory is checked too: the objects
1000h, 1001h and 1018h, a name for every object and sub-object, a data type for every VAR, the file,
vendor and product name, and for a DCF its node-ID and bit rate.

**Unsaved changes in the panel.** The findings and their line numbers belong to the text a save
would write, so a change that makes the file invalid shows before it is saved. A finding that was
not there at the last open or save carries a chip "New" in the list (tooltip "since the last save")
and on its card (the chip with that text beside it), and the summary ends with "new since the last
save: n". The count includes findings the filter hides. When the changes cannot be written (the
library refuses the text, or the file's character set cannot hold a character), a notice in the
warning colour at the top of the panel says why; without a text to show, the source pane keeps the
last one and says so. Save stays available: there is no question and no block
([ADR 0018](../decisions/0018-findings-follow-unsaved-changes.md)).

**Report export.** A button at the right of the panel's header, next to the options button, the
command "Export report…" in the search and in the macOS File menu write the findings of
the document in front to a file. A save dialog offers HTML (`.html`), Markdown (`.md`), PDF (`.pdf`), SARIF
(`.sarif`) and JSON (`.json`); the extension of the chosen file decides the format, and a file
without one of these extensions is refused with a message in the status line. The report holds
**all** findings of the document, not only those the panel's filter shows, and says which checks ran
(model validation, text validation, device profile, reader diagnostics) and which profile the file
declares; the button's tooltip says so too. A document without findings gets a report that says
so. Success and failure are reported in the status line like those of other commands; a failure
to write never ends the application. The target can never be a device description that is open:
the application writes reports, not device descriptions, and says so when the chosen file is one
of the open documents. The report's text is English and is not translated, whatever the language
of the interface: it is an artefact for pipelines and bug trackers, and the library's messages are
English anyway; only the dialog and the status line are localized. HTML is one file with inline
style, no script and nothing loaded from elsewhere; it follows the reader's light or dark
preference and prints black on white. Files are UTF-8 without a byte order mark, with `\n` line
endings. The formats are described in [reports.md](../reports.md) and the decision in
[ADR 0009](../decisions/0009-reports-as-plain-model-and-four-writers.md).

**Finding card.** Choosing a finding also opens a card above the object's details in the inspector.
On top it speaks plainly, in the studio's own words for the rule: a prominent title saying what is
wrong, an explanation, and under the small label "What to do" the advice
([ADR 0014](../decisions/0014-plain-language-rule-texts.md)). Below the buttons a "Details" area,
closed at first, holds the technical facts: the rule code in the monospaced face with the
catalogue's title, the library's raw message, the requirement (the clause of CiA 306 / 311 / 301
the rule comes from, when the catalogue names one), where the finding comes from — the model, the
file's text, the reader, or the device profile with its number — the location with the line, and the
value the raw text quotes. The buttons stay visible outside the details: one shows the finding in
the source (it turns the source on and brings the line into sight; it is absent for a finding
without a line), another copies the finding as text (plain title, explanation
and advice first, then code, location, line, message and reference), and a link opens the rule's
help page when the rule has one. A finding the studio has no text for — a code it does not know, or
a finding of the model without a code — looks as it did before: the catalogue's title, if any, and
the raw message on top, and the details open so that nothing is hidden. The card closes with its
close button, when the findings are validated again, or when an entry is chosen that the finding is
not about; a finding about a whole object stays above its sub-objects. The plain texts exist in all
eight languages, and for some rules there is one per cause. The catalogue's titles and references stay
EdsDcfNet's English text
([ADR 0004](../decisions/0004-localization.md)); hovering a rule code in the problems panel shows
the plain title (the catalogue's title without one), and a group by rule names the rule after its
code.

**Search.** One field in the command bar finds objects and functions; a click on it or Ctrl/⌘ K unfolds it
into a card at the top of the window, over a dimmed backdrop: the text box and the results below it. It is
there without a file as well. It is what the code calls the search
([ADR 0056](../decisions/0056-one-search.md)).

- **Objects.** Typing an index (`1018`, `0x1018`, `1018h`, `1018:1`, `0x1018:01`) or part of a name lists the
  matching objects and sub-objects of the document in front — an exact index first, then indices that start
  with the input, then names — up to 50 of them. Running one selects it in the tree or the table, whichever
  shows, and brings it into sight. An object the list filter or the choices of the filter button hide is
  shown by clearing whichever of the two hides it; one that is shown costs the user neither.
- **Functions.** A function is found by its title, by the place where it is ("Export") and by other words for
  it ("Excel", "delete"). Each word of the input has to match, in any order. The place stands beside the
  title, and so does the shortcut where there is one. Listed are the file commands, Undo and Redo (named
  after the change), the commands for the structure and the selected object, the exports, the views of the
  rail and of the view bar, tree and table, zoom, the validation options, the themes, and one entry per
  recent file.
- **Order.** An index lists the objects first. Any other input lists the functions whose title has it, then
  the objects, then the functions found by another word, and last those that cannot run now: muted, with the
  reason in the place of the place ("Select an object first"). Running one of these does nothing.
- With no input the functions that can run are listed. Esc, a click on the backdrop or running a result
  closes the search, and the focus returns to where it was. It is an overlay in the window, not a window of
  its own.

**Folder summary.** "Validate folder…" validates every device description in a folder and shows
one summary. It is offered on the empty
state of its view, beside the name of the folder once there is a summary, in the search and in the Go menu;
it needs no open document. A folder dialog asks for the folder;
the scan covers `.eds`, `.dcf`, `.xdd` and `.xdc` (any case) in the folder and all subfolders, in
ordinal order of the relative paths. The result is the **folder validation view** of the activity
rail: choosing "Validate folder…" brings it in front, and it replaces the summary of an earlier run
— only one exists at a time. It has no tab. It stays when the documents are in front, so a file
opened from a row (which brings the documents in front with that file) does not cost the user the
summary; Ctrl/⌘ 2 or the rail brings it back. It ends with its close button or Ctrl/⌘ W while it
is in front, which also stops a run that is still going; the view then stays in front and shows its
empty state, and Ctrl/⌘ W there does nothing. The files are
read and checked exactly the way an opened document is — the same findings, with the same options
(profile check, reader diagnostics) — but never opened as tabs. From top to bottom the page shows:

- a **header** with the folder's name and path and the buttons Validate again, Export report… and
  Close;
- **totals** as seven small cards: files, files with errors, files with warnings only, clean files,
  unreadable files, errors, warnings — numbers in the monospaced face, coloured only through the
  semantic error, warning and success brushes;
- a **progress line**: a progress bar and a sentence ("Validating: 12 of 480") with a Cancel button
  while the run goes, the sentence alone afterwards ("Done. Files checked: 480", or "Cancelled: 12
  of 480 files checked"); the scan runs off the UI thread, the page fills as files are done;
  cancelling keeps the rows found so far;
- the **devices in the same network**, when at least two configurations belong together: how many were
  compared, and each node-ID or CAN-ID that several use, with a button for each of the first 20 files
  ([ADR 0045](../decisions/0045-devices-of-a-folder-as-a-network.md)). A conflict also leaves the error dot
  at the rail;
- a **filter**, "Only files with findings", and a note "Skipped folders: n" when folders were not
  entered (links to folders are never followed, so a link cannot make a scan endless; folders the
  user may not read are skipped and counted);
- the **table**, one row per file: path relative to the folder, format, the device profile the file
  declares with "checked" / "not checked",
  errors, warnings, state (Clean, Warnings, Errors, Unreadable) and a button that opens the file. A
  file that cannot be read (malformed, I/O error) is a row of its own, state Unreadable, with the
  reason under its path. Double click, Enter or the button opens the file as a normal tab.

The table is a plain virtualized list ([ADR 0006](../decisions/0006-object-table-without-a-data-grid.md))
and copes with thousands of files. "Export report…" writes one file for the whole folder in the four
formats of [reports.md](../reports.md#folder-reports); the target can be neither an open document
nor one of the scanned device files. Status line: "Validating folder x…", then the files, errors
and warnings, or that the run was cancelled. The decision behind the view and its rail is
[ADR 0011](../decisions/0011-one-active-view.md).

**Comparison.** The third view of the rail (Ctrl/⌘ 3, palette, macOS View menu) answers what differs
between two files. Its header holds the two sides, left and right: a list of the open documents, a
button that chooses a file without opening it, and between them a button that swaps the sides. On
first entry the document in front is on the right and, when exactly one other is open, that one on
the left. Below stand three switches — Values, Structure, Descriptive text —, a fourth one, "Safety-relevant
only", when one of the files has objects of CANopen Safety, the sums of what shows,
and, for files of different formats, a sentence on what is left out. The list has one row for each
object, sub-object or section that differs: its state in words and colour (Only left, Only right,
Changed), its address and name, and under the name one line for each attribute with the left and the
right value; a dash stands for a value that is not there. Double click, Enter or the row's button
shows the object in its document. Coming back to the view compares again and keeps the user's place
when nothing changed. Ctrl/⌘ W clears the sides and closes no document
([ADR 0023](../decisions/0023-comparison-by-meaning.md)). A row has an arrow for each side that
can be changed: it takes over what the row shows, as an unsaved change of that document, which a dot
beside its name marks. The arrows beside the sums do so for all rows that show, or for the chosen
ones when several are chosen, as one change. Undo and Redo appear in the toolbar once something was taken over
([ADR 0024](../decisions/0024-differences-taken-over-and-checked.md)). A fourth switch,
Compatibility, is off at first. It rates each row for the case that the right file replaces the left
one: Breaking in the error colour, To review in the warning colour, Extension in the success colour,
Editorial muted, always with the word. The most severe rows come first, each attribute has the
reason and who is affected below its values, and a line above the list gives the verdict and the
sums, which the filter does not change ([ADR 0038](../decisions/0038-compatibility-rates-the-comparison.md)).
Below it, cards say what the rating is for: any use of the device, and each DCF or XDC of a machine
that was added, with its own verdict. Choosing a card rates the rows for it; a configuration of
another device says so ([ADR 0042](../decisions/0042-compatibility-for-machines.md)).

**Migration.** The fourth view of the rail (Ctrl/⌘ 4, palette, "Migrate configuration to another version…")
answers what becomes of a configuration in another version of its device. Its header holds the three
files, each a list of the open documents of the right format and a button that chooses a file, and
below them the file with the rules. A DCF goes with EDS files and an XDC with
XDD files. The old one is found by itself when it lies beside the configuration. Five
switches carry the numbers: to decide, lost, new, by rule, taken over; the last is off at first,
because those are the many that need no attention. A row has the outcome in words and colour, address
and name with the reason below, the old and the new value; a question mark stands for an open
decision. The panel at the right acts on the chosen rows: keep the old value, take the new default, or,
for one row, type another value, which is checked against the data type. Below it is the form for a rule
about the chosen parameter; applying it writes the rules file and analyses again, and decisions stay
where the question is the same. "Create new file" is available when nothing is open; the new
configuration comes to the front as an unsaved document. Ctrl/⌘ W clears the files and closes no document
([ADR 0039](../decisions/0039-dcf-migration.md)).

"Add several configurations…" puts a list between the header and the switches: file, node-ID and state,
which is the number of open decisions, ready, the name of the new file, or why it cannot be migrated. The
chosen row is the configuration that shows below. Above the list are the sums and what acts on all: create
all that are ready, use the decisions of the shown one for the same questions of the others, export the
overview, close the list. The list takes a share of the window's height and scrolls, so that the parameters keep
theirs ([ADR 0043](../decisions/0043-migration-of-several-configurations.md)).

**Status bar.** What just happened, in a sentence; at the right the version and the zoom ("100 %"),
which is a button: a click shows the actual size again.

**Zoom.** The whole interface — text, icons, spacing, hit areas, popups and dialogs — can be shown
from 50 % to 200 % in steps of 10; the choice is remembered. It changes the layout, so a large zoom
behaves like a smaller window. Where less than 800 × 470 units are left above the status line, that
part scrolls; the status line and the search stay in sight. The window's frame and minimum
size and the macOS menu are not scaled
([ADR 0025](../decisions/0025-zoom-of-the-whole-interface.md)).

## Keyboard

| Action | Windows, Linux | macOS |
| --- | --- | --- |
| New | Ctrl+N | ⌘N |
| Open | Ctrl+O | ⌘O |
| Save | Ctrl+S | ⌘S |
| Save As | Ctrl+Shift+S | ⇧⌘S |
| Undo the last change | Ctrl+Z | ⌘Z |
| Redo | Ctrl+Y or Ctrl+Shift+Z | ⇧⌘Z |
| Edit the selected object (default value, else name); rename several | F2 | F2 |
| Take the focused entry out of its PDO (PDO view) | Del or ⌫ | ⌫ or Del |
| Remove the selected object or sub-object (tree or table focused) | Del | ⌘⌫ (or Del) |
| Select several rows (tree or table focused): extend, add, all | Shift+arrows or click, Ctrl+click, Ctrl+A | ⇧arrows or click, ⌘click, ⌘A |
| Copy the selected objects and their addresses (tree or table focused) | Ctrl+C | ⌘C |
| Paste copied objects (tree or table focused) | Ctrl+V | ⌘V |
| Add the missing object, or open the optional ones (profile view) | Enter | Enter |
| Close the document in front | Ctrl+W | ⌘W |
| Search objects and functions, go to index | Ctrl+K | ⌘K |
| Zoom in | Ctrl+Plus (also Ctrl+= and the number pad) | ⌘+ |
| Zoom out | Ctrl+Minus (also the number pad) | ⌘− |
| Actual size (100 %) | Ctrl+0 (also the number pad) | ⌘0 |
| Filter the object list: focus the box and select its text | Ctrl+F | ⌘F |
| Search and replace | Ctrl+H | ⌥⌘F |
| Documents (activity rail) | Ctrl+1 | ⌘1 |
| Folder validation (activity rail) | Ctrl+2 | ⌘2 |
| Compare (activity rail) | Ctrl+3 | ⌘3 |
| Migration (activity rail) | Ctrl+4 | ⌘4 |
| Take the chosen differences over to the left or right (comparison) | Alt+←, Alt+→ | ⌥←, ⌥→ |
| Next finding | F8 | F8 |
| Previous finding | Shift+F8 | Shift+F8 |
| Open the user manual | F1 | F1 |

While a text box has the keyboard focus — the edit box, the list filter, the search — Undo and Redo
belong to that text box and the document's history is left alone, so typing is never undone by
accident. Enter and Esc in the edit box are listed under Editing above. Removing by key works only
while the tree or the table has the focus and no typed text is waiting to be applied; on macOS the
menu entry has no key equivalent, so that ⌘⌫ keeps its meaning in text boxes.

The same actions are also in the menu bar on macOS and behind the menu button elsewhere, as **File** (New, New from this device, Open, Open Recent, Save,
Save As, Compare with another file, Create DCF, Migrate configuration, Convert, an Export submenu, Close), **Edit** (Undo, Redo — their titles name the change —
Edit Value, Add object, Add sub-object, Insert objects, Save object group, Duplicate, Move, Expand,
Remove), **View** (Documents, Folder validation, Compare, Migration, Tree, Table, the views of the view bar, Search objects and functions,
Filter the object list, Zoom in, Zoom out, Actual size, Theme, Language),
**Go** (Next and Previous issue, Validate, Validate folder…) and **Help** (Manual, About). The entries run the commands of the main window, so they are enabled exactly when the
command can run, and they carry the shortcuts above as key equivalents; the window registers no
key bindings of its own there, or every shortcut would run twice. Windows and Linux have no menu
bar: the menu button opens the same entries, and the window keeps its key bindings.

Inside the search: Up and Down move the highlight, Enter runs the result, Esc closes it;
the Tab key stays inside while it is open.

## Checklist for a UI change

- [ ] Looked at in light **and** dark theme
- [ ] Looked at in English, in German (long words) and in Japanese (CJK)
- [ ] No colour values in the view; semantic brushes only
- [ ] No text in the view; resource keys in all eight languages
- [ ] Reachable and operable by keyboard; icon-only buttons have a tooltip
- [ ] A new screen is in `AccessibilityScenes`; a new kind of row says itself in `ToString()`, and what appears
      without the focus moving there is a live region
- [ ] Language and theme can be switched while it is on screen without losing state
- [ ] A view test covers the behaviour that matters

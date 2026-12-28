# ADR 0047 — Copied objects are EDS or DCF text, and a replacement is previewed

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-26 |
| Quality goals | Q1 Usability, Q2 Correctness |
| See also | [ADR 0017](0017-object-lists-and-structure-changes.md), [ADR 0019](0019-selected-rows-and-primary-entry.md), [ADR 0027](0027-object-groups-are-eds-files.md) |

## Context

Objects could be taken from one device to another only through a file: an object group, or "Insert objects"
with the other device. Copy put addresses or table rows on the clipboard, which nothing could paste. A word
in many names, or a value in many objects, had to be changed one object at a time.

## Decision

**Copy and paste**

1. Ctrl+C in the tree or the table puts **two things** on the clipboard: the addresses as text, as before, for
   any other program, and the objects in a format of the application's own, `edsdcf-studio-objects`.
2. The format holds a line that says `EDS` or `DCF`, then a file of that kind with the objects, written by the
   library's writer like an object group. It is `DCF` where the source has configured values, so they come along.
   Two running windows understand each other, and an XDD can take objects from an EDS.
3. A selected sub-object stands for its **whole object**. Object links stay behind, because they name objects
   the other file may not have.
4. Paste puts the objects at **their own indexes**. If one of them is in use, a form asks for the new index of the
   first object and suggests the next one at which all fit; the others keep their distance. Each has to stay in the range of its object type (ADR 0017). Paste never replaces
   an object. It is one step of the history.

**Search and replace**

5. It is a page in the place of the document, like "Insert objects". It lists **every change before it is made**,
   each with a tick, and all ticked ones are one step of the history.
6. It searches what the details panel edits as text: name, default value, limits, configured value and
   `Denotation`. A result the editor would refuse is shown with the reason and cannot be ticked.
7. With several rows selected, it starts with those rows only.
8. The shortcut is Ctrl+H; on macOS ⌥⌘F, because ⌘H hides the application.

9. *Added 2026-12-28:* the text to look for can be a **regular expression**, with a tick; `$1` stands for what
   a group found. It runs without backtracking, because the search follows every key in thousands of texts:
   its time grows only with their length. References back and lookarounds need backtracking and are refused,
   like an expression that is not valid; the page says so.

## Alternatives considered

| Alternative | Why not |
| --- | --- |
| Put the EDS text on the clipboard as plain text | Ctrl+C gives addresses since ADR 0019, for use in mails and code. |
| Ask what to do for each index in use | A question per object; a block of objects is moved as a block. |
| Replace in the source text | It could change section names and list entries, and a save writes from the model (ADR 0015). |
| Regular expressions with a time limit | Every text could use up its limit, so the page would still hang; how much is found would depend on the computer. |
| Replace without a preview | `0` is found in nearly every value; the user would see the damage only afterwards. |

## Consequences

- A single sub-object cannot be copied to another object, and there is no Cut.
- PDO mappings inside pasted objects keep the addresses they name, also when the objects get new indexes.
- Object links, `ParamRefd`, `UploadFile`, `DownloadFile` and the entries of the file overview are not searched.
- A system that drops unknown clipboard formats, such as some remote desktops, passes on the addresses only.
